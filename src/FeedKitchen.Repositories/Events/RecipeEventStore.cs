using FeedKitchen.Domain.Recipes;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace FeedKitchen.Repositories.Events;

/// <summary>
/// Event store for recipes on MongoDB.Driver (collection <c>recipe_events</c>, one event per document).
/// Concurrency is optimistic: a unique index on (recipeId, version) rejects a second writer.
/// </summary>
public class RecipeEventStore : IRecipeEventStore
{
    public const string CollectionName = "recipe_events";

    private static readonly IReadOnlyDictionary<string, Type> TypesByName = typeof(RecipeEvent).Assembly
        .GetTypes()
        .Where(t => t.IsSubclassOf(typeof(RecipeEvent)) && !t.IsAbstract)
        .ToDictionary(t => t.Name);

    private readonly IMongoCollection<EventDocument> _events;
    private readonly TimeProvider _timeProvider;

    public RecipeEventStore(IMongoDatabase database, TimeProvider? timeProvider = null)
    {
        _events = database.GetCollection<EventDocument>(CollectionName);
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Creates the unique index that makes appends safe. Safe to call on every start.
    /// </summary>
    public async Task EnsureIndexes(CancellationToken cancellationToken = default)
    {
        var keys = Builders<EventDocument>.IndexKeys
            .Ascending(e => e.RecipeId)
            .Ascending(e => e.Version);

        await _events.Indexes.CreateOneAsync(
            new CreateIndexModel<EventDocument>(keys, new CreateIndexOptions { Unique = true, Name = "recipeId_version_unique" }),
            cancellationToken: cancellationToken);
    }

    public async Task Append(
        string recipeId,
        int expectedVersion,
        RecipeEvent recipeEvent,
        EventMetadata metadata,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipeId);
        ArgumentOutOfRangeException.ThrowIfNegative(expectedVersion);
        ArgumentNullException.ThrowIfNull(recipeEvent);
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentException.ThrowIfNullOrWhiteSpace(metadata.ActorId);

        var eventType = recipeEvent.GetType();
        if (!TypesByName.ContainsKey(eventType.Name))
        {
            throw new ArgumentException($"'{eventType.Name}' is not a known recipe event.", nameof(recipeEvent));
        }

        // Events are never deleted, so "the expected version exists" can't become false later. Together with the
        // unique index on the next version this rules out both a newer stream and a gap in the stream.
        if (expectedVersion > 0 && !await Exists(recipeId, expectedVersion, cancellationToken))
        {
            throw new ConcurrencyException(recipeId, expectedVersion);
        }

        var document = new EventDocument
        {
            RecipeId = recipeId,
            Version = expectedVersion + 1,
            Type = eventType.Name,
            OccurredAt = _timeProvider.GetUtcNow().UtcDateTime,
            ActorId = metadata.ActorId,
            CorrelationId = metadata.CorrelationId,
            Data = recipeEvent.ToBsonDocument(eventType),
        };

        try
        {
            await _events.InsertOneAsync(document, cancellationToken: cancellationToken);
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            throw new ConcurrencyException(recipeId, expectedVersion, ex);
        }
    }

    public async Task<IReadOnlyList<StoredRecipeEvent>> Load(
        string recipeId,
        int afterVersion = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipeId);

        var documents = await _events
            .Find(e => e.RecipeId == recipeId && e.Version > afterVersion)
            .SortBy(e => e.Version)
            .ToListAsync(cancellationToken);

        return documents.Select(ToStoredEvent).ToList();
    }

    public async Task<IReadOnlyList<string>> ListRecipeIds(CancellationToken cancellationToken = default)
    {
        var ids = await _events.DistinctAsync(e => e.RecipeId, FilterDefinition<EventDocument>.Empty, cancellationToken: cancellationToken);
        return await ids.ToListAsync(cancellationToken);
    }

    private async Task<bool> Exists(string recipeId, int version, CancellationToken cancellationToken)
    {
        return await _events
            .Find(e => e.RecipeId == recipeId && e.Version == version)
            .Limit(1)
            .AnyAsync(cancellationToken);
    }

    private static StoredRecipeEvent ToStoredEvent(EventDocument document)
    {
        if (!TypesByName.TryGetValue(document.Type, out var eventType))
        {
            throw new InvalidOperationException(
                $"Unknown recipe event type '{document.Type}' at version {document.Version} of recipe '{document.RecipeId}'.");
        }

        var recipeEvent = (RecipeEvent)BsonSerializer.Deserialize(document.Data, eventType);

        return new StoredRecipeEvent(
            document.RecipeId,
            document.Version,
            document.OccurredAt,
            document.ActorId,
            document.CorrelationId,
            recipeEvent);
    }

    private sealed class EventDocument
    {
        [BsonId]
        public ObjectId Id { get; set; }

        [BsonElement("recipeId")]
        public string RecipeId { get; set; } = string.Empty;

        [BsonElement("version")]
        public int Version { get; set; }

        [BsonElement("type")]
        public string Type { get; set; } = string.Empty;

        [BsonElement("occurredAt")]
        [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
        public DateTime OccurredAt { get; set; }

        [BsonElement("actorId")]
        public string ActorId { get; set; } = string.Empty;

        [BsonElement("correlationId")]
        [BsonIgnoreIfNull]
        public string? CorrelationId { get; set; }

        [BsonElement("data")]
        public BsonDocument Data { get; set; } = [];
    }
}

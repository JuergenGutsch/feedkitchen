using FeedKitchen.Domain.Recipes;
using FeedKitchen.Repositories.Events;
using FeedKitchen.Repositories.Recipes;
using FeedKitchen.Repositories.Tests.Events;
using FluentAssertions;
using MongoDB.Bson;
using MongoDB.Driver;

namespace FeedKitchen.Repositories.Tests.Recipes;

public class RecipeProjectionTests
{
    private const string RecipeId = "65a000000000000000000001";
    private const string AuthorId = "65a0000000000000000000a1";
    private static readonly EventMetadata Chef = new("chef-1");

    private sealed class SteppingTimeProvider : TimeProvider
    {
        private DateTime _now = new(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc);

        public override DateTimeOffset GetUtcNow() => new(_now = _now.AddMinutes(1), TimeSpan.Zero);
    }

    private static async Task<(RecipeEventStore Store, RecipeProjection Projection, IMongoDatabase Db)> Setup()
    {
        var db = await MongoContainerFixture.CreateDatabase();
        var store = new RecipeEventStore(db, new SteppingTimeProvider());
        await store.EnsureIndexes();
        return (store, new RecipeProjection(db, store), db);
    }

    private static Task<BsonDocument> ReadDocument(IMongoDatabase db, string id = RecipeId) =>
        db.GetCollection<BsonDocument>("recipes").Find(new BsonDocument("_id", id)).SingleAsync();

    private static async Task AppendAll(RecipeEventStore store, string id, params RecipeEvent[] events)
    {
        var version = (await store.Load(id)).Count;
        foreach (var recipeEvent in events)
        {
            await store.Append(id, version++, recipeEvent, Chef);
        }
    }

    [Test]
    public async Task CatchUp_BuildsTheDocumentFromTheEvents()
    {
        var (store, projection, db) = await Setup();
        await AppendAll(store, RecipeId,
            new RecipeCreated(RecipeId, AuthorId, "My Blogs", "All my favorites"),
            new IngredientAdded("i1", "Blog A", "https://example.com/feed.xml"),
            new IngredientAdded("i2", "Blog B", "https://example.org/rss"),
            new RecipeRenamed("Better Blogs"),
            new IngredientChanged("i2", "Blog B2", "https://example.org/atom"),
            new IngredientRemoved("i1"));

        await projection.CatchUp(RecipeId);

        var doc = await ReadDocument(db);
        doc["title"].AsString.Should().Be("Better Blogs");
        doc["description"].AsString.Should().Be("All my favorites");
        doc["authorId"].AsString.Should().Be(AuthorId);
        doc["version"].AsInt32.Should().Be(6);
        var ingredients = doc["ingredients"].AsBsonArray.Select(i => i.AsBsonDocument).ToList();
        ingredients.Should().HaveCount(1);
        ingredients[0]["id"].AsString.Should().Be("i2");
        ingredients[0]["name"].AsString.Should().Be("Blog B2");
        ingredients[0]["url"].AsString.Should().Be("https://example.org/atom");
    }

    [Test]
    public async Task CatchUp_TakesLastUpdateFromTheEventTime()
    {
        var (store, projection, db) = await Setup();
        await AppendAll(store, RecipeId,
            new RecipeCreated(RecipeId, AuthorId, "My Blogs", null),
            new RecipeRenamed("Better Blogs"));
        var lastEvent = (await store.Load(RecipeId)).Last();

        await projection.CatchUp(RecipeId);

        (await ReadDocument(db))["lastUpdate"].ToUniversalTime().Should().Be(lastEvent.OccurredAt);
    }

    [Test]
    public async Task CatchUp_RemovesTheDescription_WhenItIsCleared()
    {
        var (store, projection, db) = await Setup();
        await AppendAll(store, RecipeId,
            new RecipeCreated(RecipeId, AuthorId, "My Blogs", "text"),
            new RecipeDescriptionChanged(null));

        await projection.CatchUp(RecipeId);

        (await ReadDocument(db)).Contains("description").Should().BeFalse();
    }

    [Test]
    public async Task CatchUp_FollowsAnAssignmentToAnotherAuthor()
    {
        var (store, projection, db) = await Setup();
        await AppendAll(store, RecipeId,
            new RecipeCreated(RecipeId, AuthorId, "My Blogs", null),
            new RecipeAssigned("65a0000000000000000000a2"));

        await projection.CatchUp(RecipeId);

        var doc = await ReadDocument(db);
        doc["authorId"].AsString.Should().Be("65a0000000000000000000a2");
        doc["version"].AsInt32.Should().Be(2);
    }

    [Test]
    public async Task CatchUp_IsIdempotent()
    {
        var (store, projection, db) = await Setup();
        await AppendAll(store, RecipeId,
            new RecipeCreated(RecipeId, AuthorId, "My Blogs", null),
            new IngredientAdded("i1", "Blog A", "https://example.com/feed.xml"));

        await projection.CatchUp(RecipeId);
        var first = await ReadDocument(db);
        await projection.CatchUp(RecipeId);
        await projection.CatchUp(RecipeId);

        (await ReadDocument(db)).ToJson().Should().Be(first.ToJson());
        (await db.GetCollection<BsonDocument>("recipes").CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty)).Should().Be(1);
    }

    [Test]
    public async Task CatchUp_AfterSkippedUpdates_AppliesAllMissingEventsInOrder()
    {
        var (store, projection, db) = await Setup();
        await AppendAll(store, RecipeId, new RecipeCreated(RecipeId, AuthorId, "My Blogs", null));
        await projection.CatchUp(RecipeId);

        // three events whose read model updates "failed"
        await AppendAll(store, RecipeId,
            new IngredientAdded("i1", "Blog A", "https://example.com/feed.xml"),
            new RecipeRenamed("Better Blogs"),
            new IngredientAdded("i2", "Blog B", "https://example.org/rss"));

        await projection.CatchUp(RecipeId);

        var doc = await ReadDocument(db);
        doc["version"].AsInt32.Should().Be(4);
        doc["title"].AsString.Should().Be("Better Blogs");
        doc["ingredients"].AsBsonArray.Select(i => i["id"].AsString).Should().Equal("i1", "i2");
    }

    [Test]
    public async Task CatchUp_InParallel_EndsInTheSameState()
    {
        var (store, projection, db) = await Setup();
        await AppendAll(store, RecipeId,
            new RecipeCreated(RecipeId, AuthorId, "My Blogs", null),
            new IngredientAdded("i1", "Blog A", "https://example.com/feed.xml"),
            new IngredientAdded("i2", "Blog B", "https://example.org/rss"),
            new IngredientAdded("i3", "Blog C", "https://example.net/rss"),
            new RecipeRenamed("Better Blogs"));

        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => projection.CatchUp(RecipeId))));

        var doc = await ReadDocument(db);
        doc["version"].AsInt32.Should().Be(5);
        doc["ingredients"].AsBsonArray.Select(i => i["id"].AsString).Should().Equal("i1", "i2", "i3");
    }

    [Test]
    public async Task CatchUp_InParallel_WithALongStream_NeverGivesUpWhileOthersMakeProgress()
    {
        var (store, projection, db) = await Setup();
        var events = new List<RecipeEvent> { new RecipeCreated(RecipeId, AuthorId, "My Blogs", null) };
        events.AddRange(Enumerable.Range(1, 40).Select(i => new RecipeRenamed($"Title {i}")));
        await AppendAll(store, RecipeId, events.ToArray());

        for (var round = 0; round < 3; round++)
        {
            await db.DropCollectionAsync("recipes");
            await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => projection.CatchUp(RecipeId))));
        }

        var doc = await ReadDocument(db);
        doc["version"].AsInt32.Should().Be(41);
        doc["title"].AsString.Should().Be("Title 40");
    }

    [Test]
    public async Task CatchUp_WithoutEvents_CreatesNothing()
    {
        var (_, projection, db) = await Setup();

        await projection.CatchUp(RecipeId);

        (await db.GetCollection<BsonDocument>("recipes").CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty)).Should().Be(0);
    }

    [Test]
    public async Task Rebuild_RestoresADeletedOrDamagedDocument()
    {
        var (store, projection, db) = await Setup();
        await AppendAll(store, RecipeId,
            new RecipeCreated(RecipeId, AuthorId, "My Blogs", null),
            new IngredientAdded("i1", "Blog A", "https://example.com/feed.xml"));
        await projection.CatchUp(RecipeId);
        var expected = await ReadDocument(db);

        await db.GetCollection<BsonDocument>("recipes").UpdateOneAsync(
            new BsonDocument("_id", RecipeId), new BsonDocument("$set", new BsonDocument("title", "garbage")));
        await projection.Rebuild(RecipeId);
        (await ReadDocument(db)).ToJson().Should().Be(expected.ToJson());

        await db.GetCollection<BsonDocument>("recipes").DeleteManyAsync(FilterDefinition<BsonDocument>.Empty);
        await projection.Rebuild(RecipeId);
        (await ReadDocument(db)).ToJson().Should().Be(expected.ToJson());
    }

    [Test]
    public async Task RebuildAll_RebuildsEveryRecipe()
    {
        var (store, projection, db) = await Setup();
        await AppendAll(store, "r1", new RecipeCreated("r1", AuthorId, "One", null));
        await AppendAll(store, "r2", new RecipeCreated("r2", AuthorId, "Two", null), new RecipeRenamed("Two!"));

        await projection.RebuildAll();

        (await ReadDocument(db, "r1"))["title"].AsString.Should().Be("One");
        (await ReadDocument(db, "r2"))["title"].AsString.Should().Be("Two!");
    }
}

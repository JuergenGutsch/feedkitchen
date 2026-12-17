using FeedKitchen.Domain.Recipes;
using FeedKitchen.Repositories.Events;
using FluentAssertions;
using MongoDB.Bson;
using MongoDB.Driver;

namespace FeedKitchen.Repositories.Tests.Events;

public class RecipeEventStoreTests
{
    private const string RecipeId = "65a000000000000000000001";
    private static readonly EventMetadata Chef = new("chef-1", "request-1");
    private static readonly DateTime Now = new(2026, 12, 17, 10, 30, 0, DateTimeKind.Utc);

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
    }

    private static async Task<(RecipeEventStore Store, IMongoDatabase Database)> NewStore()
    {
        var database = await MongoContainerFixture.CreateDatabase();
        var store = new RecipeEventStore(database, new FixedTimeProvider(Now));
        await store.EnsureIndexes();
        return (store, database);
    }

    private static RecipeEvent Created() => new RecipeCreated(RecipeId, "author-1", "My Blogs", null);

    [Test]
    public async Task Append_ThenLoad_ReturnsEventsInOrder_WithEnvelope()
    {
        var (store, _) = await NewStore();

        await store.Append(RecipeId, 0, Created(), Chef);
        await store.Append(RecipeId, 1, new RecipeRenamed("Better Blogs"), new EventMetadata("chef-2"));

        var stored = await store.Load(RecipeId);

        stored.Select(e => e.Version).Should().Equal(1, 2);
        stored.Select(e => e.Event).Should().Equal(Created(), new RecipeRenamed("Better Blogs"));
        stored[0].Should().Match<StoredRecipeEvent>(e =>
            e.RecipeId == RecipeId && e.ActorId == "chef-1" && e.CorrelationId == "request-1" && e.OccurredAt == Now);
        stored[1].ActorId.Should().Be("chef-2");
        stored[1].CorrelationId.Should().BeNull();
    }

    [Test]
    public async Task Load_UnknownRecipe_ReturnsEmptyStream()
    {
        var (store, _) = await NewStore();

        (await store.Load(RecipeId)).Should().BeEmpty();
    }

    [Test]
    public async Task Load_AfterVersion_ReturnsOnlyNewerEvents()
    {
        var (store, _) = await NewStore();
        await store.Append(RecipeId, 0, Created(), Chef);
        await store.Append(RecipeId, 1, new RecipeRenamed("A"), Chef);
        await store.Append(RecipeId, 2, new RecipeRenamed("B"), Chef);

        var stored = await store.Load(RecipeId, afterVersion: 1);

        stored.Select(e => e.Version).Should().Equal(2, 3);
    }

    [Test]
    public async Task Streams_AreIndependent()
    {
        var (store, _) = await NewStore();

        await store.Append("recipe-a", 0, Created(), Chef);
        await store.Append("recipe-b", 0, Created(), Chef);

        (await store.Load("recipe-a")).Should().HaveCount(1);
        (await store.Load("recipe-b")).Should().HaveCount(1);
    }

    [Test]
    public async Task Append_WithStaleVersion_IsRejected_AndStoresNothing()
    {
        var (store, _) = await NewStore();
        await store.Append(RecipeId, 0, Created(), Chef);
        await store.Append(RecipeId, 1, new RecipeRenamed("A"), Chef);

        var act = () => store.Append(RecipeId, 1, new RecipeRenamed("B"), Chef);

        (await act.Should().ThrowAsync<ConcurrencyException>())
            .Which.Should().Match<ConcurrencyException>(e => e.RecipeId == RecipeId && e.ExpectedVersion == 1);
        (await store.Load(RecipeId)).Should().HaveCount(2);
    }

    [Test]
    public async Task Append_ToExistingStreamAsNew_IsRejected()
    {
        var (store, _) = await NewStore();
        await store.Append(RecipeId, 0, Created(), Chef);

        var act = () => store.Append(RecipeId, 0, Created(), Chef);

        await act.Should().ThrowAsync<ConcurrencyException>();
    }

    [Test]
    public async Task Append_BeyondTheEndOfTheStream_IsRejected_NoGap()
    {
        var (store, _) = await NewStore();
        await store.Append(RecipeId, 0, Created(), Chef);

        var act = () => store.Append(RecipeId, 5, new RecipeRenamed("A"), Chef);

        await act.Should().ThrowAsync<ConcurrencyException>();
        (await store.Load(RecipeId)).Select(e => e.Version).Should().Equal(1);
    }

    [Test]
    public async Task ConcurrentAppends_WithTheSameExpectedVersion_OnlyOneWins()
    {
        var (store, _) = await NewStore();
        await store.Append(RecipeId, 0, Created(), Chef);

        var attempts = Enumerable.Range(0, 8)
            .Select(i => Task.Run(async () =>
            {
                try
                {
                    await store.Append(RecipeId, 1, new RecipeRenamed($"Title {i}"), Chef);
                    return true;
                }
                catch (ConcurrencyException)
                {
                    return false;
                }
            }))
            .ToList();
        var results = await Task.WhenAll(attempts);

        results.Count(won => won).Should().Be(1);
        (await store.Load(RecipeId)).Select(e => e.Version).Should().Equal(1, 2);
    }

    [Test]
    public async Task AllEventTypes_SurviveTheRoundTrip_AndRebuildTheRecipe()
    {
        var (store, _) = await NewStore();
        var original = Recipe.Create(RecipeId, "author-1", "My Blogs", "All my favorites");
        original.AddIngredient("i1", "Blog A", "https://example.com/feed.xml");
        original.AddIngredient("i2", "Blog B", "https://example.org/rss");
        original.Rename("Better Blogs");
        original.ChangeIngredient("i2", "Blog B2", "https://example.org/atom");
        original.RemoveIngredient("i1");
        original.ChangeDescription(null);

        var version = 0;
        foreach (var recipeEvent in original.PendingEvents)
        {
            await store.Append(RecipeId, version++, recipeEvent, Chef);
        }

        var rebuilt = Recipe.Rehydrate((await store.Load(RecipeId)).Select(e => e.Event));

        rebuilt.Title.Should().Be(original.Title);
        rebuilt.Description.Should().BeNull();
        rebuilt.Ingredients.Should().Equal(original.Ingredients);
        rebuilt.Version.Should().Be(original.Version);
    }

    [Test]
    public async Task StoredDocument_HasTheDocumentedShape()
    {
        var (store, database) = await NewStore();
        await store.Append(RecipeId, 0, new RecipeRenamed("Better Blogs"), Chef);

        var raw = await database.GetCollection<BsonDocument>(RecipeEventStore.CollectionName)
            .Find(FilterDefinition<BsonDocument>.Empty).SingleAsync();

        raw["recipeId"].AsString.Should().Be(RecipeId);
        raw["version"].AsInt32.Should().Be(1);
        raw["type"].AsString.Should().Be("RecipeRenamed");
        raw["actorId"].AsString.Should().Be("chef-1");
        raw["correlationId"].AsString.Should().Be("request-1");
        raw["occurredAt"].ToUniversalTime().Should().Be(Now);
        raw["data"].AsBsonDocument["Title"].AsString.Should().Be("Better Blogs");
    }

    [Test]
    public async Task Load_WithAnUnknownEventType_FailsLoudly()
    {
        var (store, database) = await NewStore();
        await database.GetCollection<BsonDocument>(RecipeEventStore.CollectionName).InsertOneAsync(new BsonDocument
        {
            { "recipeId", RecipeId }, { "version", 1 }, { "type", "SomethingFromTheFuture" },
            { "occurredAt", Now }, { "actorId", "chef-1" }, { "data", new BsonDocument() },
        });

        var act = () => store.Load(RecipeId);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*SomethingFromTheFuture*");
    }

    [Test]
    public async Task ListRecipeIds_ReturnsEachStreamOnce()
    {
        var (store, _) = await NewStore();
        await store.Append("recipe-a", 0, Created(), Chef);
        await store.Append("recipe-a", 1, new RecipeRenamed("A"), Chef);
        await store.Append("recipe-b", 0, Created(), Chef);

        (await store.ListRecipeIds()).Should().BeEquivalentTo(["recipe-a", "recipe-b"]);
    }

    [Test]
    public async Task EnsureIndexes_CanRunRepeatedly()
    {
        var (store, _) = await NewStore();

        var act = () => store.EnsureIndexes();

        await act.Should().NotThrowAsync();
    }

    [Test]
    public async Task Append_WithoutActor_IsRejected()
    {
        var (store, _) = await NewStore();

        var act = () => store.Append(RecipeId, 0, Created(), new EventMetadata(" "));

        await act.Should().ThrowAsync<ArgumentException>();
        (await store.Load(RecipeId)).Should().BeEmpty();
    }
}

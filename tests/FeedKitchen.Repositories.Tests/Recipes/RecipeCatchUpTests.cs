using FeedKitchen.Domain.Recipes;
using FeedKitchen.Repositories.Events;
using FeedKitchen.Repositories.Recipes;
using FeedKitchen.Repositories.Tests.Events;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using NSubstitute;

namespace FeedKitchen.Repositories.Tests.Recipes;

public class RecipeCatchUpTests
{
    private static readonly EventMetadata Chef = new("chef-1");

    /// <summary>
    /// A service that only reads recipes (like the Waiter and the Buyer): queries, no commands.
    /// </summary>
    private static async Task<(ServiceProvider Services, IMongoDatabase Db, RecipeEventStore Store)> ReadingService()
    {
        var db = await MongoContainerFixture.CreateDatabase();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(db);
        services.AddRecipeQueries();
        var provider = services.BuildServiceProvider();
        var store = provider.GetRequiredService<RecipeEventStore>();
        await store.EnsureIndexes();
        return (provider, db, store);
    }

    private static async Task Cook(RecipeEventStore store, string id, string title)
    {
        await store.Append(id, 0, new RecipeCreated(id, "65a0000000000000000000a1", title, null), Chef);
        await store.Append(id, 1, new RecipeRenamed(title + " (renamed)"), Chef);
    }

    private static Task<List<BsonDocument>> Documents(IMongoDatabase db) =>
        db.GetCollection<BsonDocument>("recipes").Find(FilterDefinition<BsonDocument>.Empty).SortBy(d => d["_id"]).ToListAsync();

    [Test]
    public async Task CatchUpRecipes_BuildsTheReadModel_OfRecipesThatNeverGotProjected()
    {
        var (services, db, store) = await ReadingService();
        await using var _ = services;
        await Cook(store, "65a000000000000000000001", "First");
        await Cook(store, "65a000000000000000000002", "Second");

        var failed = await services.CatchUpRecipes();

        failed.Should().Be(0);
        (await Documents(db)).Select(d => d["title"].AsString).Should().Equal("First (renamed)", "Second (renamed)");
    }

    [Test]
    public async Task CatchUpRecipes_AppliesOnlyTheMissingEvents_OfALaggingRecipe()
    {
        var (services, db, store) = await ReadingService();
        await using var _ = services;
        var id = "65a000000000000000000001";
        await Cook(store, id, "First");
        await services.GetRequiredService<IRecipeProjection>().CatchUp(id);
        // the rename of version 3 was stored but its projection failed
        await store.Append(id, 2, new RecipeDescriptionChanged("now with a description"), Chef);

        await services.CatchUpRecipes();

        var doc = (await Documents(db)).Single();
        doc["description"].AsString.Should().Be("now with a description");
        doc["version"].AsInt32.Should().Be(3);
    }

    [Test]
    public async Task CatchUpRecipes_IsHarmless_WhenSeveralServicesRunItAtTheSameTime()
    {
        var (services, db, store) = await ReadingService();
        await using var _ = services;
        for (var i = 1; i <= 5; i++)
        {
            await Cook(store, $"65a00000000000000000000{i}", $"Recipe {i}");
        }

        var runs = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => services.CatchUpRecipes()));

        runs.Should().OnlyContain(failed => failed == 0);
        var docs = await Documents(db);
        docs.Should().HaveCount(5);
        docs.Should().OnlyContain(d => d["version"].AsInt32 == 2);
    }

    [Test]
    public async Task CatchUpRecipes_WithoutRecipes_DoesNothing()
    {
        var (services, db, _) = await ReadingService();
        await using var _ = services;

        (await services.CatchUpRecipes()).Should().Be(0);
        (await Documents(db)).Should().BeEmpty();
    }

    [Test]
    public async Task CatchUpRecipes_OneBrokenRecipe_DoesNotStopTheOthers_AndIsReported()
    {
        var db = await MongoContainerFixture.CreateDatabase();
        var store = new RecipeEventStore(db);
        await store.EnsureIndexes();
        await Cook(store, "65a000000000000000000001", "Broken");
        await Cook(store, "65a000000000000000000002", "Fine");
        var projection = Substitute.For<IRecipeProjection>();
        projection.CatchUp("65a000000000000000000001", Arg.Any<CancellationToken>()).Returns(Task.FromException(new InvalidOperationException("boom")));
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IRecipeEventStore>(store);
        services.AddSingleton(projection);
        await using var provider = services.BuildServiceProvider();

        var failed = await provider.CatchUpRecipes();

        failed.Should().Be(1);
        await projection.Received(1).CatchUp("65a000000000000000000002", Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task CatchUpRecipes_WhenTheStoreIsDown_DoesNotThrow()
    {
        var store = Substitute.For<IRecipeEventStore>();
        store.ListRecipeIds(Arg.Any<CancellationToken>()).Returns(Task.FromException<IReadOnlyList<string>>(new TimeoutException("no mongo")));
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(store);
        services.AddSingleton(Substitute.For<IRecipeProjection>());
        await using var provider = services.BuildServiceProvider();

        (await provider.CatchUpRecipes()).Should().Be(-1);
    }
}

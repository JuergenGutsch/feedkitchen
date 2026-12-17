using FeedKitchen.Domain;
using FeedKitchen.Domain.Recipes;
using FeedKitchen.Repositories.Authors;
using FeedKitchen.Repositories.Events;
using FeedKitchen.Repositories.Recipes;
using FeedKitchen.Repositories.Tests.Events;
using FeedKitchen.Shared.Models;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FeedKitchen.Repositories.Tests.Recipes;

/// <summary>
/// The CQS flow end to end: commands are the aggregate's methods, stored through the repository into the event
/// store; queries read the projection.
/// </summary>
public class RecipeRepositoryTests
{
    private const string RecipeId = "65a000000000000000000001";
    private const string FeedUrl = "https://example.com/feed.xml";
    private static readonly EventMetadata Ada = new("chef-ada", "request-1");

    private sealed record Setup(
        RecipeRepository Recipes,
        IRecipeEventStore Store,
        IRecipeQueries Queries,
        AuthorRepository Authors,
        IRecipeProjection Projection);

    private static async Task<Setup> NewSetup(Func<IRecipeEventStore, IRecipeEventStore>? decorateStore = null, IRecipeProjection? projection = null)
    {
        var db = await MongoContainerFixture.CreateDatabase();
        var realStore = new RecipeEventStore(db);
        await realStore.EnsureIndexes();
        var store = decorateStore?.Invoke(realStore) ?? realStore;
        var realProjection = new RecipeProjection(db, realStore);
        var authors = new AuthorRepository(db);
        var recipes = new RecipeRepository(store, projection ?? realProjection, NullLogger<RecipeRepository>.Instance);
        return new Setup(recipes, realStore, new RecipeQueries(db, authors), authors, realProjection);
    }

    /// <summary>
    /// Lets another writer win the next append(s) once armed, as if two chefs edited the recipe at the same time.
    /// </summary>
    private sealed class RivalWinsStore(IRecipeEventStore inner, Func<Task> rival, int rounds = 1) : IRecipeEventStore
    {
        private int _remaining;

        public void Arm() => _remaining = rounds;

        public async Task Append(string recipeId, int expectedVersion, RecipeEvent recipeEvent, EventMetadata metadata, CancellationToken cancellationToken = default)
        {
            if (_remaining > 0)
            {
                _remaining--;
                await rival();
            }

            await inner.Append(recipeId, expectedVersion, recipeEvent, metadata, cancellationToken);
        }

        public Task<IReadOnlyList<StoredRecipeEvent>> Load(string recipeId, int afterVersion = 0, CancellationToken cancellationToken = default)
            => inner.Load(recipeId, afterVersion, cancellationToken);

        public Task<IReadOnlyList<string>> ListRecipeIds(CancellationToken cancellationToken = default)
            => inner.ListRecipeIds(cancellationToken);
    }

    [Test]
    public async Task Create_ThenQuery_ReturnsTheRecipe()
    {
        var s = await NewSetup();
        var authorId = await s.Authors.EnsureAuthor("Ada", "ada@example.com");

        await s.Recipes.Create(Recipe.Create(RecipeId, authorId, " My Blogs ", "All my favorites"), Ada);

        var recipe = await s.Queries.Get(RecipeId);
        recipe.Should().NotBeNull();
        recipe!.Title.Should().Be("My Blogs");
        recipe.Description.Should().Be("All my favorites");
        recipe.Author.Name.Should().Be("Ada");
        recipe.Ingredients.Should().BeEmpty();
    }

    [Test]
    public async Task Create_MarksTheEventsAsStored()
    {
        var s = await NewSetup();
        var recipe = Recipe.Create(RecipeId, "author-1", "My Blogs", null);

        await s.Recipes.Create(recipe, Ada);

        recipe.PendingEvents.Should().BeEmpty();
        recipe.ExpectedVersion.Should().Be(1);
    }

    [Test]
    public async Task Updates_ChangeTheRecipe_AndLeaveAnAuditTrail()
    {
        var s = await NewSetup();
        var bob = new EventMetadata("chef-bob");

        await s.Recipes.Create(Recipe.Create(RecipeId, "author-1", "My Blogs", null), Ada);
        await s.Recipes.Update(RecipeId, Ada, r => r.AddIngredient("i1", "Blog A", FeedUrl));
        await s.Recipes.Update(RecipeId, bob, r => r.AddIngredient("i2", "Blog B", "https://example.org/rss"));
        await s.Recipes.Update(RecipeId, bob, r => r.Rename("Better Blogs"));
        await s.Recipes.Update(RecipeId, bob, r => r.ChangeIngredient("i2", "Blog B2", "https://example.org/atom"));
        await s.Recipes.Update(RecipeId, Ada, r => r.RemoveIngredient("i1"));
        await s.Recipes.Update(RecipeId, Ada, r => r.ChangeDescription("Updated"));

        var recipe = await s.Queries.Get(RecipeId);
        recipe!.Title.Should().Be("Better Blogs");
        recipe.Description.Should().Be("Updated");
        recipe.Ingredients.Should().ContainSingle()
            .Which.Should().Match<IngredientModel>(i => i.Id == "i2" && i.Title == "Blog B2");

        var history = await s.Store.Load(RecipeId);
        history.Select(e => e.Event.GetType().Name).Should().Equal(
            nameof(RecipeCreated), nameof(IngredientAdded), nameof(IngredientAdded), nameof(RecipeRenamed),
            nameof(IngredientChanged), nameof(IngredientRemoved), nameof(RecipeDescriptionChanged));
        history.Select(e => e.ActorId).Should().Equal("chef-ada", "chef-ada", "chef-bob", "chef-bob", "chef-bob", "chef-ada", "chef-ada");
    }

    [Test]
    public async Task Updates_ThatChangeNothing_RecordNothing()
    {
        var s = await NewSetup();
        await s.Recipes.Create(Recipe.Create(RecipeId, "author-1", "My Blogs", "text"), Ada);

        await s.Recipes.Update(RecipeId, Ada, r => r.Rename("My Blogs"));
        await s.Recipes.Update(RecipeId, Ada, r => r.ChangeDescription("text"));

        (await s.Store.Load(RecipeId)).Should().HaveCount(1);
    }

    [Test]
    public async Task Update_OfAnUnknownRecipe_IsRejected()
    {
        var s = await NewSetup();

        var act = () => s.Recipes.Update("nope", Ada, r => r.Rename("Title"));

        (await act.Should().ThrowAsync<RecipeNotFoundException>()).Which.RecipeId.Should().Be("nope");
    }

    [Test]
    public async Task Create_WithAnExistingId_IsRejected_AndKeepsTheOriginal()
    {
        var s = await NewSetup();
        await s.Recipes.Create(Recipe.Create(RecipeId, "author-1", "Original", null), Ada);

        var act = () => s.Recipes.Create(Recipe.Create(RecipeId, "author-2", "Impostor", null), Ada);

        await act.Should().ThrowAsync<DomainException>();
        (await s.Queries.Get(RecipeId))!.Title.Should().Be("Original");
        (await s.Store.Load(RecipeId)).Should().HaveCount(1);
    }

    [Test]
    public async Task Create_OnlyTakesAFreshRecipe()
    {
        var s = await NewSetup();
        var twoEvents = Recipe.Create(RecipeId, "author-1", "My Blogs", null);
        twoEvents.AddIngredient("i1", "Blog A", FeedUrl);
        var stored = Recipe.Create("65a000000000000000000002", "author-1", "Other", null);
        stored.MarkEventsAsStored();

        await s.Recipes.Invoking(r => r.Create(twoEvents, Ada)).Should().ThrowAsync<ArgumentException>();
        await s.Recipes.Invoking(r => r.Create(stored, Ada)).Should().ThrowAsync<ArgumentException>();
        (await s.Store.Load(RecipeId)).Should().BeEmpty();
    }

    [Test]
    public async Task BrokenRules_AreRejected_AndStoreNothing()
    {
        var s = await NewSetup();
        await s.Recipes.Create(Recipe.Create(RecipeId, "author-1", "My Blogs", null), Ada);

        var blankTitle = () => s.Recipes.Update(RecipeId, Ada, r => r.Rename(" "));
        var badUrl = () => s.Recipes.Update(RecipeId, Ada, r => r.AddIngredient("i1", "Blog A", "not a url"));

        await blankTitle.Should().ThrowAsync<DomainException>();
        await badUrl.Should().ThrowAsync<DomainException>();
        (await s.Store.Load(RecipeId)).Should().HaveCount(1);
    }

    [Test]
    public async Task Update_WithSeveralCommands_IsRejected_AndStoresNothing()
    {
        var s = await NewSetup();
        await s.Recipes.Create(Recipe.Create(RecipeId, "author-1", "My Blogs", null), Ada);

        var act = () => s.Recipes.Update(RecipeId, Ada, r =>
        {
            r.Rename("Better Blogs");
            r.ChangeDescription("Updated");
        });

        await act.Should().ThrowAsync<InvalidOperationException>();
        (await s.Store.Load(RecipeId)).Should().HaveCount(1);
    }

    [Test]
    public async Task ConcurrentChange_IsRetriedOnTheNewState()
    {
        IRecipeRepository? rival = null;
        RivalWinsStore? decorated = null;
        var s = await NewSetup(store => decorated = new RivalWinsStore(store,
            () => rival!.Update(RecipeId, new EventMetadata("chef-rival"), r => r.AddIngredient("i-rival", "Rival", "https://rival.example.com/feed"))));
        rival = new RecipeRepository(s.Store, s.Projection, NullLogger<RecipeRepository>.Instance);
        await s.Recipes.Create(Recipe.Create(RecipeId, "author-1", "My Blogs", null), Ada);
        decorated!.Arm();

        await s.Recipes.Update(RecipeId, Ada, r => r.AddIngredient("i1", "Blog A", FeedUrl));

        var recipe = await s.Queries.Get(RecipeId);
        recipe!.Ingredients.Select(i => i.Id).Should().BeEquivalentTo(["i-rival", "i1"]);
        (await s.Store.Load(RecipeId)).Select(e => e.Version).Should().Equal(1, 2, 3);
    }

    [Test]
    public async Task ConcurrentChange_ThatKeepsWinning_EndsInAConcurrencyException()
    {
        var counter = 0;
        IRecipeRepository? rival = null;
        RivalWinsStore? decorated = null;
        var s = await NewSetup(store => decorated = new RivalWinsStore(store,
            () => rival!.Update(RecipeId, new EventMetadata("chef-rival"), r => r.AddIngredient($"i-rival-{counter++}", "Rival", "https://rival.example.com/feed")),
            rounds: 10));
        rival = new RecipeRepository(s.Store, s.Projection, NullLogger<RecipeRepository>.Instance);
        await s.Recipes.Create(Recipe.Create(RecipeId, "author-1", "My Blogs", null), Ada);
        decorated!.Arm();

        var act = () => s.Recipes.Update(RecipeId, Ada, r => r.Rename("Better Blogs"));

        await act.Should().ThrowAsync<ConcurrencyException>();
    }

    [Test]
    public async Task FailingReadModel_DoesNotFailTheCommand_AndCatchesUpLater()
    {
        var failing = Substitute.For<IRecipeProjection>();
        failing.CatchUp(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new InvalidOperationException("boom")));
        var s = await NewSetup(projection: failing);

        await s.Recipes.Create(Recipe.Create(RecipeId, "author-1", "My Blogs", null), Ada);

        (await s.Store.Load(RecipeId)).Should().HaveCount(1, "the event is stored: the command succeeded");
        (await s.Queries.Get(RecipeId)).Should().BeNull("the read model wasn't updated");

        await s.Projection.CatchUp(RecipeId);

        (await s.Queries.Get(RecipeId))!.Title.Should().Be("My Blogs");
    }
}

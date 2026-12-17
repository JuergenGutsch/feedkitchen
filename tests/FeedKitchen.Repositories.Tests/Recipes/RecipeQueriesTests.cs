using FeedKitchen.Domain.Recipes;
using FeedKitchen.Repositories.Authors;
using FeedKitchen.Repositories.Events;
using FeedKitchen.Repositories.Recipes;
using FeedKitchen.Repositories.Tests.Events;
using FluentAssertions;
using MongoDB.Driver;

namespace FeedKitchen.Repositories.Tests.Recipes;

public class RecipeQueriesTests
{
    private static readonly EventMetadata Chef = new("chef-1");

    private sealed class SteppingTimeProvider : TimeProvider
    {
        private DateTime _now = new(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc);

        public override DateTimeOffset GetUtcNow() => new(_now = _now.AddMinutes(1), TimeSpan.Zero);
    }

    private sealed class Fixture(RecipeEventStore store, RecipeProjection projection, AuthorRepository authors, RecipeQueries queries)
    {
        public AuthorRepository Authors => authors;

        public RecipeQueries Queries => queries;

        public async Task Cook(string id, string authorId, string title, params (string Id, string Name, string Url)[] ingredients)
        {
            await store.Append(id, 0, new RecipeCreated(id, authorId, title, null), Chef);
            var version = 1;
            foreach (var (ingredientId, name, url) in ingredients)
            {
                await store.Append(id, version++, new IngredientAdded(ingredientId, name, url), Chef);
            }

            await projection.CatchUp(id);
        }
    }

    private static async Task<Fixture> Setup()
    {
        var db = await MongoContainerFixture.CreateDatabase();
        var store = new RecipeEventStore(db, new SteppingTimeProvider());
        await store.EnsureIndexes();
        var authors = new AuthorRepository(db);
        return new Fixture(store, new RecipeProjection(db, store), authors, new RecipeQueries(db, authors));
    }

    [Test]
    public async Task Get_ReturnsTheRecipeWithIngredientsAndAuthor()
    {
        var f = await Setup();
        var authorId = await f.Authors.EnsureAuthor("Ada", "ada@example.com");
        await f.Cook("r1", authorId, "My Blogs", ("i1", "Blog A", "https://example.com/feed.xml"));

        var recipe = await f.Queries.Get("r1");

        recipe.Should().NotBeNull();
        recipe!.Id.Should().Be("r1");
        recipe.Title.Should().Be("My Blogs");
        recipe.AuthorId.Should().Be(authorId);
        recipe.Author.Should().Match<FeedKitchen.Shared.Models.AuthorModel>(a => a.Name == "Ada" && a.Email == "ada@example.com");
        recipe.Ingredients.Should().ContainSingle()
            .Which.Should().Match<FeedKitchen.Shared.Models.IngredientModel>(i =>
                i.Id == "i1" && i.Title == "Blog A" && i.Url == new Uri("https://example.com/feed.xml"));
    }

    [Test]
    public async Task Get_UnknownRecipe_ReturnsNull()
    {
        var f = await Setup();

        (await f.Queries.Get("nope")).Should().BeNull();
    }

    [Test]
    public async Task Get_WithUnknownAuthor_StillReturnsTheRecipe()
    {
        var f = await Setup();
        await f.Cook("r1", "ghost", "My Blogs");

        var recipe = await f.Queries.Get("r1");

        recipe!.Author.Id.Should().Be("ghost");
        recipe.Author.Name.Should().BeNull();
    }

    [Test]
    public async Task GetAll_ListsNewestFirst_WithoutIngredients()
    {
        var f = await Setup();
        await f.Cook("r1", "a", "First", ("i1", "Blog A", "https://example.com/feed.xml"));
        await f.Cook("r2", "a", "Second", ("i2", "Blog B", "https://example.org/rss"));

        var recipes = await f.Queries.GetAll();

        recipes.Select(r => r.Id).Should().Equal("r2", "r1");
        recipes.Should().OnlyContain(r => r.Ingredients.Count == 0);
    }

    [Test]
    public async Task GetByAuthor_ListsOnlyTheRecipesOfThatAuthor_NewestFirst_WithoutIngredients()
    {
        var f = await Setup();
        await f.Cook("r1", "ada", "First", ("i1", "Blog A", "https://example.com/feed.xml"));
        await f.Cook("r2", "bob", "Second");
        await f.Cook("r3", "ada", "Third");

        var recipes = await f.Queries.GetByAuthor("ada");

        recipes.Select(r => r.Id).Should().Equal("r3", "r1");
        recipes.Should().OnlyContain(r => r.AuthorId == "ada" && r.Ingredients.Count == 0);
        (await f.Queries.GetByAuthor("nobody")).Should().BeEmpty();
    }

    [Test]
    public async Task GetActive_ListsNewestFirst_WithIngredients()
    {
        var f = await Setup();
        await f.Cook("r1", "a", "First", ("i1", "Blog A", "https://example.com/feed.xml"));
        await f.Cook("r2", "a", "Second", ("i2", "Blog B", "https://example.org/rss"));

        var recipes = await f.Queries.GetActive();

        recipes.Select(r => r.Id).Should().Equal("r2", "r1");
        recipes.Should().OnlyContain(r => r.Ingredients.Count == 1);
    }

    [Test]
    public async Task GetByName_FindsByPartOfTheTitle_IgnoringCase_AndTreatsItAsText()
    {
        var f = await Setup();
        await f.Cook("r1", "a", "My Favorite Blogs (2026)");
        await f.Cook("r2", "a", "Other");

        (await f.Queries.GetByName("favorite blogs"))!.Id.Should().Be("r1");
        (await f.Queries.GetByName("(2026)"))!.Id.Should().Be("r1");
        (await f.Queries.GetByName(".*")).Should().BeNull("a pattern must not be interpreted as a regular expression");
        (await f.Queries.GetByName("nothing")).Should().BeNull();
    }
}

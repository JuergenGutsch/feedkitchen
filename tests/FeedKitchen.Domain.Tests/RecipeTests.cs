using FeedKitchen.Domain;
using FeedKitchen.Domain.Recipes;
using FluentAssertions;

namespace FeedKitchen.Domain.Tests;

public class RecipeTests
{
    private const string RecipeId = "65a000000000000000000001";
    private const string AuthorId = "65a0000000000000000000a1";
    private const string FeedUrl = "https://example.com/feed.xml";

    private static Recipe NewRecipe()
    {
        var recipe = Recipe.Create(RecipeId, AuthorId, "My Blogs", "All my favorites");
        recipe.MarkEventsAsStored();
        return recipe;
    }

    // ---- Create ----

    [Test]
    public void Create_RaisesRecipeCreated_AndSetsState()
    {
        var recipe = Recipe.Create(RecipeId, AuthorId, "  My Blogs ", " All my favorites ");

        recipe.Id.Should().Be(RecipeId);
        recipe.AuthorId.Should().Be(AuthorId);
        recipe.Title.Should().Be("My Blogs");
        recipe.Description.Should().Be("All my favorites");
        recipe.Ingredients.Should().BeEmpty();
        recipe.Version.Should().Be(1);
        recipe.ExpectedVersion.Should().Be(0);
        recipe.PendingEvents.Should().Equal(new RecipeCreated(RecipeId, AuthorId, "My Blogs", "All my favorites"));
    }

    [Test]
    public void Create_BlankDescription_IsStoredAsNull()
    {
        var recipe = Recipe.Create(RecipeId, AuthorId, "My Blogs", "   ");

        recipe.Description.Should().BeNull();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    public void Create_WithoutTitle_IsRejected(string? title)
    {
        var act = () => Recipe.Create(RecipeId, AuthorId, title!, null);

        act.Should().Throw<DomainException>();
    }

    [Test]
    [Arguments("", AuthorId)]
    [Arguments(RecipeId, "")]
    public void Create_WithoutIdOrAuthor_IsRejected(string id, string authorId)
    {
        var act = () => Recipe.Create(id, authorId, "My Blogs", null);

        act.Should().Throw<DomainException>();
    }

    // ---- Rename / description ----

    [Test]
    public void Rename_RaisesEvent_AndChangesTitle()
    {
        var recipe = NewRecipe();

        recipe.Rename(" Better Blogs ");

        recipe.Title.Should().Be("Better Blogs");
        recipe.PendingEvents.Should().Equal(new RecipeRenamed("Better Blogs"));
        recipe.Version.Should().Be(2);
        recipe.ExpectedVersion.Should().Be(1);
    }

    [Test]
    public void Rename_ToSameTitle_RaisesNothing()
    {
        var recipe = NewRecipe();

        recipe.Rename("My Blogs");

        recipe.PendingEvents.Should().BeEmpty();
        recipe.Version.Should().Be(1);
    }

    [Test]
    public void Rename_ToBlank_IsRejected_AndKeepsState()
    {
        var recipe = NewRecipe();

        var act = () => recipe.Rename("  ");

        act.Should().Throw<DomainException>();
        recipe.Title.Should().Be("My Blogs");
        recipe.PendingEvents.Should().BeEmpty();
    }

    [Test]
    public void ChangeDescription_RaisesEvent_OnlyWhenChanged()
    {
        var recipe = NewRecipe();

        recipe.ChangeDescription("All my favorites");
        recipe.PendingEvents.Should().BeEmpty();

        recipe.ChangeDescription(null);
        recipe.Description.Should().BeNull();
        recipe.PendingEvents.Should().Equal(new RecipeDescriptionChanged(null));
    }

    [Test]
    public void AssignTo_RaisesEvent_AndChangesTheAuthor()
    {
        var recipe = NewRecipe();

        recipe.AssignTo("author-2");

        recipe.AuthorId.Should().Be("author-2");
        recipe.PendingEvents.Should().Equal(new RecipeAssigned("author-2"));
    }

    [Test]
    public void AssignTo_TheCurrentAuthor_RaisesNothing()
    {
        var recipe = NewRecipe();

        recipe.AssignTo(AuthorId);

        recipe.PendingEvents.Should().BeEmpty();
    }

    [Test]
    public void AssignTo_Nobody_IsRejected()
    {
        var recipe = NewRecipe();

        var act = () => recipe.AssignTo(" ");

        act.Should().Throw<DomainException>();
        recipe.AuthorId.Should().Be(AuthorId);
    }

    [Test]
    public void Rehydrate_FollowsTheAssignment()
    {
        var recipe = Recipe.Rehydrate([new RecipeCreated(RecipeId, AuthorId, "My Blogs", null), new RecipeAssigned("author-2")]);

        recipe.AuthorId.Should().Be("author-2");
        recipe.Version.Should().Be(2);
    }

    // ---- Ingredients ----

    [Test]
    public void AddIngredient_RaisesEvent_AndAddsIngredient()
    {
        var recipe = NewRecipe();

        recipe.AddIngredient("i1", " Blog A ", $" {FeedUrl} ");

        recipe.Ingredients.Should().Equal(new RecipeIngredient("i1", "Blog A", FeedUrl));
        recipe.PendingEvents.Should().Equal(new IngredientAdded("i1", "Blog A", FeedUrl));
    }

    [Test]
    [Arguments("")]
    [Arguments("not a url")]
    [Arguments("/relative/feed.xml")]
    [Arguments("ftp://example.com/feed.xml")]
    [Arguments("file:///c:/feed.xml")]
    public void AddIngredient_WithInvalidUrl_IsRejected(string url)
    {
        var recipe = NewRecipe();

        var act = () => recipe.AddIngredient("i1", "Blog A", url);

        act.Should().Throw<DomainException>();
        recipe.Ingredients.Should().BeEmpty();
    }

    [Test]
    public void AddIngredient_WithoutName_IsRejected()
    {
        var recipe = NewRecipe();

        var act = () => recipe.AddIngredient("i1", " ", FeedUrl);

        act.Should().Throw<DomainException>();
    }

    [Test]
    public void AddIngredient_WithExistingId_IsRejected()
    {
        var recipe = NewRecipe();
        recipe.AddIngredient("i1", "Blog A", FeedUrl);

        var act = () => recipe.AddIngredient("i1", "Blog B", "https://example.org/rss");

        act.Should().Throw<DomainException>();
        recipe.Ingredients.Should().HaveCount(1);
    }

    [Test]
    public void ChangeIngredient_KeepsId_AndRaisesEventOnlyWhenChanged()
    {
        var recipe = NewRecipe();
        recipe.AddIngredient("i1", "Blog A", FeedUrl);
        recipe.MarkEventsAsStored();

        recipe.ChangeIngredient("i1", "Blog A", FeedUrl);
        recipe.PendingEvents.Should().BeEmpty();

        recipe.ChangeIngredient("i1", "Blog A2", "https://example.org/rss");
        recipe.Ingredients.Should().Equal(new RecipeIngredient("i1", "Blog A2", "https://example.org/rss"));
        recipe.PendingEvents.Should().Equal(new IngredientChanged("i1", "Blog A2", "https://example.org/rss"));
    }

    [Test]
    public void ChangeIngredient_Unknown_IsRejected()
    {
        var recipe = NewRecipe();

        var act = () => recipe.ChangeIngredient("nope", "Blog A", FeedUrl);

        act.Should().Throw<DomainException>();
    }

    [Test]
    public void RemoveIngredient_RaisesEvent_AndRemovesIngredient()
    {
        var recipe = NewRecipe();
        recipe.AddIngredient("i1", "Blog A", FeedUrl);
        recipe.AddIngredient("i2", "Blog B", "https://example.org/rss");

        recipe.RemoveIngredient("i1");

        recipe.Ingredients.Select(i => i.Id).Should().Equal("i2");
        recipe.PendingEvents.Last().Should().Be(new IngredientRemoved("i1"));
    }

    [Test]
    public void RemoveIngredient_Unknown_IsRejected()
    {
        var recipe = NewRecipe();

        var act = () => recipe.RemoveIngredient("nope");

        act.Should().Throw<DomainException>();
    }

    // ---- Event bookkeeping and replay ----

    [Test]
    public void MarkEventsAsStored_ClearsPending_AndMovesExpectedVersion()
    {
        var recipe = Recipe.Create(RecipeId, AuthorId, "My Blogs", null);
        recipe.Rename("Better Blogs");
        recipe.ExpectedVersion.Should().Be(0);

        recipe.MarkEventsAsStored();

        recipe.PendingEvents.Should().BeEmpty();
        recipe.Version.Should().Be(2);
        recipe.ExpectedVersion.Should().Be(2);
    }

    [Test]
    public void Rehydrate_RebuildsTheSameStateAsTheCommands()
    {
        var original = Recipe.Create(RecipeId, AuthorId, "My Blogs", "All my favorites");
        original.AddIngredient("i1", "Blog A", FeedUrl);
        original.AddIngredient("i2", "Blog B", "https://example.org/rss");
        original.Rename("Better Blogs");
        original.ChangeIngredient("i2", "Blog B2", "https://example.org/atom");
        original.RemoveIngredient("i1");
        original.ChangeDescription(null);

        var rebuilt = Recipe.Rehydrate(original.PendingEvents);

        rebuilt.Id.Should().Be(original.Id);
        rebuilt.AuthorId.Should().Be(original.AuthorId);
        rebuilt.Title.Should().Be(original.Title);
        rebuilt.Description.Should().Be(original.Description);
        rebuilt.Ingredients.Should().Equal(original.Ingredients);
        rebuilt.Version.Should().Be(original.Version);
        rebuilt.PendingEvents.Should().BeEmpty();
        rebuilt.ExpectedVersion.Should().Be(rebuilt.Version);
    }

    [Test]
    public void Rehydrate_FromEmptyHistory_IsRejected()
    {
        var act = () => Recipe.Rehydrate([]);

        act.Should().Throw<DomainException>();
    }

    [Test]
    public void Rehydrated_Recipe_ContinuesWithNewEvents()
    {
        var stored = Recipe.Create(RecipeId, AuthorId, "My Blogs", null);
        var recipe = Recipe.Rehydrate(stored.PendingEvents);

        recipe.Rename("Better Blogs");

        recipe.ExpectedVersion.Should().Be(1);
        recipe.Version.Should().Be(2);
        recipe.PendingEvents.Should().Equal(new RecipeRenamed("Better Blogs"));
    }
}

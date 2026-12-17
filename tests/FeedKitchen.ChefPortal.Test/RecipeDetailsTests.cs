using Bunit;
using FeedKitchen.ChefPortal.Components.Pages;
using FeedKitchen.ChefPortal.Services;
using FeedKitchen.Domain;
using FeedKitchen.Domain.Recipes;
using FeedKitchen.Repositories.Events;
using FeedKitchen.Repositories.Recipes;
using FeedKitchen.Shared.Models;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FeedKitchen.ChefPortal.Test;

public class RecipeDetailsTests
{
    private const string Id = "r1";

    private sealed record Setup(BunitContext Context, IRecipeRepository Recipes, IRecipeQueries Queries, List<Action<Recipe>> Commands);

    private static Setup NewSetup(bool recipeExists = true, Chef? signedIn = null)
    {
        var context = new BunitContext();
        var recipes = Substitute.For<IRecipeRepository>();
        var queries = Substitute.For<IRecipeQueries>();
        var chef = Substitute.For<ICurrentChef>();
        chef.Get(Arg.Any<CancellationToken>()).Returns(signedIn ?? new Chef("chef-1", "Test Chef"));

        var commands = new List<Action<Recipe>>();
        recipes.Update(Arg.Any<string>(), Arg.Any<EventMetadata>(), Arg.Do<Action<Recipe>>(commands.Add), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        queries.Get(Id, Arg.Any<CancellationToken>()).Returns(recipeExists ? SampleRecipe() : null);

        context.Services.AddSingleton(recipes);
        context.Services.AddSingleton(queries);
        context.Services.AddSingleton(chef);
        return new Setup(context, recipes, queries, commands);
    }

    private static RecipeModel SampleRecipe() => new()
    {
        Id = Id,
        Title = "My Blogs",
        Description = "All my favorites",
        AuthorId = "chef-1",
        Author = new AuthorModel { Id = "chef-1", Name = "Ada" },
        LastUpdate = new DateTime(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc),
        Ingredients =
        [
            new IngredientModel { Id = "i1", Title = "Blog A", Url = new Uri("https://example.com/feed.xml") },
            new IngredientModel { Id = "i2", Title = "Blog B", Url = new Uri("https://example.org/rss") },
        ],
    };

    /// <summary>
    /// What the commands the page sent would do to the stored recipe.
    /// </summary>
    private static Recipe ApplyTo(IEnumerable<Action<Recipe>> commands)
    {
        var recipe = Recipe.Rehydrate(
        [
            new RecipeCreated(Id, "chef-1", "My Blogs", "All my favorites"),
            new IngredientAdded("i1", "Blog A", "https://example.com/feed.xml"),
            new IngredientAdded("i2", "Blog B", "https://example.org/rss"),
        ]);
        foreach (var command in commands)
        {
            command(recipe);
        }

        return recipe;
    }

    private static IRenderedComponent<RecipeDetails> Render(Setup s) =>
        s.Context.Render<RecipeDetails>(p => p.Add(x => x.Id, Id));

    [Test]
    public async Task ShowsTheRecipeWithItsIngredients()
    {
        var s = NewSetup();
        await using var _ = s.Context;

        var cut = Render(s);

        cut.Find("h1").TextContent.Should().Be("My Blogs");
        cut.Markup.Should().Contain("Ada");
        cut.Find("#title").GetAttribute("value").Should().Be("My Blogs");
        cut.FindAll("tbody tr").Select(r => r.TextContent).Should().SatisfyRespectively(
            first => first.Should().Contain("Blog A").And.Contain("https://example.com/feed.xml"),
            second => second.Should().Contain("Blog B"));
    }

    [Test]
    public async Task UnknownRecipe_ShowsNotFound()
    {
        var s = NewSetup(recipeExists: false);
        await using var _ = s.Context;

        var cut = Render(s);

        cut.Markup.Should().Contain("Recipe not found.");
    }

    [Test]
    public async Task SaveRecipe_RenamesAndRedescribes()
    {
        var s = NewSetup();
        await using var _ = s.Context;
        var cut = Render(s);

        cut.Find("#title").Change("Better Blogs");
        cut.Find("#description").Change("Updated");
        cut.FindAll("button[type=submit]").Single(b => b.TextContent == "Save recipe").Click();

        cut.WaitForAssertion(() => s.Commands.Should().HaveCount(2));
        var recipe = ApplyTo(s.Commands);
        recipe.Title.Should().Be("Better Blogs");
        recipe.Description.Should().Be("Updated");
        cut.Find(".alert-success").TextContent.Should().Contain("Recipe saved");
    }

    [Test]
    public async Task AddIngredient_SendsTheCommand_AndClearsTheForm()
    {
        var s = NewSetup();
        await using var _ = s.Context;
        var cut = Render(s);

        cut.Find("input[aria-label='New ingredient name']").Change("Blog C");
        cut.Find("input[aria-label='New ingredient feed url']").Change("https://example.net/atom");
        cut.FindAll("button[type=submit]").Single(b => b.TextContent == "Add ingredient").Click();

        cut.WaitForAssertion(() => s.Commands.Should().ContainSingle());
        var added = ApplyTo(s.Commands).Ingredients.Last();
        added.Name.Should().Be("Blog C");
        added.Url.Should().Be("https://example.net/atom");
        added.Id.Should().NotBeNullOrEmpty().And.NotBe("i1").And.NotBe("i2");
        cut.Find("input[aria-label='New ingredient name']").GetAttribute("value").Should().BeNullOrEmpty();
    }

    [Test]
    public async Task AddIngredient_WithABrokenUrl_ShowsTheValidationMessage_AndSendsNothing()
    {
        var s = NewSetup();
        await using var _ = s.Context;
        var cut = Render(s);

        cut.Find("input[aria-label='New ingredient name']").Change("Blog C");
        cut.Find("input[aria-label='New ingredient feed url']").Change("not a url");
        cut.FindAll("button[type=submit]").Single(b => b.TextContent == "Add ingredient").Click();

        cut.WaitForAssertion(() => cut.Find(".validation-message").TextContent.Should().NotBeEmpty());
        s.Commands.Should().BeEmpty();
    }

    [Test]
    public async Task EditIngredient_PrefillsTheForm_AndSendsTheChange()
    {
        var s = NewSetup();
        await using var _ = s.Context;
        var cut = Render(s);

        cut.FindAll("button").First(b => b.TextContent == "Edit").Click();
        var name = cut.Find("input[aria-label='Ingredient name']");
        name.GetAttribute("value").Should().Be("Blog A");
        name.Change("Blog A2");
        cut.Find("input[aria-label='Ingredient feed url']").Change("https://example.com/atom");
        cut.FindAll("button[type=submit]").Single(b => b.TextContent == "Save").Click();

        cut.WaitForAssertion(() => s.Commands.Should().ContainSingle());
        ApplyTo(s.Commands).Ingredients.First(i => i.Id == "i1")
            .Should().Be(new RecipeIngredient("i1", "Blog A2", "https://example.com/atom"));
    }

    [Test]
    public async Task RemoveIngredient_SendsTheCommand()
    {
        var s = NewSetup();
        await using var _ = s.Context;
        var cut = Render(s);

        cut.FindAll("button").Last(b => b.TextContent == "Remove").Click();

        cut.WaitForAssertion(() => s.Commands.Should().ContainSingle());
        ApplyTo(s.Commands).Ingredients.Select(i => i.Id).Should().Equal("i1");
    }

    [Test]
    public async Task RejectedByTheDomain_ShowsTheMessage()
    {
        var s = NewSetup();
        await using var _ = s.Context;
        s.Recipes.Update(Arg.Any<string>(), Arg.Any<EventMetadata>(), Arg.Any<Action<Recipe>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new DomainException("The recipe already has the ingredient 'x'.")));
        var cut = Render(s);

        cut.FindAll("button").First(b => b.TextContent == "Remove").Click();

        cut.WaitForAssertion(() => cut.Find(".alert-danger").TextContent.Should().Contain("already has the ingredient"));
    }

    [Test]
    public async Task ConcurrentChange_ShowsAHint_AndReloadsTheRecipe()
    {
        var s = NewSetup();
        await using var _ = s.Context;
        s.Recipes.Update(Arg.Any<string>(), Arg.Any<EventMetadata>(), Arg.Any<Action<Recipe>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new ConcurrencyException(Id, 3)));
        var cut = Render(s);
        s.Queries.ClearReceivedCalls();

        cut.FindAll("button").First(b => b.TextContent == "Remove").Click();

        cut.WaitForAssertion(() => cut.Find(".alert-danger").TextContent.Should().Contain("at the same time"));
        await s.Queries.Received().Get(Id, Arg.Any<CancellationToken>());
    }

    [Test]
    public void AnotherChefsRecipe_LooksLikeAMissingRecipe_AndNothingIsSent()
    {
        var s = NewSetup(signedIn: new Chef("chef-2", "Other Chef"));

        var cut = Render(s);

        cut.Markup.Should().Contain("Recipe not found").And.NotContain("My Blogs");
        s.Recipes.ReceivedCalls().Should().BeEmpty();
    }

    [Test]
    public void AManager_CanOpenTheRecipeOfAnyChef()
    {
        var s = NewSetup(signedIn: new Chef("manager-1", "Boss", IsManager: true));

        var cut = Render(s);

        cut.Markup.Should().Contain("My Blogs");
    }

    [Test]
    public void AManagersChange_IsStoredWithTheManagerAsActor()
    {
        var s = NewSetup(signedIn: new Chef("manager-1", "Boss", IsManager: true));
        var cut = Render(s);

        cut.FindAll("button").First(b => b.TextContent == "Remove").Click();

        s.Recipes.Received().Update(Id, Arg.Is<EventMetadata>(m => m.ActorId == "manager-1"), Arg.Any<Action<Recipe>>(), Arg.Any<CancellationToken>());
    }
}

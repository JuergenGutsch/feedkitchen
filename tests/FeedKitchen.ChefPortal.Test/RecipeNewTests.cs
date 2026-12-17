using Bunit;
using FeedKitchen.ChefPortal.Components.Pages;
using FeedKitchen.ChefPortal.Services;
using FeedKitchen.Domain;
using FeedKitchen.Domain.Recipes;
using FeedKitchen.Repositories.Events;
using FeedKitchen.Repositories.Recipes;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FeedKitchen.ChefPortal.Test;

public class RecipeNewTests
{
    private static (BunitContext Context, IRecipeRepository Recipes) NewContext()
    {
        var context = new BunitContext();
        var recipes = Substitute.For<IRecipeRepository>();
        var chef = Substitute.For<ICurrentChef>();
        chef.Get(Arg.Any<CancellationToken>()).Returns(new Chef("chef-1", "Test Chef"));
        context.Services.AddSingleton(recipes);
        context.Services.AddSingleton(chef);
        return (context, recipes);
    }

    [Test]
    public async Task Submit_CreatesTheRecipe_AsTheChef_AndOpensIt()
    {
        var (context, recipes) = NewContext();
        await using var _ = context;
        Recipe? created = null;
        EventMetadata? actor = null;
        recipes.Create(Arg.Do<Recipe>(r => created = r), Arg.Do<EventMetadata>(m => actor = m), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        var cut = context.Render<RecipeNew>();

        cut.Find("#title").Change("  My Blogs ");
        cut.Find("#description").Change("All my favorites");
        cut.Find("button[type=submit]").Click();

        cut.WaitForAssertion(() => created.Should().NotBeNull());
        created!.Title.Should().Be("My Blogs");
        created.Description.Should().Be("All my favorites");
        created.AuthorId.Should().Be("chef-1");
        actor!.ActorId.Should().Be("chef-1");
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.Uri.Should().EndWith($"/recipe/{created.Id}");
    }

    [Test]
    public async Task Submit_WithoutTitle_ShowsTheValidationMessage_AndCreatesNothing()
    {
        var (context, recipes) = NewContext();
        await using var _ = context;
        var cut = context.Render<RecipeNew>();

        cut.Find("button[type=submit]").Click();

        cut.WaitForAssertion(() => cut.Find(".validation-message").TextContent.Should().Contain("required"));
        await recipes.DidNotReceiveWithAnyArgs().Create(default!, default!, default);
    }

    [Test]
    public async Task Submit_RejectedByTheDomain_ShowsTheMessage_AndStaysOnThePage()
    {
        var (context, recipes) = NewContext();
        await using var _ = context;
        recipes.Create(Arg.Any<Recipe>(), Arg.Any<EventMetadata>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new DomainException("A recipe with this id already exists.")));
        var cut = context.Render<RecipeNew>();

        cut.Find("#title").Change("My Blogs");
        cut.Find("button[type=submit]").Click();

        cut.WaitForAssertion(() => cut.Find(".alert-danger").TextContent.Should().Contain("already exists"));
        context.Services.GetRequiredService<NavigationManager>().Uri.Should().NotContain("/recipe/");
    }
}

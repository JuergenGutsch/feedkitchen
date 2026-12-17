using Bunit;
using FeedKitchen.ManagerPortal.Components.Pages;
using FeedKitchen.ManagerPortal.Services;
using FeedKitchen.Repositories.Recipes;
using FeedKitchen.Shared.Models;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FeedKitchen.ManagerPortal.Test;

public class RecipesTests
{
    private static RecipeModel Recipe(string title, string authorId, string? author, string? email) => new()
    {
        Id = title,
        Title = title,
        AuthorId = authorId,
        Author = new AuthorModel { Id = authorId, Name = author, Email = email },
    };

    private static BunitContext With(params RecipeModel[] recipes)
    {
        var context = new BunitContext();
        var queries = Substitute.For<IRecipeQueries>();
        queries.GetAll(Arg.Any<CancellationToken>()).Returns(recipes);
        context.Services.AddSingleton(queries);
        return context;
    }

    [Test]
    public void ShowsEveryRecipeWithItsAuthor()
    {
        using var context = With(
            Recipe("Microsoft Blogs", "a1", "chef no 1", "chef1@feedkitchen.example"),
            Recipe("News", "a1", "chef no 1", "chef1@feedkitchen.example"),
            Recipe("Germen Bloggers", "a2", "chef no 2", "chef2@feedkitchen.example"));

        var cut = context.Render<Recipes>();

        var rows = cut.FindAll("tbody tr");
        rows.Should().HaveCount(3);
        rows[0].TextContent.Should().Contain("Microsoft Blogs").And.Contain("chef no 1").And.Contain("chef1@feedkitchen.example");
        rows[2].TextContent.Should().Contain("Germen Bloggers").And.Contain("chef no 2");
        cut.Markup.Should().Contain("3 recipes by 2 authors");
    }

    [Test]
    public void ARecipeWithoutAKnownAuthor_IsStillListed()
    {
        using var context = With(Recipe("Orphan", "gone", null, null));

        var cut = context.Render<Recipes>();

        cut.Find("tbody tr").TextContent.Should().Contain("Orphan").And.Contain("(unknown)");
    }

    [Test]
    public void WithoutRecipes_SaysSo()
    {
        using var context = With();

        context.Render<Recipes>().Markup.Should().Contain("No recipes found");
    }

    [Test]
    public void ThePage_IsForManagersOnly()
    {
        typeof(Recipes).GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true).Cast<AuthorizeAttribute>().Single()
            .Roles.Should().Be(ManagerRole.Name);
    }
}

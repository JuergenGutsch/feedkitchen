using Bunit;
using FeedKitchen.ChefPortal.Components.Pages;
using FeedKitchen.ChefPortal.Services;
using FeedKitchen.Repositories.Recipes;
using FeedKitchen.Shared.Models;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FeedKitchen.ChefPortal.Test;

public class HomeTests
{
    private static RecipeModel Recipe(string id, string title, string authorId, string author) => new()
    {
        Id = id,
        Title = title,
        AuthorId = authorId,
        Author = new AuthorModel { Id = authorId, Name = author },
    };

    private static (BunitContext Context, IRecipeQueries Queries) NewSetup(Chef chef)
    {
        var context = new BunitContext();
        var queries = Substitute.For<IRecipeQueries>();
        queries.GetAll(Arg.Any<CancellationToken>()).Returns([Recipe("r1", "Mine", "chef-1", "chef no 1"), Recipe("r2", "Theirs", "chef-2", "chef no 2")]);
        queries.GetByAuthor("chef-1", Arg.Any<CancellationToken>()).Returns([Recipe("r1", "Mine", "chef-1", "chef no 1")]);
        var current = Substitute.For<ICurrentChef>();
        current.Get(Arg.Any<CancellationToken>()).Returns(chef);
        context.Services.AddSingleton(queries);
        context.Services.AddSingleton(current);
        return (context, queries);
    }

    [Test]
    public void AChef_SeesOnlyTheirOwnRecipes()
    {
        var (context, queries) = NewSetup(new Chef("chef-1", "chef no 1"));

        var cut = context.Render<Home>();

        cut.Markup.Should().Contain("Mine").And.NotContain("Theirs");
        queries.DidNotReceiveWithAnyArgs().GetAll(default);
        queries.DidNotReceiveWithAnyArgs().GetActive(default);
    }

    [Test]
    public void AManager_SeesAllRecipes_WithTheirChefs()
    {
        var (context, _) = NewSetup(new Chef("boss", "manager", IsManager: true));

        var cut = context.Render<Home>();

        cut.Markup.Should().Contain("Mine").And.Contain("Theirs").And.Contain("chef no 2");
    }
}

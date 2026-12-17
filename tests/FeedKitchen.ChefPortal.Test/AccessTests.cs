using FeedKitchen.ChefPortal.Components.Pages;
using FeedKitchen.ChefPortal.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;

namespace FeedKitchen.ChefPortal.Test;

public class AccessTests
{
    [Test]
    [Arguments(typeof(Home))]
    [Arguments(typeof(RecipeNew))]
    [Arguments(typeof(RecipeDetails))]
    public void RecipePages_AreForChefsOnly(Type page)
    {
        var authorize = page.GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true).Cast<AuthorizeAttribute>().Single();

        authorize.Roles.Should().Be(ChefRole.Any);
        ChefRole.Any.Should().Be("chef,manager");
    }

    [Test]
    [Arguments(typeof(AccessDenied))]
    [Arguments(typeof(Error))]
    public void AccessDeniedAndErrorPages_AreOpen(Type page)
    {
        page.GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true).Should().BeEmpty();
    }

    [Test]
    [Arguments(null, "/")]
    [Arguments("", "/")]
    [Arguments("/", "/")]
    [Arguments("/recipe/42", "/recipe/42")]
    [Arguments("/recipe/new?x=1", "/recipe/new?x=1")]
    [Arguments("https://evil.example/", "/")]
    [Arguments("//evil.example/", "/")]
    [Arguments("/\\evil.example/", "/")]
    [Arguments("recipe/42", "/")]
    public void LocalRedirect_NeverLeavesTheApp(string? requested, string expected)
    {
        LocalRedirect.Url(requested).Should().Be(expected);
    }

    [Test]
    [Arguments("chef-1", false, "chef-1", true)]
    [Arguments("chef-1", false, "chef-2", false)]
    [Arguments("chef-1", false, null, false)]
    [Arguments("boss", true, "chef-2", true)]
    [Arguments("boss", true, null, true)]
    public void AChef_MayWorkOnOwnRecipes_AManagerOnAll(string id, bool manager, string? author, bool allowed)
    {
        new Chef(id, "x", manager).MayWorkOn(author).Should().Be(allowed);
    }
}

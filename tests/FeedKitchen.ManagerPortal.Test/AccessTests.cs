using FeedKitchen.ManagerPortal.Components.Pages;
using FeedKitchen.ManagerPortal.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;

namespace FeedKitchen.ManagerPortal.Test;

public class AccessTests
{
    [Test]
    public void Home_IsForManagersOnly()
    {
        var authorize = typeof(Home).GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true).Cast<AuthorizeAttribute>().Single();

        authorize.Roles.Should().Be("manager");
        ManagerRole.Name.Should().Be("manager");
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
    [Arguments("/recipes/42", "/recipes/42")]
    [Arguments("https://evil.example/", "/")]
    [Arguments("//evil.example/", "/")]
    [Arguments("/\\evil.example/", "/")]
    [Arguments("recipes/42", "/")]
    public void LocalRedirect_NeverLeavesTheApp(string? requested, string expected)
    {
        LocalRedirect.Url(requested).Should().Be(expected);
    }
}

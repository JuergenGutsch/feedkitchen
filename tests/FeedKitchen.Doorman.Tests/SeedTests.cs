using System.Security.Claims;
using Duende.IdentityModel;
using FeedKitchen.Doorman;
using FluentAssertions;
using IdentityServerHost.Quickstart.UI;

namespace FeedKitchen.Doorman.Tests;

/// <summary>
/// What a fresh Doorman database starts with.
/// </summary>
public class SeedTests
{
    [Test]
    [Arguments("chef-user1", "chef123", "chef", "chef no 1")]
    [Arguments("chef-user2", "chef123", "chef", "chef no 2")]
    [Arguments("manager-user", "manage123", "manager", "manager")]
    public void FeedKitchenUsers_AreSeeded_WithPasswordRoleAndName(string username, string password, string role, string name)
    {
        var user = TestUsers.Users.Single(u => u.Username == username);

        user.Password.Should().Be(password);
        user.IsActive.Should().BeTrue();
        user.Claims.Where(c => c.Type == JwtClaimTypes.Role).Select(c => c.Value).Should().Equal(role);
        user.Claims.Single(c => c.Type == JwtClaimTypes.Name).Value.Should().Be(name);
        user.Claims.Single(c => c.Type == JwtClaimTypes.Email).Value.Should().EndWith("@feedkitchen.example");
    }

    [Test]
    public void Users_HaveUniqueSubjectsUsernamesAndEmails()
    {
        var users = TestUsers.Users;

        users.Select(u => u.SubjectId).Should().OnlyHaveUniqueItems();
        users.Select(u => u.Username).Should().OnlyHaveUniqueItems();
        users.SelectMany(u => u.Claims.Where(c => c.Type == JwtClaimTypes.Email).Select(c => c.Value))
            .Should().OnlyHaveUniqueItems("an author is identified by the email");
    }

    [Test]
    public void ChefPortalClient_RunsOnTheAspirePort_AndMayAskForEmailAndRoles()
    {
        var client = Config.Clients.Single(c => c.ClientId == "chefportal_client");

        client.RedirectUris.Should().Contain("https://localhost:7075/signin-oidc");
        client.PostLogoutRedirectUris.Should().Contain("https://localhost:7075/signout-callback-oidc");
        client.AllowedScopes.Should().Contain(["openid", "profile", "email", "roles"]);
        client.RequirePkce.Should().BeTrue();
    }

    [Test]
    public void RolesAndEmail_AreIdentityResources_ThatCarryTheClaims()
    {
        var roles = Config.IdentityResources.Single(r => r.Name == "roles");

        roles.UserClaims.Should().Equal(JwtClaimTypes.Role);
        Config.IdentityResources.Select(r => r.Name).Should().Contain("email");
    }

    [Test]
    public void ManagerPortalClient_RunsOnTheAspirePort_AndMayAskForEmailAndRoles()
    {
        var client = Config.Clients.Single(c => c.ClientId == "managerportal_client");

        client.RedirectUris.Should().Contain("https://localhost:7076/signin-oidc");
        client.PostLogoutRedirectUris.Should().Contain("https://localhost:7076/signout-callback-oidc");
        client.AllowedScopes.Should().Contain(["openid", "profile", "email", "roles"]);
        client.RequirePkce.Should().BeTrue();
    }
}

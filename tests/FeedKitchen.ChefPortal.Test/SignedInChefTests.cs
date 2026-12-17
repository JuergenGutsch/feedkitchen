using System.Security.Claims;
using FeedKitchen.ChefPortal.Services;
using FeedKitchen.Repositories.Authors;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Authorization;
using NSubstitute;

namespace FeedKitchen.ChefPortal.Test;

public class SignedInChefTests
{
    private sealed class FakeAuthentication(ClaimsPrincipal user) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(user));
    }

    private static ClaimsPrincipal SignedIn(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, authenticationType: "oidc", nameType: "name", roleType: "role"));

    [Test]
    public async Task Get_FindsOrCreatesTheAuthor_FromNameAndEmail()
    {
        var authors = Substitute.For<IAuthorRepository>();
        authors.EnsureAuthor("chef no 1", "chef1@feedkitchen.example", Arg.Any<CancellationToken>()).Returns("author-1");
        var chef = new SignedInChef(
            new FakeAuthentication(SignedIn(new Claim("name", "chef no 1"), new Claim("email", "chef1@feedkitchen.example"), new Claim("role", "chef"))),
            authors);

        var result = await chef.Get();

        result.Should().Be(new Chef("author-1", "chef no 1"));
    }

    [Test]
    public async Task Get_AsksTheAuthorsOnlyOncePerChef()
    {
        var authors = Substitute.For<IAuthorRepository>();
        authors.EnsureAuthor(Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns("author-1");
        var chef = new SignedInChef(new FakeAuthentication(SignedIn(new Claim("name", "chef no 1"))), authors);

        await chef.Get();
        await chef.Get();

        await authors.Received(1).EnsureAuthor(Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Get_WithoutASignIn_Fails()
    {
        var authors = Substitute.For<IAuthorRepository>();
        var chef = new SignedInChef(new FakeAuthentication(new ClaimsPrincipal(new ClaimsIdentity())), authors);

        var act = () => chef.Get();

        await act.Should().ThrowAsync<InvalidOperationException>();
        await authors.DidNotReceiveWithAnyArgs().EnsureAuthor(default, default, default);
    }

    [Test]
    public async Task Get_WithoutNameAndEmail_Fails()
    {
        var chef = new SignedInChef(new FakeAuthentication(SignedIn(new Claim("sub", "x"))), Substitute.For<IAuthorRepository>());

        var act = () => chef.Get();

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Test]
    [Arguments("chef", false)]
    [Arguments("manager", true)]
    public async Task Get_KnowsManagersFromTheRoleClaim(string role, bool isManager)
    {
        var authors = Substitute.For<IAuthorRepository>();
        authors.EnsureAuthor(Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns("a");
        var chef = new SignedInChef(new FakeAuthentication(SignedIn(new Claim("name", "x"), new Claim("role", role))), authors);

        (await chef.Get()).IsManager.Should().Be(isManager);
    }
}

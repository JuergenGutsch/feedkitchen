using System.Text.Json;
using Duende.IdentityServer.Models;
using FeedKitchen.Doorman;
using FluentAssertions;

namespace FeedKitchen.Doorman.Tests;

/// <summary>
/// The configuration is stored in MongoDB as JSON (see DoormanSeeder), so every model has to survive a round trip.
/// </summary>
public class ConfigurationJsonTests
{
    [Test]
    public void Clients_SurviveJsonRoundTrip()
    {
        foreach (var client in Config.Clients)
        {
            var copy = JsonSerializer.Deserialize<Client>(JsonSerializer.Serialize(client))!;

            copy.ClientId.Should().Be(client.ClientId);
            copy.AllowedGrantTypes.Should().BeEquivalentTo(client.AllowedGrantTypes);
            copy.AllowedScopes.Should().BeEquivalentTo(client.AllowedScopes);
            copy.RedirectUris.Should().BeEquivalentTo(client.RedirectUris);
            copy.PostLogoutRedirectUris.Should().BeEquivalentTo(client.PostLogoutRedirectUris);
            copy.ClientSecrets.Select(s => s.Value).Should().BeEquivalentTo(client.ClientSecrets.Select(s => s.Value));
            copy.RequirePkce.Should().Be(client.RequirePkce);
            copy.AllowOfflineAccess.Should().Be(client.AllowOfflineAccess);
        }
    }

    [Test]
    public void Resources_SurviveJsonRoundTrip()
    {
        foreach (var resource in Config.IdentityResources)
        {
            var copy = JsonSerializer.Deserialize<IdentityResource>(JsonSerializer.Serialize(resource))!;
            copy.Name.Should().Be(resource.Name);
            copy.UserClaims.Should().BeEquivalentTo(resource.UserClaims);
        }

        foreach (var scope in Config.ApiScopes)
        {
            var copy = JsonSerializer.Deserialize<ApiScope>(JsonSerializer.Serialize(scope))!;
            copy.Name.Should().Be(scope.Name);
        }
    }
}

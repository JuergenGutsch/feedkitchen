using System.Security.Claims;
using System.Text.Json;
using Duende.IdentityServer.Models;
using IdentityServerHost.Quickstart.UI;
using MongoDB.Driver;

namespace FeedKitchen.Doorman.Storage;

/// <summary>
/// Copies the default configuration (<see cref="Config"/>) and the demo users into MongoDB.
/// An item is only inserted if it doesn't exist yet, so changes made in the database are kept.
/// </summary>
public class DoormanSeeder(IMongoDatabase database, ILogger<DoormanSeeder> logger)
{
    public async Task SeedAsync()
    {
        var clients = await InsertMissing(Collections.Clients,
            Config.Clients.Select(c => new JsonDocument { Id = c.ClientId, Json = JsonSerializer.Serialize(c) }));
        var identityResources = await InsertMissing(Collections.IdentityResources,
            Config.IdentityResources.Select(r => new JsonDocument { Id = r.Name, Json = JsonSerializer.Serialize(r) }));
        var apiScopes = await InsertMissing(Collections.ApiScopes,
            Config.ApiScopes.Select(s => new JsonDocument { Id = s.Name, Json = JsonSerializer.Serialize(s) }));
        var apiResources = await InsertMissing(Collections.ApiResources,
            Config.ApiResources.Select(r => new JsonDocument { Id = r.Name, Json = JsonSerializer.Serialize(r), Scopes = r.Scopes.ToList() }));

        var users = await InsertMissing(Collections.Users,
            TestUsers.Users.Select(u => new UserDocument
            {
                SubjectId = u.SubjectId,
                Username = u.Username,
                Password = u.Password,
                IsActive = u.IsActive,
                Claims = u.Claims.Select(c => new ClaimDocument { Type = c.Type, Value = c.Value, ValueType = c.ValueType }).ToList()
            }),
            d => d.SubjectId);

        logger.LogInformation(
            "Doorman seed: {Clients} clients, {IdentityResources} identity resources, {ApiScopes} api scopes, {ApiResources} api resources, {Users} users added",
            clients, identityResources, apiScopes, apiResources, users);
    }

    private Task<int> InsertMissing(string collectionName, IEnumerable<JsonDocument> documents)
        => InsertMissing(collectionName, documents, d => d.Id);

    private async Task<int> InsertMissing<T>(string collectionName, IEnumerable<T> documents, Func<T, string> getId)
    {
        var collection = database.GetCollection<T>(collectionName);
        var added = 0;

        foreach (var document in documents)
        {
            var id = getId(document);
            var exists = await collection.Find(Builders<T>.Filter.Eq("_id", id)).AnyAsync();
            if (exists)
                continue;

            await collection.InsertOneAsync(document);
            added++;
        }

        return added;
    }
}

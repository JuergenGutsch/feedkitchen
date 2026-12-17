using System.Text.Json;
using Duende.IdentityServer.Models;
using Duende.IdentityServer.Stores;
using MongoDB.Driver;

namespace FeedKitchen.Doorman.Storage;

public class MongoClientStore(IMongoDatabase database) : IClientStore
{
    private readonly IMongoCollection<JsonDocument> _clients = database.GetCollection<JsonDocument>(Collections.Clients);

    public async Task<Client?> FindClientByIdAsync(string clientId)
    {
        var document = await _clients.Find(x => x.Id == clientId).FirstOrDefaultAsync();
        return document is null ? null : JsonSerializer.Deserialize<Client>(document.Json);
    }
}

public class MongoResourceStore(IMongoDatabase database) : IResourceStore
{
    private readonly IMongoCollection<JsonDocument> _identityResources = database.GetCollection<JsonDocument>(Collections.IdentityResources);
    private readonly IMongoCollection<JsonDocument> _apiScopes = database.GetCollection<JsonDocument>(Collections.ApiScopes);
    private readonly IMongoCollection<JsonDocument> _apiResources = database.GetCollection<JsonDocument>(Collections.ApiResources);

    public async Task<IEnumerable<IdentityResource>> FindIdentityResourcesByScopeNameAsync(IEnumerable<string> scopeNames)
    {
        var names = scopeNames.ToList();
        var documents = await _identityResources.Find(x => names.Contains(x.Id)).ToListAsync();
        return Deserialize<IdentityResource>(documents);
    }

    public async Task<IEnumerable<ApiScope>> FindApiScopesByNameAsync(IEnumerable<string> scopeNames)
    {
        var names = scopeNames.ToList();
        var documents = await _apiScopes.Find(x => names.Contains(x.Id)).ToListAsync();
        return Deserialize<ApiScope>(documents);
    }

    public async Task<IEnumerable<ApiResource>> FindApiResourcesByScopeNameAsync(IEnumerable<string> scopeNames)
    {
        var names = scopeNames.ToList();
        var documents = await _apiResources.Find(x => x.Scopes.Any(s => names.Contains(s))).ToListAsync();
        return Deserialize<ApiResource>(documents);
    }

    public async Task<IEnumerable<ApiResource>> FindApiResourcesByNameAsync(IEnumerable<string> apiResourceNames)
    {
        var names = apiResourceNames.ToList();
        var documents = await _apiResources.Find(x => names.Contains(x.Id)).ToListAsync();
        return Deserialize<ApiResource>(documents);
    }

    public async Task<Resources> GetAllResourcesAsync()
    {
        var identityResources = await _identityResources.Find(FilterDefinition<JsonDocument>.Empty).ToListAsync();
        var apiScopes = await _apiScopes.Find(FilterDefinition<JsonDocument>.Empty).ToListAsync();
        var apiResources = await _apiResources.Find(FilterDefinition<JsonDocument>.Empty).ToListAsync();

        return new Resources(
            Deserialize<IdentityResource>(identityResources),
            Deserialize<ApiResource>(apiResources),
            Deserialize<ApiScope>(apiScopes));
    }

    private static List<T> Deserialize<T>(IEnumerable<JsonDocument> documents)
        => documents.Select(d => JsonSerializer.Deserialize<T>(d.Json)!).ToList();
}

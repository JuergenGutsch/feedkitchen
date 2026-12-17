using Duende.IdentityServer.Models;
using Duende.IdentityServer.Stores;
using MongoDB.Driver;

namespace FeedKitchen.Doorman.Storage;

public class MongoPersistedGrantStore(IMongoDatabase database) : IPersistedGrantStore
{
    private readonly IMongoCollection<PersistedGrantDocument> _grants =
        database.GetCollection<PersistedGrantDocument>(Collections.PersistedGrants);

    public async Task StoreAsync(PersistedGrant grant)
    {
        var document = new PersistedGrantDocument
        {
            Key = grant.Key,
            Type = grant.Type,
            SubjectId = grant.SubjectId,
            SessionId = grant.SessionId,
            ClientId = grant.ClientId,
            Description = grant.Description,
            CreationTime = grant.CreationTime,
            Expiration = grant.Expiration,
            ConsumedTime = grant.ConsumedTime,
            Data = grant.Data
        };

        await _grants.ReplaceOneAsync(x => x.Key == grant.Key, document, new ReplaceOptions { IsUpsert = true });
    }

    public async Task<PersistedGrant?> GetAsync(string key)
    {
        var document = await _grants.Find(x => x.Key == key).FirstOrDefaultAsync();
        return document is null ? null : ToGrant(document);
    }

    public async Task<IEnumerable<PersistedGrant>> GetAllAsync(PersistedGrantFilter filter)
    {
        var documents = await _grants.Find(ToFilter(filter)).ToListAsync();
        return documents.Select(ToGrant).ToList();
    }

    public Task RemoveAsync(string key) => _grants.DeleteOneAsync(x => x.Key == key);

    public Task RemoveAllAsync(PersistedGrantFilter filter) => _grants.DeleteManyAsync(ToFilter(filter));

    private static FilterDefinition<PersistedGrantDocument> ToFilter(PersistedGrantFilter filter)
    {
        var builder = Builders<PersistedGrantDocument>.Filter;
        var filters = new List<FilterDefinition<PersistedGrantDocument>>();

        if (!string.IsNullOrWhiteSpace(filter.ClientId))
            filters.Add(builder.Eq(x => x.ClientId, filter.ClientId));
        if (filter.ClientIds is not null)
            filters.Add(builder.In(x => x.ClientId, filter.ClientIds));
        if (!string.IsNullOrWhiteSpace(filter.SessionId))
            filters.Add(builder.Eq(x => x.SessionId, filter.SessionId));
        if (!string.IsNullOrWhiteSpace(filter.SubjectId))
            filters.Add(builder.Eq(x => x.SubjectId, filter.SubjectId));
        if (!string.IsNullOrWhiteSpace(filter.Type))
            filters.Add(builder.Eq(x => x.Type, filter.Type));
        if (filter.Types is not null)
            filters.Add(builder.In(x => x.Type, filter.Types));

        return filters.Count == 0 ? builder.Empty : builder.And(filters);
    }

    private static PersistedGrant ToGrant(PersistedGrantDocument d) => new()
    {
        Key = d.Key,
        Type = d.Type,
        SubjectId = d.SubjectId,
        SessionId = d.SessionId,
        ClientId = d.ClientId,
        Description = d.Description,
        CreationTime = d.CreationTime,
        Expiration = d.Expiration,
        ConsumedTime = d.ConsumedTime,
        Data = d.Data
    };
}

/// <summary>
/// Stores the keys of IdentityServer's automatic key management in the database
/// instead of a local "keys" folder.
/// </summary>
public class MongoSigningKeyStore(IMongoDatabase database) : ISigningKeyStore
{
    private readonly IMongoCollection<SigningKeyDocument> _keys =
        database.GetCollection<SigningKeyDocument>(Collections.SigningKeys);

    public async Task<IEnumerable<SerializedKey>> LoadKeysAsync()
    {
        var documents = await _keys.Find(FilterDefinition<SigningKeyDocument>.Empty).ToListAsync();
        return documents.Select(d => new SerializedKey
        {
            Id = d.Id,
            Version = d.Version,
            Created = d.Created,
            Algorithm = d.Algorithm,
            IsX509Certificate = d.IsX509Certificate,
            Data = d.Data,
            DataProtected = d.DataProtected
        }).ToList();
    }

    public Task StoreKeyAsync(SerializedKey key)
    {
        var document = new SigningKeyDocument
        {
            Id = key.Id,
            Version = key.Version,
            Created = key.Created,
            Algorithm = key.Algorithm,
            IsX509Certificate = key.IsX509Certificate,
            Data = key.Data,
            DataProtected = key.DataProtected
        };

        return _keys.ReplaceOneAsync(x => x.Id == key.Id, document, new ReplaceOptions { IsUpsert = true });
    }

    public Task DeleteKeyAsync(string id) => _keys.DeleteOneAsync(x => x.Id == id);
}

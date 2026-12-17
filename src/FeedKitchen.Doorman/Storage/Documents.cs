using MongoDB.Bson.Serialization.Attributes;

namespace FeedKitchen.Doorman.Storage;

/// <summary>
/// Collection names used by Doorman in the shared MongoDB database.
/// </summary>
public static class Collections
{
    public const string Clients = "doorman.clients";
    public const string IdentityResources = "doorman.identityResources";
    public const string ApiScopes = "doorman.apiScopes";
    public const string ApiResources = "doorman.apiResources";
    public const string PersistedGrants = "doorman.persistedGrants";
    public const string SigningKeys = "doorman.signingKeys";
    public const string Users = "doorman.users";
}

/// <summary>
/// IdentityServer configuration models (clients, resources, scopes) are stored as JSON,
/// so the full model round-trips without mapping every property.
/// </summary>
public class JsonDocument
{
    [BsonId]
    public required string Id { get; set; }

    public required string Json { get; set; }

    /// <summary>Scope names an API resource contains, for lookups by scope.</summary>
    public List<string> Scopes { get; set; } = [];
}

public class PersistedGrantDocument
{
    [BsonId]
    public required string Key { get; set; }

    public string? Type { get; set; }
    public string? SubjectId { get; set; }
    public string? SessionId { get; set; }
    public string? ClientId { get; set; }
    public string? Description { get; set; }
    public DateTime CreationTime { get; set; }
    public DateTime? Expiration { get; set; }
    public DateTime? ConsumedTime { get; set; }
    public string? Data { get; set; }
}

public class SigningKeyDocument
{
    [BsonId]
    public required string Id { get; set; }

    public int Version { get; set; }
    public DateTime Created { get; set; }
    public string? Algorithm { get; set; }
    public bool IsX509Certificate { get; set; }
    public string? Data { get; set; }
    public bool DataProtected { get; set; }
}

public class ClaimDocument
{
    public required string Type { get; set; }
    public required string Value { get; set; }
    public string? ValueType { get; set; }
}

public class UserDocument
{
    [BsonId]
    public required string SubjectId { get; set; }

    public required string Username { get; set; }

    /// <summary>Only set for the local demo users. External (Google, ...) users have no password.</summary>
    public string? Password { get; set; }

    public string? ProviderName { get; set; }
    public string? ProviderSubjectId { get; set; }
    public bool IsActive { get; set; } = true;
    public List<ClaimDocument> Claims { get; set; } = [];
}

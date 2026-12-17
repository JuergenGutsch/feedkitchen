using System.Security.Claims;
using Duende.IdentityModel;
using Duende.IdentityServer.Extensions;
using System.IdentityModel.Tokens.Jwt;
using Duende.IdentityServer.Models;
using Duende.IdentityServer.Services;
using Duende.IdentityServer.Test;
using MongoDB.Driver;

namespace FeedKitchen.Doorman.Storage;

/// <summary>
/// MongoDB based replacement for IdentityServer's in-memory <c>TestUserStore</c>.
/// Returns <see cref="TestUser"/> so the quickstart UI can keep using it.
/// </summary>
public class MongoUserStore(IMongoDatabase database)
{
    private readonly IMongoCollection<UserDocument> _users = database.GetCollection<UserDocument>(Collections.Users);

    public async Task<bool> ValidateCredentialsAsync(string username, string password)
    {
        var user = await _users.Find(x => x.Username == username && x.IsActive).FirstOrDefaultAsync();
        return user?.Password is not null && user.Password == password;
    }

    public async Task<TestUser?> FindBySubjectIdAsync(string subjectId)
        => ToUser(await _users.Find(x => x.SubjectId == subjectId).FirstOrDefaultAsync());

    public async Task<TestUser?> FindByUsernameAsync(string username)
        => ToUser(await _users.Find(x => x.Username == username).FirstOrDefaultAsync());

    public async Task<TestUser?> FindByExternalProviderAsync(string provider, string userId)
        => ToUser(await _users.Find(x => x.ProviderName == provider && x.ProviderSubjectId == userId).FirstOrDefaultAsync());

    public async Task<TestUser> AutoProvisionUserAsync(string provider, string userId, List<Claim> claims)
    {
        // create a list of claims that we want to transfer into our store
        var filtered = new List<Claim>();

        foreach (var claim in claims)
        {
            // if the external system sends a display name - translate that to the standard OIDC name claim
            if (claim.Type == ClaimTypes.Name)
            {
                filtered.Add(new Claim(JwtClaimTypes.Name, claim.Value));
            }
            // if the JWT handler has an outbound mapping to an OIDC claim use that
            else if (JwtSecurityTokenHandler.DefaultOutboundClaimTypeMap.TryGetValue(claim.Type, out var mapped))
            {
                filtered.Add(new Claim(mapped, claim.Value));
            }
            // copy the claim as-is
            else
            {
                filtered.Add(claim);
            }
        }

        // if no display name was provided, try to construct by first and/or last name
        if (!filtered.Any(x => x.Type == JwtClaimTypes.Name))
        {
            var first = filtered.FirstOrDefault(x => x.Type == JwtClaimTypes.GivenName)?.Value;
            var last = filtered.FirstOrDefault(x => x.Type == JwtClaimTypes.FamilyName)?.Value;
            if (first is not null && last is not null)
                filtered.Add(new Claim(JwtClaimTypes.Name, first + " " + last));
            else if (first is not null)
                filtered.Add(new Claim(JwtClaimTypes.Name, first));
            else if (last is not null)
                filtered.Add(new Claim(JwtClaimTypes.Name, last));
        }

        // create a new unique subject id
        var subjectId = CryptoRandom.CreateUniqueId(format: CryptoRandom.OutputFormat.Hex);

        // check if a display name is available, otherwise fallback to subject id
        var name = filtered.FirstOrDefault(c => c.Type == JwtClaimTypes.Name)?.Value ?? subjectId;

        var document = new UserDocument
        {
            SubjectId = subjectId,
            Username = name,
            ProviderName = provider,
            ProviderSubjectId = userId,
            Claims = filtered.Select(c => new ClaimDocument { Type = c.Type, Value = c.Value, ValueType = c.ValueType }).ToList()
        };

        await _users.InsertOneAsync(document);

        return ToUser(document)!;
    }

    internal static TestUser? ToUser(UserDocument? d) => d is null ? null : new TestUser
    {
        SubjectId = d.SubjectId,
        Username = d.Username,
        Password = d.Password,
        ProviderName = d.ProviderName,
        ProviderSubjectId = d.ProviderSubjectId,
        IsActive = d.IsActive,
        Claims = d.Claims.Select(c => c.ValueType is null ? new Claim(c.Type, c.Value) : new Claim(c.Type, c.Value, c.ValueType)).ToList()
    };
}

/// <summary>
/// Issues the claims of the stored users, like IdentityServer's TestUserProfileService.
/// </summary>
public class MongoProfileService(MongoUserStore users) : IProfileService
{
    public async Task GetProfileDataAsync(ProfileDataRequestContext context)
    {
        var user = await users.FindBySubjectIdAsync(context.Subject.GetSubjectId());
        if (user is not null)
        {
            context.AddRequestedClaims(user.Claims);
        }
    }

    public async Task IsActiveAsync(IsActiveContext context)
    {
        var user = await users.FindBySubjectIdAsync(context.Subject.GetSubjectId());
        context.IsActive = user?.IsActive ?? false;
    }
}

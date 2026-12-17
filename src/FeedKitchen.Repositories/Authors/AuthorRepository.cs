using FeedKitchen.Shared.Models;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace FeedKitchen.Repositories.Authors;

/// <summary>
/// The people recipes are written by. Recipe events only carry the author id, name and email live here.
/// </summary>
public interface IAuthorRepository
{
    /// <summary>
    /// Returns the id of the author with this email (or, without an email, this name) and creates the author
    /// if there is none.
    /// </summary>
    Task<string> EnsureAuthor(string? name, string? email, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, AuthorModel>> GetAuthors(IEnumerable<string> ids, CancellationToken cancellationToken = default);
}

public class AuthorRepository : IAuthorRepository
{
    public const string CollectionName = "authors";

    private readonly IMongoCollection<AuthorDocument> _authors;

    public AuthorRepository(IMongoDatabase database)
    {
        _authors = database.GetCollection<AuthorDocument>(CollectionName);
    }

    /// <summary>
    /// Returns the id of the author with this email (or, without an email, this name) and creates the author
    /// if there is none. Atomic: two parallel calls end up with the same author.
    /// </summary>
    public async Task<string> EnsureAuthor(string? name, string? email, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();
        var normalizedName = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        if (normalizedEmail is null && normalizedName is null)
        {
            throw new ArgumentException("An author needs a name or an email.");
        }

        // The email identifies a person; a name alone only does when there is no email.
        var filter = normalizedEmail is not null
            ? Builders<AuthorDocument>.Filter.Eq(a => a.Email, normalizedEmail)
            : Builders<AuthorDocument>.Filter.And(
                Builders<AuthorDocument>.Filter.Eq(a => a.Name, normalizedName),
                Builders<AuthorDocument>.Filter.Eq(a => a.Email, null));

        var update = Builders<AuthorDocument>.Update
            .SetOnInsert(a => a.Id, ObjectId.GenerateNewId().ToString())
            .SetOnInsert(a => a.Name, normalizedName)
            .SetOnInsert(a => a.Email, normalizedEmail);

        var author = await _authors.FindOneAndUpdateAsync(
            filter,
            update,
            new FindOneAndUpdateOptions<AuthorDocument> { IsUpsert = true, ReturnDocument = ReturnDocument.After },
            cancellationToken);

        return author.Id;
    }

    public async Task<IReadOnlyDictionary<string, AuthorModel>> GetAuthors(
        IEnumerable<string> ids,
        CancellationToken cancellationToken = default)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0)
        {
            return new Dictionary<string, AuthorModel>();
        }

        var authors = await _authors.Find(a => idList.Contains(a.Id)).ToListAsync(cancellationToken);

        return authors.ToDictionary(
            a => a.Id,
            a => new AuthorModel { Id = a.Id, Name = a.Name, Email = a.Email });
    }

    private sealed class AuthorDocument
    {
        [BsonId]
        public string Id { get; set; } = string.Empty;

        [BsonElement("name")]
        public string? Name { get; set; }

        [BsonElement("email")]
        public string? Email { get; set; }
    }
}

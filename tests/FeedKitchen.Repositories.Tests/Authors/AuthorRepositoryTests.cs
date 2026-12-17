using FeedKitchen.Repositories.Authors;
using FeedKitchen.Repositories.Tests.Events;
using FluentAssertions;
using MongoDB.Bson;
using MongoDB.Driver;

namespace FeedKitchen.Repositories.Tests.Authors;

public class AuthorRepositoryTests
{
    private static async Task<(AuthorRepository Repo, IMongoDatabase Db)> Setup()
    {
        var db = await MongoContainerFixture.CreateDatabase();
        return (new AuthorRepository(db), db);
    }

    [Test]
    public async Task EnsureAuthor_ByEmail_ReturnsTheSameAuthor_IgnoringCaseAndSpaces()
    {
        var (repo, db) = await Setup();

        var first = await repo.EnsureAuthor("Ada", "ada@example.com");
        var second = await repo.EnsureAuthor("Ada Lovelace", "  ADA@Example.com ");

        second.Should().Be(first);
        (await db.GetCollection<BsonDocument>("authors").CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty)).Should().Be(1);
    }

    [Test]
    public async Task EnsureAuthor_WithDifferentEmails_CreatesDifferentAuthors_EvenWithTheSameName()
    {
        var (repo, _) = await Setup();

        var first = await repo.EnsureAuthor("Alex", "alex1@example.com");
        var second = await repo.EnsureAuthor("Alex", "alex2@example.com");

        second.Should().NotBe(first);
    }

    [Test]
    public async Task EnsureAuthor_WithoutEmail_IdentifiesByName()
    {
        var (repo, _) = await Setup();

        var first = await repo.EnsureAuthor("Ada", null);
        var second = await repo.EnsureAuthor("Ada", null);

        second.Should().Be(first);
    }

    [Test]
    public async Task EnsureAuthor_InParallel_CreatesOnlyOneAuthor()
    {
        var (repo, db) = await Setup();

        var ids = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => repo.EnsureAuthor("Ada", "ada@example.com"))));

        ids.Distinct().Should().HaveCount(1);
        (await db.GetCollection<BsonDocument>("authors").CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty)).Should().Be(1);
    }

    [Test]
    public async Task EnsureAuthor_WithoutNameAndEmail_IsRejected()
    {
        var (repo, _) = await Setup();

        var act = () => repo.EnsureAuthor(" ", null);

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Test]
    public async Task GetAuthors_ReturnsTheRequestedOnes()
    {
        var (repo, _) = await Setup();
        var ada = await repo.EnsureAuthor("Ada", "ada@example.com");
        await repo.EnsureAuthor("Bob", "bob@example.com");

        var authors = await repo.GetAuthors([ada, ada, "unknown"]);

        authors.Keys.Should().Equal(ada);
        authors[ada].Name.Should().Be("Ada");
        authors[ada].Email.Should().Be("ada@example.com");
        (await repo.GetAuthors([])).Should().BeEmpty();
    }
}

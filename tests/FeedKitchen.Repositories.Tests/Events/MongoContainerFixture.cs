using MongoDB.Driver;
using Testcontainers.MongoDb;

namespace FeedKitchen.Repositories.Tests.Events;

/// <summary>
/// One throwaway MongoDB container per test run, started on first use (so tests that don't need a
/// database don't need Docker). Every test gets its own database inside it.
/// </summary>
public static class MongoContainerFixture
{
    private static readonly Lazy<Task<MongoDbContainer>> Container = new(async () =>
    {
        var container = new MongoDbBuilder("mongo:8").Build();
        await container.StartAsync();
        return container;
    });

    public static async Task<IMongoDatabase> CreateDatabase()
    {
        var container = await Container.Value;
        var client = new MongoClient(container.GetConnectionString());
        return client.GetDatabase("test_" + Guid.NewGuid().ToString("N"));
    }

    [After(Assembly)]
    public static async Task Stop()
    {
        if (Container.IsValueCreated)
        {
            await (await Container.Value).DisposeAsync();
        }
    }
}

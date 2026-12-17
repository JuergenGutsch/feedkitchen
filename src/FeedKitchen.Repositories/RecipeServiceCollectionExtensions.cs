using FeedKitchen.Repositories.Authors;
using FeedKitchen.Repositories.Events;
using FeedKitchen.Repositories.Recipes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace FeedKitchen.Repositories;

public static class RecipeServiceCollectionExtensions
{
    /// <summary>
    /// What a service needs to read recipes. Needs an <c>IMongoDatabase</c> (<c>builder.AddMongoDBClient(...)</c>).
    /// Call <see cref="CatchUpRecipes"/> on startup so the read model is in line with the events.
    /// </summary>
    public static IServiceCollection AddRecipeQueries(this IServiceCollection services)
    {
        services.TryAddSingleton<IAuthorRepository, AuthorRepository>();
        services.TryAddSingleton<IRecipeQueries, RecipeQueries>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<RecipeEventStore>();
        services.TryAddSingleton<IRecipeEventStore>(sp => sp.GetRequiredService<RecipeEventStore>());
        services.TryAddSingleton<IRecipeProjection, RecipeProjection>();
        return services;
    }

    /// <summary>
    /// Everything to change recipes (and to read them): <see cref="IRecipeRepository"/>, event store, projection, queries.
    /// Needs an <c>IMongoDatabase</c>. Call <see cref="EnsureRecipeStore"/> once on startup.
    /// </summary>
    public static IServiceCollection AddRecipeCommands(this IServiceCollection services)
    {
        services.AddRecipeQueries();
        services.TryAddSingleton<IRecipeRepository, RecipeRepository>();
        return services;
    }

    /// <summary>
    /// Brings the read model in line with the events: applies every event a recipe is missing (for example after a
    /// failed update of the read model). Non-destructive and idempotent, so any number of services can run it at the
    /// same time. A failure is logged and does not stop the service: the read model is then as stale as before.
    /// </summary>
    /// <returns>The number of recipes that could not be brought up to date.</returns>
    public static async Task<int> CatchUpRecipes(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("FeedKitchen.Repositories.RecipeCatchUp");
        var projection = services.GetRequiredService<IRecipeProjection>();
        var failed = 0;

        try
        {
            foreach (var recipeId in await services.GetRequiredService<IRecipeEventStore>().ListRecipeIds(cancellationToken))
            {
                try
                {
                    await projection.CatchUp(recipeId, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    failed++;
                    logger.LogWarning(ex, "The read model of recipe {RecipeId} could not be brought up to date.", recipeId);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The recipes could not be listed, the read model was not brought up to date.");
            return -1;
        }

        return failed;
    }

    /// <summary>
    /// Creates the indexes the event store relies on. Safe to run on every start.
    /// </summary>
    public static Task EnsureRecipeStore(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        return services.GetRequiredService<RecipeEventStore>().EnsureIndexes(cancellationToken);
    }
}

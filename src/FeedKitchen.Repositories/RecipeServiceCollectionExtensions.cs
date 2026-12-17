using FeedKitchen.Repositories.Authors;
using FeedKitchen.Repositories.Events;
using FeedKitchen.Repositories.Recipes;
using Microsoft.Extensions.DependencyInjection;

namespace FeedKitchen.Repositories;

public static class RecipeServiceCollectionExtensions
{
    /// <summary>
    /// What a service needs to read recipes. Needs an <c>IMongoDatabase</c> (<c>builder.AddMongoDBClient(...)</c>).
    /// </summary>
    public static IServiceCollection AddRecipeQueries(this IServiceCollection services)
    {
        services.AddSingleton<IAuthorRepository, AuthorRepository>();
        services.AddSingleton<IRecipeQueries, RecipeQueries>();
        return services;
    }

    /// <summary>
    /// Everything to change recipes (and to read them): <see cref="IRecipeRepository"/>, event store, projection, queries.
    /// Needs an <c>IMongoDatabase</c>. Call <see cref="EnsureRecipeStore"/> once on startup.
    /// </summary>
    public static IServiceCollection AddRecipeCommands(this IServiceCollection services)
    {
        services.AddRecipeQueries();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<RecipeEventStore>();
        services.AddSingleton<IRecipeEventStore>(sp => sp.GetRequiredService<RecipeEventStore>());
        services.AddSingleton<IRecipeProjection, RecipeProjection>();
        services.AddSingleton<IRecipeRepository, RecipeRepository>();
        return services;
    }

    /// <summary>
    /// Creates the indexes the event store relies on. Safe to run on every start.
    /// </summary>
    public static Task EnsureRecipeStore(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        return services.GetRequiredService<RecipeEventStore>().EnsureIndexes(cancellationToken);
    }
}

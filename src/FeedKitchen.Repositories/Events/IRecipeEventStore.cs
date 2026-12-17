using FeedKitchen.Domain.Recipes;

namespace FeedKitchen.Repositories.Events;

/// <summary>
/// Append-only storage of the events of recipes: one stream per recipe, versions starting at 1.
/// </summary>
public interface IRecipeEventStore
{
    /// <summary>
    /// Appends one event to the stream of a recipe. It becomes version <paramref name="expectedVersion"/> + 1.
    /// </summary>
    /// <remarks>
    /// One event per call on purpose: MongoDB without transactions can only guarantee a single document.
    /// A command therefore raises exactly one event.
    /// </remarks>
    /// <exception cref="ConcurrencyException">The stream isn't at <paramref name="expectedVersion"/>.</exception>
    Task Append(
        string recipeId,
        int expectedVersion,
        RecipeEvent recipeEvent,
        EventMetadata metadata,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the events of a recipe in order, optionally only those after a given version.
    /// An unknown recipe has an empty stream.
    /// </summary>
    Task<IReadOnlyList<StoredRecipeEvent>> Load(
        string recipeId,
        int afterVersion = 0,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The ids of all recipes that have a stream. Used to rebuild the read side.
    /// </summary>
    Task<IReadOnlyList<string>> ListRecipeIds(CancellationToken cancellationToken = default);
}

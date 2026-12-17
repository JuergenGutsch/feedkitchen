using FeedKitchen.Domain.Recipes;

namespace FeedKitchen.Repositories.Events;

/// <summary>
/// Who caused an event. Stored next to the event, not inside it.
/// </summary>
/// <param name="ActorId">The chef (or system component) that issued the command.</param>
/// <param name="CorrelationId">Optional id to group the events of one request or import.</param>
public sealed record EventMetadata(string ActorId, string? CorrelationId = null);

/// <summary>
/// A <see cref="RecipeEvent"/> together with its envelope as stored in the event store.
/// </summary>
public sealed record StoredRecipeEvent(
    string RecipeId,
    int Version,
    DateTime OccurredAt,
    string ActorId,
    string? CorrelationId,
    RecipeEvent Event);

/// <summary>
/// The stream of a recipe has changed since it was loaded (or isn't at the expected version).
/// The command has to be retried against the current state.
/// </summary>
public class ConcurrencyException(string recipeId, int expectedVersion, Exception? inner = null)
    : Exception($"The event stream of recipe '{recipeId}' is not at the expected version {expectedVersion}.", inner)
{
    public string RecipeId { get; } = recipeId;

    public int ExpectedVersion { get; } = expectedVersion;
}

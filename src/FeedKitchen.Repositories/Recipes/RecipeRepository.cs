using FeedKitchen.Domain;
using FeedKitchen.Domain.Recipes;
using FeedKitchen.Repositories.Events;
using Microsoft.Extensions.Logging;

namespace FeedKitchen.Repositories.Recipes;

/// <summary>
/// The command side of recipes: stores what the <see cref="Recipe"/> aggregate decides. Callers use the aggregate's
/// own methods as the commands; the repository takes care of loading, storing, conflicts and the read model.
/// Commands return nothing: callers generate ids themselves and read the result through <see cref="IRecipeQueries"/>.
/// </summary>
public interface IRecipeRepository
{
    /// <summary>
    /// Stores a recipe created with <see cref="Recipe.Create"/>.
    /// </summary>
    /// <exception cref="DomainException">A recipe with this id already exists.</exception>
    Task Create(Recipe recipe, EventMetadata metadata, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads a recipe, lets <paramref name="command"/> change it and stores the result. The command must call
    /// exactly one behaviour method of the recipe (one command, one event) and must have no side effects of its own:
    /// when somebody else changed the recipe in between, it runs again on the new state.
    /// </summary>
    /// <exception cref="RecipeNotFoundException">There is no such recipe.</exception>
    /// <exception cref="DomainException">The recipe rejects the command.</exception>
    /// <exception cref="ConcurrencyException">The recipe kept changing during several attempts.</exception>
    Task Update(string recipeId, EventMetadata metadata, Action<Recipe> command, CancellationToken cancellationToken = default);
}

public class RecipeRepository : IRecipeRepository
{
    private const int MaxAttempts = 3;

    private readonly IRecipeEventStore _eventStore;
    private readonly IRecipeProjection _projection;
    private readonly ILogger<RecipeRepository> _logger;

    public RecipeRepository(IRecipeEventStore eventStore, IRecipeProjection projection, ILogger<RecipeRepository> logger)
    {
        _eventStore = eventStore;
        _projection = projection;
        _logger = logger;
    }

    public async Task Create(Recipe recipe, EventMetadata metadata, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        if (recipe.ExpectedVersion != 0 || recipe.PendingEvents.Count != 1)
        {
            throw new ArgumentException(
                "Create takes a recipe fresh from Recipe.Create: a stored recipe is changed with Update, and one command raises one event.",
                nameof(recipe));
        }

        try
        {
            await _eventStore.Append(recipe.Id, 0, recipe.PendingEvents[0], metadata, cancellationToken);
        }
        catch (ConcurrencyException)
        {
            throw new DomainException($"A recipe with the id '{recipe.Id}' already exists.");
        }

        recipe.MarkEventsAsStored();
        await UpdateReadModel(recipe.Id, cancellationToken);
    }

    public async Task Update(string recipeId, EventMetadata metadata, Action<Recipe> command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        for (var attempt = 1; ; attempt++)
        {
            var history = await _eventStore.Load(recipeId, 0, cancellationToken);
            if (history.Count == 0)
            {
                throw new RecipeNotFoundException(recipeId);
            }

            var recipe = Recipe.Rehydrate(history.Select(e => e.Event));
            command(recipe);

            if (recipe.PendingEvents.Count == 0)
            {
                return; // nothing changed, so there is nothing to record
            }

            if (recipe.PendingEvents.Count > 1)
            {
                throw new InvalidOperationException(
                    "A command must raise a single event: call one behaviour method of the recipe per Update.");
            }

            try
            {
                await _eventStore.Append(recipeId, recipe.ExpectedVersion, recipe.PendingEvents[0], metadata, cancellationToken);
                break;
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts)
            {
                // somebody changed the recipe in between: decide again on the new state
                _logger.LogDebug("Recipe {RecipeId} changed concurrently, retrying (attempt {Attempt})", recipeId, attempt);
            }
        }

        await UpdateReadModel(recipeId, cancellationToken);
    }

    /// <summary>
    /// The event is stored, so the command succeeded. If the read model can't be updated now, the next update
    /// of this recipe (or a rebuild) catches up.
    /// </summary>
    private async Task UpdateReadModel(string recipeId, CancellationToken cancellationToken)
    {
        try
        {
            await _projection.CatchUp(recipeId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "The read model of recipe {RecipeId} could not be updated; it will catch up later", recipeId);
        }
    }
}

public class RecipeNotFoundException(string recipeId) : Exception($"There is no recipe '{recipeId}'.")
{
    public string RecipeId { get; } = recipeId;
}

using FeedKitchen.Domain.Recipes;
using FeedKitchen.Repositories.Events;
using MongoDB.Driver;

namespace FeedKitchen.Repositories.Recipes;

/// <summary>
/// Keeps the <c>recipes</c> read model in line with the event streams.
/// </summary>
public interface IRecipeProjection
{
    /// <summary>
    /// Applies all events of a recipe the read model hasn't seen yet. Safe to call at any time, any number of times.
    /// </summary>
    Task CatchUp(string recipeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Throws the read model of a recipe away and builds it again from its events.
    /// </summary>
    Task Rebuild(string recipeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Rebuilds the read model of every recipe that has events.
    /// </summary>
    Task RebuildAll(CancellationToken cancellationToken = default);
}

/// <summary>
/// The document stores the version it has applied and an event is applied only when it is the next one, so the
/// projection is idempotent and needs no transaction: a retry, a concurrent projector or a gap after a failed
/// update all end in the same state.
/// </summary>
public class RecipeProjection : IRecipeProjection
{
    private const int MaxAttempts = 5;

    private readonly IMongoCollection<RecipeDocument> _recipes;
    private readonly IRecipeEventStore _eventStore;

    public RecipeProjection(IMongoDatabase database, IRecipeEventStore eventStore)
    {
        _recipes = database.GetCollection<RecipeDocument>(RecipeDocument.CollectionName);
        _eventStore = eventStore;
    }

    public async Task CatchUp(string recipeId, CancellationToken cancellationToken = default)
    {
        // An attempt only fails when somebody else moved the document forward, so as long as the version keeps
        // advancing between attempts the others are doing the work and we simply look again. Only attempts that
        // get nowhere count towards giving up.
        var lastVersion = -1;
        var stalled = 0;

        while (stalled < MaxAttempts)
        {
            var current = await _recipes
                .Find(r => r.Id == recipeId)
                .Project(r => r.Version)
                .FirstOrDefaultAsync(cancellationToken);

            stalled = current == lastVersion ? stalled + 1 : 0;
            lastVersion = current;

            var events = await _eventStore.Load(recipeId, current, cancellationToken);
            if (events.Count == 0)
            {
                return;
            }

            var caughtUp = true;
            foreach (var storedEvent in events)
            {
                if (!await TryApply(storedEvent, cancellationToken))
                {
                    // someone else advanced the document: look at where it is now
                    caughtUp = false;
                    break;
                }
            }

            if (caughtUp)
            {
                return;
            }
        }

        throw new InvalidOperationException(
            $"The read model of recipe '{recipeId}' could not be brought up to date after {MaxAttempts} attempts without progress.");
    }

    public async Task Rebuild(string recipeId, CancellationToken cancellationToken = default)
    {
        await _recipes.DeleteOneAsync(r => r.Id == recipeId, cancellationToken);
        await CatchUp(recipeId, cancellationToken);
    }

    public async Task RebuildAll(CancellationToken cancellationToken = default)
    {
        foreach (var recipeId in await _eventStore.ListRecipeIds(cancellationToken))
        {
            await Rebuild(recipeId, cancellationToken);
        }
    }

    /// <summary>
    /// Returns false when the document is not at the version before this event (so nothing was changed).
    /// </summary>
    private async Task<bool> TryApply(StoredRecipeEvent stored, CancellationToken cancellationToken)
    {
        var filter = Builders<RecipeDocument>.Filter;
        var update = Builders<RecipeDocument>.Update;

        if (stored.Event is RecipeCreated created)
        {
            try
            {
                await _recipes.InsertOneAsync(
                    new RecipeDocument
                    {
                        Id = created.RecipeId,
                        Title = created.Title,
                        Description = created.Description,
                        AuthorId = created.AuthorId,
                        LastUpdate = stored.OccurredAt,
                        Version = stored.Version,
                    },
                    cancellationToken: cancellationToken);
                return true;
            }
            catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
            {
                return false;
            }
        }

        var atPreviousVersion = filter.And(
            filter.Eq(r => r.Id, stored.RecipeId),
            filter.Eq(r => r.Version, stored.Version - 1));

        UpdateDefinition<RecipeDocument> change;
        FilterDefinition<RecipeDocument> target = atPreviousVersion;

        switch (stored.Event)
        {
            case RecipeRenamed e:
                change = update.Set(r => r.Title, e.Title);
                break;
            case RecipeAssigned e:
                change = update.Set(r => r.AuthorId, e.AuthorId);
                break;
            case RecipeDescriptionChanged e:
                change = e.Description is null
                    ? update.Unset(r => r.Description)
                    : update.Set(r => r.Description, e.Description);
                break;
            case IngredientAdded e:
                change = update.Push(r => r.Ingredients, new IngredientDocument { Id = e.IngredientId, Name = e.Name, Url = e.Url });
                break;
            case IngredientChanged e:
                target = filter.And(atPreviousVersion, filter.ElemMatch(r => r.Ingredients, i => i.Id == e.IngredientId));
                change = update
                    .Set("ingredients.$.name", e.Name) // $ = the element matched by the ElemMatch above
                    .Set("ingredients.$.url", e.Url);
                break;
            case IngredientRemoved e:
                change = update.PullFilter(r => r.Ingredients, i => i.Id == e.IngredientId);
                break;
            default:
                throw new InvalidOperationException($"The projection doesn't know the event '{stored.Event.GetType().Name}'.");
        }

        var result = await _recipes.UpdateOneAsync(
            target,
            update.Combine(change, update.Set(r => r.Version, stored.Version), update.Set(r => r.LastUpdate, stored.OccurredAt)),
            cancellationToken: cancellationToken);

        return result.MatchedCount == 1;
    }
}

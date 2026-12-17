namespace FeedKitchen.ChefPortal.Services;

/// <summary>
/// The chef who is working in the portal. <see cref="Id"/> is the id of the chef's author record: it is both the
/// author of new recipes and the actor stored with every change.
/// </summary>
public sealed record Chef(string Id, string Name, bool IsManager = false)
{
    /// <summary>
    /// Chefs work on their own recipes, managers on all of them.
    /// </summary>
    public bool MayWorkOn(string? recipeAuthorId) => IsManager || recipeAuthorId == Id;
}

public interface ICurrentChef
{
    Task<Chef> Get(CancellationToken cancellationToken = default);
}

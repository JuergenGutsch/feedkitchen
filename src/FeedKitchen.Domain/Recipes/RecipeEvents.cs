namespace FeedKitchen.Domain.Recipes;

/// <summary>
/// A fact that happened to a <see cref="Recipe"/>. Events are the accepted outcome of a command with all
/// values already resolved, so replaying them always rebuilds the same state. When and by whom an event
/// happened is recorded by the event store (the envelope), not in the event itself.
/// </summary>
public abstract record RecipeEvent;

public sealed record RecipeCreated(string RecipeId, string AuthorId, string Title, string? Description) : RecipeEvent;

public sealed record RecipeRenamed(string Title) : RecipeEvent;

/// <summary>
/// The recipe now belongs to another author (an ownership change: who may see and change it).
/// </summary>
public sealed record RecipeAssigned(string AuthorId) : RecipeEvent;

public sealed record RecipeDescriptionChanged(string? Description) : RecipeEvent;

public sealed record IngredientAdded(string IngredientId, string Name, string Url) : RecipeEvent;

public sealed record IngredientChanged(string IngredientId, string Name, string Url) : RecipeEvent;

public sealed record IngredientRemoved(string IngredientId) : RecipeEvent;

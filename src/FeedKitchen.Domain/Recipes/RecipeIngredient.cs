namespace FeedKitchen.Domain.Recipes;

/// <summary>
/// A source feed of a <see cref="Recipe"/>. Only the recipe aggregate creates and changes ingredients.
/// </summary>
public sealed record RecipeIngredient(string Id, string Name, string Url);

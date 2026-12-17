namespace FeedKitchen.Domain.Recipes;

/// <summary>
/// The aggregate root of everything a chef defines: the target feed (title, description) and the source
/// feeds (ingredients) it is made of. State changes only through the command methods, which validate the
/// invariants and raise <see cref="RecipeEvent"/>s. The state is always the result of applying the events.
/// </summary>
public sealed class Recipe : AggregateRoot<RecipeEvent>
{
    private readonly List<RecipeIngredient> _ingredients = [];

    private Recipe()
    {
    }

    public string AuthorId { get; private set; } = string.Empty;

    public string Title { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public IReadOnlyList<RecipeIngredient> Ingredients => _ingredients;

    /// <summary>
    /// Creates a new recipe. The caller generates the id, so that a command doesn't need to return anything.
    /// </summary>
    public static Recipe Create(string id, string authorId, string title, string? description)
    {
        Require(!string.IsNullOrWhiteSpace(id), "A recipe needs an id.");
        Require(!string.IsNullOrWhiteSpace(authorId), "A recipe needs an author.");
        var normalizedTitle = NormalizeTitle(title);

        var recipe = new Recipe();
        recipe.Raise(new RecipeCreated(id, authorId, normalizedTitle, NormalizeDescription(description)));
        return recipe;
    }

    /// <summary>
    /// Rebuilds a recipe from its stored history. Nothing is validated again: stored events are facts.
    /// </summary>
    public static Recipe Rehydrate(IEnumerable<RecipeEvent> history)
    {
        var recipe = new Recipe();
        foreach (var recipeEvent in history)
        {
            recipe.Replay(recipeEvent);
        }

        if (recipe.Version == 0)
        {
            throw new DomainException("A recipe can't be rebuilt from an empty history.");
        }

        return recipe;
    }

    public void Rename(string title)
    {
        var normalizedTitle = NormalizeTitle(title);
        if (normalizedTitle == Title)
        {
            return;
        }

        Raise(new RecipeRenamed(normalizedTitle));
    }

    /// <summary>
    /// Hands the recipe over to another author. Who is allowed to do that is decided by the caller (managers).
    /// </summary>
    public void AssignTo(string authorId)
    {
        Require(!string.IsNullOrWhiteSpace(authorId), "A recipe needs an author.");
        if (authorId == AuthorId)
        {
            return;
        }

        Raise(new RecipeAssigned(authorId));
    }

    public void ChangeDescription(string? description)
    {
        var normalizedDescription = NormalizeDescription(description);
        if (normalizedDescription == Description)
        {
            return;
        }

        Raise(new RecipeDescriptionChanged(normalizedDescription));
    }

    /// <summary>
    /// Adds an ingredient. The caller generates the ingredient id, so that a command doesn't need to return anything.
    /// </summary>
    public void AddIngredient(string ingredientId, string name, string url)
    {
        Require(!string.IsNullOrWhiteSpace(ingredientId), "An ingredient needs an id.");
        Require(_ingredients.All(i => i.Id != ingredientId), $"The recipe already has the ingredient '{ingredientId}'.");
        var (normalizedName, normalizedUrl) = NormalizeIngredient(name, url);

        Raise(new IngredientAdded(ingredientId, normalizedName, normalizedUrl));
    }

    public void ChangeIngredient(string ingredientId, string name, string url)
    {
        var current = Find(ingredientId);
        var (normalizedName, normalizedUrl) = NormalizeIngredient(name, url);
        if (current.Name == normalizedName && current.Url == normalizedUrl)
        {
            return;
        }

        Raise(new IngredientChanged(ingredientId, normalizedName, normalizedUrl));
    }

    public void RemoveIngredient(string ingredientId)
    {
        Find(ingredientId);

        Raise(new IngredientRemoved(ingredientId));
    }

    private RecipeIngredient Find(string ingredientId)
    {
        return _ingredients.FirstOrDefault(i => i.Id == ingredientId)
            ?? throw new DomainException($"The recipe has no ingredient '{ingredientId}'.");
    }

    protected override void Apply(RecipeEvent recipeEvent)
    {
        switch (recipeEvent)
        {
            case RecipeCreated e:
                Id = e.RecipeId;
                AuthorId = e.AuthorId;
                Title = e.Title;
                Description = e.Description;
                break;
            case RecipeRenamed e:
                Title = e.Title;
                break;
            case RecipeAssigned e:
                AuthorId = e.AuthorId;
                break;
            case RecipeDescriptionChanged e:
                Description = e.Description;
                break;
            case IngredientAdded e:
                _ingredients.Add(new RecipeIngredient(e.IngredientId, e.Name, e.Url));
                break;
            case IngredientChanged e:
                var index = _ingredients.FindIndex(i => i.Id == e.IngredientId);
                _ingredients[index] = new RecipeIngredient(e.IngredientId, e.Name, e.Url);
                break;
            case IngredientRemoved e:
                _ingredients.RemoveAll(i => i.Id == e.IngredientId);
                break;
            default:
                throw new DomainException($"Unknown recipe event '{recipeEvent.GetType().Name}'.");
        }
    }

    private static string NormalizeTitle(string? title)
    {
        Require(!string.IsNullOrWhiteSpace(title), "A recipe needs a title.");
        return title!.Trim();
    }

    private static string? NormalizeDescription(string? description)
    {
        return string.IsNullOrWhiteSpace(description) ? null : description.Trim();
    }

    private static (string Name, string Url) NormalizeIngredient(string? name, string? url)
    {
        Require(!string.IsNullOrWhiteSpace(name), "An ingredient needs a name.");
        var trimmedUrl = url?.Trim();
        Require(
            Uri.TryCreate(trimmedUrl, UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps),
            "An ingredient needs an absolute http or https feed url.");

        return (name!.Trim(), trimmedUrl!);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new DomainException(message);
        }
    }
}

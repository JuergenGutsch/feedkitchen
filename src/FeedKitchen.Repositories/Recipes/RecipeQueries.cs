using System.Text.RegularExpressions;
using FeedKitchen.Repositories.Authors;
using FeedKitchen.Shared.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace FeedKitchen.Repositories.Recipes;

/// <summary>
/// The query side of recipes: reads the current state, changes nothing.
/// </summary>
public interface IRecipeQueries
{
    Task<RecipeModel?> Get(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// The first recipe whose title contains the given text (case insensitive).
    /// </summary>
    Task<RecipeModel?> GetByName(string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// All recipes, newest change first, without their ingredients (for lists).
    /// </summary>
    Task<IReadOnlyList<RecipeModel>> GetAll(CancellationToken cancellationToken = default);

    /// <summary>
    /// The recipes of one author, newest change first, without their ingredients (for lists).
    /// </summary>
    Task<IReadOnlyList<RecipeModel>> GetByAuthor(string authorId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The recipes to cook, newest change first, with their ingredients (the buyer needs them to know what to buy).
    /// </summary>
    Task<IReadOnlyList<RecipeModel>> GetActive(CancellationToken cancellationToken = default);
}

public class RecipeQueries : IRecipeQueries
{
    private readonly IMongoCollection<RecipeDocument> _recipes;
    private readonly IAuthorRepository _authors;

    public RecipeQueries(IMongoDatabase database, IAuthorRepository authors)
    {
        _recipes = database.GetCollection<RecipeDocument>(RecipeDocument.CollectionName);
        _authors = authors;
    }

    public async Task<RecipeModel?> Get(string id, CancellationToken cancellationToken = default)
    {
        var document = await _recipes.Find(r => r.Id == id).FirstOrDefaultAsync(cancellationToken);

        return document is null ? null : (await ToModels([document], withIngredients: true, cancellationToken)).Single();
    }

    public async Task<RecipeModel?> GetByName(string name, CancellationToken cancellationToken = default)
    {
        var contains = new BsonRegularExpression(Regex.Escape(name), "i");
        var document = await _recipes
            .Find(Builders<RecipeDocument>.Filter.Regex(r => r.Title, contains))
            .FirstOrDefaultAsync(cancellationToken);

        return document is null ? null : (await ToModels([document], withIngredients: true, cancellationToken)).Single();
    }

    public async Task<IReadOnlyList<RecipeModel>> GetAll(CancellationToken cancellationToken = default)
    {
        var documents = await _recipes.Find(FilterDefinition<RecipeDocument>.Empty)
            .SortByDescending(r => r.LastUpdate)
            .ToListAsync(cancellationToken);

        return await ToModels(documents, withIngredients: false, cancellationToken);
    }

    public async Task<IReadOnlyList<RecipeModel>> GetByAuthor(string authorId, CancellationToken cancellationToken = default)
    {
        var documents = await _recipes.Find(r => r.AuthorId == authorId)
            .SortByDescending(r => r.LastUpdate)
            .ToListAsync(cancellationToken);

        return await ToModels(documents, withIngredients: false, cancellationToken);
    }

    public async Task<IReadOnlyList<RecipeModel>> GetActive(CancellationToken cancellationToken = default)
    {
        // no notion of an inactive recipe yet: every recipe is cooked
        var documents = await _recipes.Find(FilterDefinition<RecipeDocument>.Empty)
            .SortByDescending(r => r.LastUpdate)
            .ToListAsync(cancellationToken);

        return await ToModels(documents, withIngredients: true, cancellationToken);
    }

    private async Task<List<RecipeModel>> ToModels(
        IReadOnlyList<RecipeDocument> documents,
        bool withIngredients,
        CancellationToken cancellationToken)
    {
        // MongoDB has no joins: load the authors of all recipes with one query
        var authors = await _authors.GetAuthors(documents.Select(d => d.AuthorId), cancellationToken);

        return documents.Select(d => new RecipeModel
        {
            Id = d.Id,
            Title = d.Title,
            Description = d.Description,
            AuthorId = d.AuthorId,
            LastUpdate = d.LastUpdate,
            Author = authors.TryGetValue(d.AuthorId, out var author) ? author : new AuthorModel { Id = d.AuthorId },
            Ingredients = withIngredients
                ? d.Ingredients
                    .Select(i => new IngredientModel
                    {
                        Id = i.Id,
                        Title = i.Name,
                        Url = Uri.TryCreate(i.Url, UriKind.Absolute, out var url) ? url : null
                    })
                    .ToList()
                : []
        }).ToList();
    }
}

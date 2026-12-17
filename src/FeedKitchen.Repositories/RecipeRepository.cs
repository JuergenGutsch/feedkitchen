using FeedKitchen.Entities.Models;
using FeedKitchen.Shared.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;

namespace FeedKitchen.Repositories;

public class RecipeRepository
{
    private readonly FeedKitchenDbContext _dbContext;
    private readonly ILogger<RecipeRepository> _logger;

    public RecipeRepository(
        FeedKitchenDbContext dbContext,
        ILogger<RecipeRepository> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task Save(RecipeModel recipe)
    {
        _logger.LogDebug("Saving (update) recipe with Id={RecipeId}, Title={Title}", recipe.Id, recipe.Title);

        if (!ObjectId.TryParse(recipe.Id, out var id))
        {
            _logger.LogWarning("Recipe id {RecipeId} is not valid.", recipe.Id);
            return;
        }

        var entity = await _dbContext.Recipes.FirstOrDefaultAsync(r => r.Id == id);
        if (entity is null)
        {
            _logger.LogWarning("Recipe with Id={RecipeId} not found for update.", recipe.Id);
            return;
        }

        entity.Title = recipe.Title ?? entity.Title;
        entity.Description = recipe.Description;
        if (ObjectId.TryParse(recipe.AuthorId, out var authorId))
        {
            entity.AuthorId = authorId;
        }
        entity.LastUpdate = recipe.LastUpdate ?? DateTime.UtcNow;

        // Ingredients are embedded in the recipe: keep known ones, add new ones, drop the rest
        var existing = entity.Ingredients.ToDictionary(i => i.Id.ToString());
        entity.Ingredients = recipe.Ingredients
            .Select(m =>
            {
                if (m.Id is not null && existing.TryGetValue(m.Id, out var ingredient))
                {
                    ingredient.Name = m.Title ?? ingredient.Name;
                    ingredient.Url = m.Url?.ToString() ?? ingredient.Url;
                    return ingredient;
                }

                return new Ingredient { Name = m.Title ?? string.Empty, Url = m.Url?.ToString() ?? string.Empty };
            })
            .ToList();

        await _dbContext.SaveChangesAsync();

        _logger.LogDebug("SaveChanges (update) completed for recipe with Id={RecipeId}", recipe.Id);
    }

    public async Task<RecipeModel?> Load(string id)
    {
        _logger.LogDebug("Loading recipe with Id={RecipeId}", id);

        if (!ObjectId.TryParse(id, out var recipeId))
            return null;

        var recipe = await _dbContext.Recipes
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == recipeId);

        return recipe is null ? null : (await ToModels([recipe], withIngredients: true)).Single();
    }

    public async Task<RecipeModel?> LoadByName(string name)
    {
        _logger.LogDebug("Loading recipe with Title={Title}", name);

        var recipe = await _dbContext.Recipes
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Title.Contains(name));

        return recipe is null ? null : (await ToModels([recipe], withIngredients: true)).Single();
    }

    public async Task<IEnumerable<RecipeModel>> LoadAllRecipes()
    {
        _logger.LogDebug("Loading all recipes");

        var recipes = await _dbContext.Recipes
            .AsNoTracking()
            .ToListAsync();

        return await ToModels(recipes, withIngredients: false);
    }

    public async Task AddRecipe(RecipeModel recipe)
    {
        _logger.LogDebug("Adding recipe with Title={Title}", recipe.Title);

        var authorId = ObjectId.TryParse(recipe.AuthorId, out var parsed) ? parsed : ObjectId.Empty;

        // If AuthorId is not set, find or create the author from RecipeModel.Author
        if (authorId == ObjectId.Empty && recipe.Author is { } author)
        {
            var email = author.Email;
            var name = author.Name;
            var existingAuthor = await _dbContext.Authors
                .FirstOrDefaultAsync(a => (email != null && a.Email == email) || (name != null && a.Name == name));

            if (existingAuthor is not null)
            {
                authorId = existingAuthor.Id;
            }
            else
            {
                var newAuthor = new Author { Name = name ?? string.Empty, Email = email ?? string.Empty };
                _dbContext.Authors.Add(newAuthor);
                await _dbContext.SaveChangesAsync();
                authorId = newAuthor.Id;
            }
        }

        var entity = new Recipe
        {
            Title = recipe.Title ?? string.Empty,
            Description = recipe.Description,
            AuthorId = authorId,
            LastUpdate = recipe.LastUpdate ?? DateTime.UtcNow,
            Ingredients = recipe.Ingredients
                .Select(i => new Ingredient { Name = i.Title ?? string.Empty, Url = i.Url?.ToString() ?? string.Empty })
                .ToList()
        };

        _dbContext.Recipes.Add(entity);
        await _dbContext.SaveChangesAsync();

        _logger.LogDebug("Recipe added with generated Id={RecipeId}", entity.Id);
    }

    public virtual async Task<IEnumerable<RecipeModel>> LoadActiveRecipes()
    {
        _logger.LogDebug("Loading active recipes");

        var recipes = await _dbContext.Recipes
            .AsNoTracking()
            // Add any filtering for "active" recipes if needed
            .OrderByDescending(r => r.LastUpdate)
            .ToListAsync();

        // the buyer needs the ingredients to know what to buy
        return await ToModels(recipes, withIngredients: true);
    }

    private async Task<List<RecipeModel>> ToModels(List<Recipe> recipes, bool withIngredients)
    {
        // MongoDB has no joins: load the authors of all recipes with one query
        var authorIds = recipes.Select(r => r.AuthorId).Distinct().ToList();
        var authors = await _dbContext.Authors
            .AsNoTracking()
            .Where(a => authorIds.Contains(a.Id))
            .ToListAsync();
        var authorsById = authors.ToDictionary(a => a.Id);

        return recipes.Select(r => new RecipeModel
        {
            Id = r.Id.ToString(),
            Title = r.Title,
            Description = r.Description,
            AuthorId = r.AuthorId.ToString(),
            LastUpdate = r.LastUpdate,
            Author = authorsById.TryGetValue(r.AuthorId, out var author)
                ? new AuthorModel { Id = author.Id.ToString(), Name = author.Name, Email = author.Email }
                : new AuthorModel(),
            Ingredients = withIngredients
                ? r.Ingredients
                    .Select(i => new IngredientModel
                    {
                        Id = i.Id.ToString(),
                        Title = i.Name,
                        Url = Uri.TryCreate(i.Url, UriKind.Absolute, out var url) ? url : null
                    })
                    .ToList()
                : []
        }).ToList();
    }
}

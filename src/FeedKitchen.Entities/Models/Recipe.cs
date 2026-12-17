using MongoDB.Bson;

namespace FeedKitchen.Entities.Models;

public class Recipe
{
    public ObjectId Id { get; set; }

    public required string Title { get; set; }

    public string? Description { get; set; }

    public DateTime LastUpdate { get; set; }

    public ObjectId AuthorId { get; set; }

    public List<Ingredient> Ingredients { get; set; } = [];
}

using MongoDB.Bson;

namespace FeedKitchen.Entities.Models;

/// <summary>
/// A bought feed item (an item of a source feed).
/// </summary>
public class Fixing
{
    public ObjectId Id { get; set; }

    public required string Title { get; set; }

    public required string Url { get; set; }

    public string? AuthorName { get; set; }

    public string? AuthorEmail { get; set; }

    public DateTime? PublishingDate { get; set; }

    public string? Content { get; set; }

    public string? Summary { get; set; }

    public ObjectId RecipeId { get; set; }

    public ObjectId IngredientId { get; set; }

    public List<string> Categories { get; set; } = [];
}

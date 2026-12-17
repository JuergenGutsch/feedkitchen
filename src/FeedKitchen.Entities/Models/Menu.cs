using MongoDB.Bson;

namespace FeedKitchen.Entities.Models;

public class Menu
{
    public ObjectId Id { get; set; }

    public required string Title { get; set; }

    public string? Description { get; set; }

    public DateTime LastUpdate { get; set; }

    public required string Url { get; set; }

    public ObjectId RecipeId { get; set; }

    public ObjectId AuthorId { get; set; }

    // Snapshot of the author, so a menu can be served without a second lookup
    public string? AuthorName { get; set; }

    public string? AuthorEmail { get; set; }
}

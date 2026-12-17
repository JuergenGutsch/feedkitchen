using MongoDB.Bson;

namespace FeedKitchen.Entities.Models;

public class Author
{
    public ObjectId Id { get; set; }

    public required string Name { get; set; }

    public required string Email { get; set; }
}

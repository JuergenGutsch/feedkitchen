using MongoDB.Bson;

namespace FeedKitchen.Entities.Models;

/// <summary>
/// A source feed. Embedded in the <see cref="Recipe"/> document that uses it.
/// </summary>
public class Ingredient
{
    public ObjectId Id { get; set; } = ObjectId.GenerateNewId();

    public required string Name { get; set; }

    public required string Url { get; set; }
}

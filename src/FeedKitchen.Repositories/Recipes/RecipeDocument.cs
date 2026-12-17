using MongoDB.Bson.Serialization.Attributes;

namespace FeedKitchen.Repositories.Recipes;

/// <summary>
/// The read model of a recipe (collection <c>recipes</c>): its current state, derived from the event stream.
/// Never written by anything but <see cref="RecipeProjection"/>.
/// </summary>
internal sealed class RecipeDocument
{
    public const string CollectionName = "recipes";

    [BsonId]
    public string Id { get; set; } = string.Empty;

    [BsonElement("title")]
    public string Title { get; set; } = string.Empty;

    [BsonElement("description")]
    [BsonIgnoreIfNull]
    public string? Description { get; set; }

    [BsonElement("authorId")]
    public string AuthorId { get; set; } = string.Empty;

    [BsonElement("lastUpdate")]
    [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
    public DateTime LastUpdate { get; set; }

    /// <summary>
    /// The version of the event stream this document reflects.
    /// </summary>
    [BsonElement("version")]
    public int Version { get; set; }

    [BsonElement("ingredients")]
    public List<IngredientDocument> Ingredients { get; set; } = [];
}

internal sealed class IngredientDocument
{
    [BsonElement("id")]
    public string Id { get; set; } = string.Empty;

    [BsonElement("name")]
    public string Name { get; set; } = string.Empty;

    [BsonElement("url")]
    public string Url { get; set; } = string.Empty;
}

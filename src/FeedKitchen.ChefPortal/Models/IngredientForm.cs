using System.ComponentModel.DataAnnotations;

namespace FeedKitchen.ChefPortal.Models;

/// <summary>
/// What a chef edits about an ingredient (a source feed).
/// </summary>
public class IngredientForm
{
    [Required]
    [StringLength(200)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [Url]
    [StringLength(2000)]
    public string Url { get; set; } = string.Empty;
}

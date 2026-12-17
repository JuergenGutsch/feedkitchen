using System.ComponentModel.DataAnnotations;

namespace FeedKitchen.ChefPortal.Models;

/// <summary>
/// What a chef edits about a recipe. A form model, not the aggregate: the page turns it into commands.
/// </summary>
public class RecipeForm
{
    [Required]
    [StringLength(200)]
    public string Title { get; set; } = string.Empty;

    [StringLength(2000)]
    public string? Description { get; set; }
}

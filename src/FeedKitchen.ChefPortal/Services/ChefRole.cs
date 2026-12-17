namespace FeedKitchen.ChefPortal.Services;

public static class ChefRole
{
    /// <summary>
    /// The role claim Doorman issues to chefs.
    /// </summary>
    public const string Name = "chef";

    /// <summary>
    /// Managers have the rights of chefs and more: they see and change the recipes of all chefs.
    /// </summary>
    public const string Manager = "manager";

    /// <summary>
    /// For [Authorize(Roles = ...)]: everybody who may use the portal.
    /// </summary>
    public const string Any = Name + "," + Manager;
}

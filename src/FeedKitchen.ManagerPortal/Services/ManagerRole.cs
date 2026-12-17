namespace FeedKitchen.ManagerPortal.Services;

public static class ManagerRole
{
    /// <summary>
    /// The role claim Doorman issues to managers. Only managers may use the Manager Portal, chefs are turned away.
    /// </summary>
    public const string Name = "manager";
}

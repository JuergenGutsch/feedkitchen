namespace FeedKitchen.ManagerPortal.Services;

public static class LocalRedirect
{
    /// <summary>
    /// The url if it is a page of this app, else the start page. Keeps sign-in and sign-out from being used to
    /// send people to another site.
    /// </summary>
    public static string Url(string? url)
    {
        var isLocal = !string.IsNullOrEmpty(url)
            && url[0] == '/'
            && (url.Length == 1 || (url[1] != '/' && url[1] != '\\'));

        return isLocal ? url! : "/";
    }
}

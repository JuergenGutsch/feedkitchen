using System.Security.Claims;
using FeedKitchen.Repositories.Authors;
using Microsoft.AspNetCore.Components.Authorization;

namespace FeedKitchen.ChefPortal.Services;

/// <summary>
/// The chef who signed in with Doorman. Name and email come from the claims of the sign-in; the chef's author
/// record is created on first use and found again by the email.
/// </summary>
public sealed class SignedInChef(AuthenticationStateProvider authentication, IAuthorRepository authors) : ICurrentChef
{
    private Chef? _chef;

    public async Task<Chef> Get(CancellationToken cancellationToken = default)
    {
        if (_chef is not null)
        {
            return _chef;
        }

        var user = (await authentication.GetAuthenticationStateAsync()).User;
        if (user.Identity?.IsAuthenticated != true)
        {
            throw new InvalidOperationException("Nobody is signed in.");
        }

        var name = user.FindFirstValue("name") ?? user.Identity.Name;
        var email = user.FindFirstValue("email");
        if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(email))
        {
            throw new InvalidOperationException("The sign-in has neither a name nor an email.");
        }

        var id = await authors.EnsureAuthor(name, email, cancellationToken);
        return _chef = new Chef(id, name ?? email!, user.IsInRole(ChefRole.Manager));
    }
}

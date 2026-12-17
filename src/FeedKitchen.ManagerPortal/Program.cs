using FeedKitchen.Entities.Models;
using FeedKitchen.ManagerPortal.Components;
using FeedKitchen.ManagerPortal.Services;
using FeedKitchen.Repositories;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.AddMongoDbContext<FeedKitchenDbContext>("feedkitchen");

// recipes are read through the read model (IRecipeQueries)
builder.AddMongoDBClient("feedkitchen");
builder.Services.AddRecipeQueries();

// managers sign in with Doorman (OpenID Connect, code flow with PKCE)
var doorman = builder.Configuration.GetSection("Doorman");
builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
    })
    .AddCookie(options =>
    {
        // all FeedKitchen apps run on localhost and cookies don't care about ports: give ours its own name
        options.Cookie.Name = "feedkitchen.manager";
        options.AccessDeniedPath = "/access-denied";
    })
    .AddOpenIdConnect(options =>
    {
        options.Authority = doorman["Authority"];
        options.ClientId = doorman["ClientId"] ?? "managerportal_client";
        options.ClientSecret = doorman["ClientSecret"];
        options.ResponseType = "code";
        options.UsePkce = true;
        // keep the claim names Doorman issues (sub, name, email, role)
        options.MapInboundClaims = false;
        options.TokenValidationParameters.NameClaimType = "name";
        options.TokenValidationParameters.RoleClaimType = "role";
        // the id token is needed to sign out of Doorman as well
        options.SaveTokens = true;
        options.Scope.Clear();
        foreach (var scope in new[] { "openid", "profile", "email", "roles" })
        {
            options.Scope.Add(scope);
        }
    });
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

var app = builder.Build();

await app.Services.CatchUpRecipes();

app.MapDefaultEndpoints();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapGet("/login", (string? returnUrl) =>
    Results.Challenge(new AuthenticationProperties { RedirectUri = LocalRedirect.Url(returnUrl) }));

app.MapPost("/logout", ([FromForm] string? returnUrl) =>
    Results.SignOut(
        new AuthenticationProperties { RedirectUri = LocalRedirect.Url(returnUrl) },
        [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme]));

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
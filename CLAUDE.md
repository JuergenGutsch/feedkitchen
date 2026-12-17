# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

FeedKitchen is a FeedBurner alternative (C#/.NET 11, SDK pinned in `global.json`, orchestrated with .NET Aspire). `README.md` and `Features.md` describe the product vision; much of it is not implemented yet (the code is early-stage, many classes are stubs).

## Commands

```
dotnet build FeedKitchen.slnx
dotnet test FeedKitchen.slnx
dotnet test --project tests/Feedkitchen.Shared.Tests                                    # one test project
dotnet test --project tests/Feedkitchen.Shared.Tests --treenode-filter "/*/*/ClassName/TestName"   # single test
dotnet run --project src/FeedKitchen.AppHost                                          # run all services via Aspire
```

- Tests use TUnit on Microsoft.Testing.Platform (`global.json` sets the `dotnet test` runner accordingly; hence `--project`, not a bare path). Tests are `[Test]` methods, with FluentAssertions, Moq and NSubstitute alongside. Test projects live in `tests/`.
- NuGet versions are centrally managed in `Directory.Packages.props`: add `<PackageReference>` without a version in csproj files and put the version there.
- There is no CI pipeline or docker-compose setup; the data store is MongoDB (database `feedkitchen`), run as a container by the Aspire AppHost, which passes the connection string `feedkitchen` to each service.
- Aspire is 17.x. The AppHost uses plain `Microsoft.NET.Sdk` with `Aspire.Hosting.AppHost` and `Aspire.Hosting.Dotnet` (versions in `Directory.Packages.props`). Add new services with `AddDotnetProject(name, path)`; `AddProject` is obsolete. The Aspire CLI (`aspire`, dotnet global tool `Aspire.Cli`) is used; `aspire agent init` installed the Aspire skills config in `.claude/settings.json`.
- `Duende.IdentityServer` is intentionally on 7.x; 8.x changes the API (`CancellationToken` params, etc.) and would require reworking the Doorman Quickstart UI code.

## Architecture

Domain vocabulary (kitchen metaphor, see glossary in `Features.md`): Chef = user, Recipe = target-feed definition, Ingredient = source feed, Fixings = fetched feed items, Menu = cooked target feed, Buyer = fetches ingredients, Waiter = serves menus, Doorman = authentication.

Services (wired together in `src/FeedKitchen.AppHost/AppHost.cs` (path-based `AddDotnetProject`, no `Projects.*` references), which references the `feedkitchen` MongoDB database in each):
- **Doorman** – Duende IdentityServer for chef/manager auth (Google/OIDC external logins). Clients, resources, users, grants and signing keys live in MongoDB (`Doorman/Storage`: custom Duende stores, config stored as JSON). `DoormanSeeder` inserts the defaults from `Config.cs` and `Quickstart/TestUsers.cs` at startup only if they don't exist yet, so edit those files for new defaults and the database for changes of existing items.
- **ChefPortal / ManagerPortal** – Blazor apps for chefs (define ingredients/recipes, stats) and admins.
- **Waiter** – ASP.NET Core API serving menus; custom output formatters pick HTML/RSS/Atom/XML/JSON from the `Accept` header (default JSON).
- **Buyer** – web host with a `BuyerHostedService` background worker that fetches source feeds (CodeHollow.FeedReader).

Shared layering (project references flow downward):
- `FeedKitchen.Entities` – hand-written EF Core entities + `FeedKitchenDbContext` using the EF Core MongoDB provider. Documents use `ObjectId` keys; ingredients are embedded in recipes; there are no cross-collection navigations or joins (repositories look related documents up with separate queries). Models in `Shared` expose ids as strings.
- `FeedKitchen.Repositories` – repositories (Ingredient/Recipe/Menu) over the DbContext.
- `FeedKitchen.Services` – business logic (`MenuService`, `RecipeService`).
- `FeedKitchen.Shared` – DTO-style models (`*Model`), options, extensions used across services.
- `FeedKitchen.ServiceDefaults` – standard Aspire defaults (OpenTelemetry, health endpoints, service discovery); each service calls `AddServiceDefaults()` / `MapDefaultEndpoints()`.

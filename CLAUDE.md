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

- Tests use TUnit on Microsoft.Testing.Platform (`global.json` sets the `dotnet test` runner accordingly; hence `--project`, not a bare path). Tests are `[Test]` methods, with FluentAssertions, Moq and NSubstitute alongside (bUnit for the ChefPortal components). Test projects live in `tests/`. The event store, projection and repository tests start a throwaway MongoDB container with Testcontainers, so they need Docker.
- NuGet versions are centrally managed in `Directory.Packages.props`: add `<PackageReference>` without a version in csproj files and put the version there.
- There is no CI pipeline or docker-compose setup; the data store is MongoDB (database `feedkitchen`), run as a container by the Aspire AppHost, which passes the connection string `feedkitchen` to each service.
- Aspire is 17.x. The AppHost uses plain `Microsoft.NET.Sdk` with `Aspire.Hosting.AppHost` and `Aspire.Hosting.Dotnet` (versions in `Directory.Packages.props`). Add new services with `AddDotnetProject(name, path)`; `AddProject` is obsolete. The Aspire CLI (`aspire`, dotnet global tool `Aspire.Cli`) is used; `aspire agent init` installed the Aspire skills config in `.claude/settings.json`.
- `Duende.IdentityServer` is intentionally on 7.x; 8.x changes the API (`CancellationToken` params, etc.) and would require reworking the Doorman Quickstart UI code.

## Architecture

Domain vocabulary (kitchen metaphor, see glossary in `Features.md`): Chef = user, Recipe = target-feed definition, Ingredient = source feed, Fixings = fetched feed items, Menu = cooked target feed, Buyer = fetches ingredients, Waiter = serves menus, Doorman = authentication.

Services (wired together in `src/FeedKitchen.AppHost/AppHost.cs` (path-based `AddDotnetProject`, no `Projects.*` references), which references the `feedkitchen` MongoDB database in each):
- **Doorman** – Duende IdentityServer for chef/manager auth (Google/OIDC external logins). Clients, resources, users, grants and signing keys live in MongoDB (`Doorman/Storage`: custom Duende stores, config stored as JSON). `DoormanSeeder` inserts the defaults from `Config.cs` and `Quickstart/TestUsers.cs` at startup only if they don't exist yet, so edit those files for new defaults and the database for changes of existing items (to change a seeded client, delete its document from `doorman.clients` and restart Doorman). Seeded users (`username:password:role`): `chef-user1:chef123:chef` ("chef no 1"), `chef-user2:chef123:chef` ("chef no 2"), `manager-user:manage123:manager`, plus the quickstart users alice/bob. Doorman issues `sub`, `name`, `email` and `role` (identity resource `roles`).
- **ChefPortal / ManagerPortal** – Blazor apps for chefs (define ingredients/recipes, stats) and admins. The ChefPortal signs chefs in with Doorman (OpenID Connect, client `chefportal_client`, role `chef` or `manager` required: chefs see and change only their own recipes, managers all of them, and `Recipe.AssignTo` (event `RecipeAssigned`) hands a recipe to another author; the AppHost passes the Doorman address as `Doorman__Authority`). `SignedInChef` turns the claims into an author (found by email) that is both the author of new recipes and the actor of every change. The ManagerPortal signs managers in the same way (client `managerportal_client`, role `manager` only; chefs get a "Managers only" page).
- **Waiter** – ASP.NET Core API serving menus; custom output formatters pick HTML/RSS/Atom/XML/JSON from the `Accept` header (default JSON).
- **Buyer** – web host with a `BuyerHostedService` background worker that fetches source feeds (CodeHollow.FeedReader).

Shared layering (project references flow downward):
- `FeedKitchen.Domain` – dependency-free domain model. `AggregateRoot<TEvent>` holds the event-sourcing plumbing; `Recipe` is an aggregate root that only changes by raising events (`RecipeCreated`, `RecipeRenamed`, `IngredientAdded`, ...). The aggregate has no timestamps: the event store stamps `occurredAt` and the actor.
- `FeedKitchen.Entities` – hand-written EF Core entities (`Menu`, `Fixing`) + `FeedKitchenDbContext` using the EF Core MongoDB provider, with `AutoTransactionBehavior.Never` because the Aspire MongoDB is a standalone server without transactions. The plan is to move these off EF Core as well (see issue #23). There are no cross-collection navigations or joins (repositories look related documents up with separate queries).
- `FeedKitchen.Repositories` – recipes use CQS on `MongoDB.Driver`: commands go through `IRecipeRepository` (`Create`, `Update(id, actor, r => r.Rename(..))`, one event per command) into the event store `recipe_events` (unique index on `(recipeId, version)` = optimistic concurrency); `RecipeProjection` keeps the read model `recipes` in line (version-checked, idempotent, rebuildable); queries go through `IRecipeQueries` and return the `Shared` models. `AuthorRepository` keeps authors (events only carry the author id). `MenuRepository` is still on the DbContext. Register with `AddRecipeCommands()` / `AddRecipeQueries()`.
- `FeedKitchen.Services` – business logic (`MenuService`, still a stub).
- `FeedKitchen.Shared` – DTO-style models (`*Model`), options, extensions used across services.
- `FeedKitchen.ServiceDefaults` – standard Aspire defaults (OpenTelemetry, health endpoints, service discovery); each service calls `AddServiceDefaults()` / `MapDefaultEndpoints()`.

using FeedKitchen.Buyer;
using FeedKitchen.Entities.Models;
using FeedKitchen.Repositories;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddDbContext<FeedKitchenDbContext>(
    options => options.UseMongoDB(
        builder.Configuration.GetConnectionString("feedkitchen")!,
        "feedkitchen"),
    contextLifetime: ServiceLifetime.Transient,
    optionsLifetime: ServiceLifetime.Transient);
builder.EnrichMongoDbContext<FeedKitchenDbContext>();
builder.AddMongoDBClient("feedkitchen");
builder.Services.AddRecipeQueries();
builder.Services.AddTransient<MenuRepository>();

// add background worker
builder.Services.AddHostedService<BuyerHostedService>();

var app = builder.Build();

await app.Services.CatchUpRecipes();

app.MapDefaultEndpoints();

app.MapGet("/", () => "Nothing to see here!");

app.Run();

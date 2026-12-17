using FeedKitchen.Entities.Models;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace FeedKitchen.Repositories.Tests;

public class FeedKitchenDbContextTests
{
    [Test]
    public void Model_BuildsWithoutConnectingToMongoDb()
    {
        var options = new DbContextOptionsBuilder<FeedKitchenDbContext>()
            .UseMongoDB("mongodb://localhost:27017", "feedkitchen")
            .Options;
        using var context = new FeedKitchenDbContext(options);

        // building the model validates the entity configuration; no server is needed
        var model = context.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model;

        model.FindEntityType(typeof(Recipe)).Should().NotBeNull();
        model.FindEntityType(typeof(Ingredient)).Should().NotBeNull("ingredients are embedded in recipes");
        model.FindEntityType(typeof(Menu)).Should().NotBeNull();
        model.FindEntityType(typeof(Fixing)).Should().NotBeNull();
        model.FindEntityType(typeof(Author)).Should().NotBeNull();
    }
}

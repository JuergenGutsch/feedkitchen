using Microsoft.EntityFrameworkCore;
using MongoDB.EntityFrameworkCore.Extensions;

namespace FeedKitchen.Entities.Models;

public class FeedKitchenDbContext(DbContextOptions<FeedKitchenDbContext> options) : DbContext(options)
{
    public DbSet<Author> Authors => Set<Author>();

    public DbSet<Recipe> Recipes => Set<Recipe>();

    public DbSet<Menu> Menus => Set<Menu>();

    public DbSet<Fixing> Fixings => Set<Fixing>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Author>().ToCollection("authors");
        modelBuilder.Entity<Menu>().ToCollection("menus");
        modelBuilder.Entity<Fixing>().ToCollection("fixings");

        // Ingredients are embedded in the recipe document
        modelBuilder.Entity<Recipe>(entity =>
        {
            entity.ToCollection("recipes");
            entity.OwnsMany(r => r.Ingredients);
        });
    }
}

using Microsoft.EntityFrameworkCore;
using MongoDB.EntityFrameworkCore.Extensions;

namespace FeedKitchen.Entities.Models;

public class FeedKitchenDbContext : DbContext
{
    public FeedKitchenDbContext(DbContextOptions<FeedKitchenDbContext> options) : base(options)
    {
        // The MongoDB provider wraps SaveChanges in a transaction by default, which a standalone
        // MongoDB server (the Aspire container) doesn't support.
        Database.AutoTransactionBehavior = AutoTransactionBehavior.Never;
    }

    public DbSet<Menu> Menus => Set<Menu>();

    public DbSet<Fixing> Fixings => Set<Fixing>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Menu>().ToCollection("menus");
        modelBuilder.Entity<Fixing>().ToCollection("fixings");
    }
}

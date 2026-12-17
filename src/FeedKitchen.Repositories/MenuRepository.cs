using FeedKitchen.Entities.Models;
using FeedKitchen.Shared.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FeedKitchen.Repositories;

public class MenuRepository
{
    private readonly FeedKitchenDbContext _dbContext;
    private readonly ILogger<MenuRepository> _logger;

    public MenuRepository(
        FeedKitchenDbContext dbContext,
        ILogger<MenuRepository> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task<IEnumerable<MenuModel>> Menus()
    {
        _logger.LogDebug("Loading menus");

        var menus = await _dbContext.Menus
            .AsNoTracking()
            .OrderByDescending(x => x.LastUpdate)
            .ToListAsync();

        return menus.Select(x => new MenuModel
        {
            Id = x.Id.ToString(),
            Author = new AuthorModel { Id = x.AuthorId.ToString(), Name = x.AuthorName, Email = x.AuthorEmail },
            Description = x.Description,
            LastUpdate = x.LastUpdate,
            Title = x.Title,
            Url = Uri.TryCreate(x.Url, UriKind.Absolute, out var url) ? url : null,
        }).ToList();
    }

    public virtual async Task StoreFixings(RecipeModel recipe, IEnumerable<FixingModel> ingredients)
    {
        throw new NotImplementedException();
    }

    public async Task<MenuModel> Serve(string name)
    {
        throw new NotImplementedException();
    }
}

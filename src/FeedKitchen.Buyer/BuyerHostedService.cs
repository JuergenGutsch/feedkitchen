using FeedKitchen.Buyer.Extensions;
using FeedKitchen.Repositories;
using FeedKitchen.Repositories.Recipes;

namespace FeedKitchen.Buyer;

public class BuyerHostedService(
    IRecipeQueries _recipes,
    MenuRepository _menuRepository,
    ILogger<BuyerHostedService> _logger)
    : IHostedService, IDisposable
{
    private Timer? _timer = null;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Timed Hosted Service running.");

        _timer = new Timer(DoWork, null, TimeSpan.Zero,
            TimeSpan.FromMinutes(5));
    }

    private async void DoWork(object? state)
    {
        _logger.LogInformation($"Timed Hosted Service executed at: {DateTime.Now}");

        try
        {
            var recipes = await _recipes.GetActive();
            foreach (var recipe in recipes)
            {
                foreach (var ingredient in recipe.Ingredients)
                {
                    var fixings = await ingredient.Buy(recipe);

                    await _menuRepository.StoreFixings(recipe, fixings);
                }
            }
        }
        catch (Exception ex)
        {
            // DoWork is async void: an unhandled exception here would crash the whole process
            _logger.LogError(ex, "An Error happened");
            return;
        }

        _logger.LogInformation($"Timed Hosted Service ended at: {DateTime.Now}");
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Timed Hosted Service is stopping.");

        _timer?.Change(Timeout.Infinite, 0);
    }

    public void Dispose()
    {
        _timer?.Dispose();
    }
}
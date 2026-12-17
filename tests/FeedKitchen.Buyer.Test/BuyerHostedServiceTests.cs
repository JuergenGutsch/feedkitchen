using FeedKitchen.Repositories;
using FeedKitchen.Repositories.Recipes;
using FeedKitchen.Shared.Models;
using Microsoft.Extensions.Logging;
using Moq;
using NSubstitute;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace FeedKitchen.Buyer.Tests;

public class BuyerHostedServiceTests
{
    private readonly IRecipeQueries _recipeQueriesSub;
    private readonly MenuRepository _menuRepositorySub;
    private readonly ILogger<BuyerHostedService> _loggerSub;

    public BuyerHostedServiceTests()
    {
        // the repositories are only substituted, so the DbContext is never used
        _recipeQueriesSub = Substitute.For<IRecipeQueries>();
        _recipeQueriesSub.GetActive(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RecipeModel>>([]));
        _menuRepositorySub = Substitute.For<MenuRepository>(
            null!, Substitute.For<ILogger<MenuRepository>>());
        _loggerSub = Substitute.For<ILogger<BuyerHostedService>>();
    }

    [Test]
    public async Task DoWork_ShouldCallExpectedMethods()
    {
        // Arrange
        var service = new BuyerHostedService(
            _recipeQueriesSub,
            _menuRepositorySub,
            _loggerSub);

        // Act
        await service.StartAsync(CancellationToken.None);
        await Task.Delay(100); // Allow time for the timer to trigger DoWork

        // Assert
        await _recipeQueriesSub.Received(1).GetActive(Arg.Any<CancellationToken>());
        // no recipes loaded, so nothing is bought or stored (buying fetches real feeds over HTTP)
        await _menuRepositorySub.DidNotReceiveWithAnyArgs().StoreFixings(default!, default!);
    }
}

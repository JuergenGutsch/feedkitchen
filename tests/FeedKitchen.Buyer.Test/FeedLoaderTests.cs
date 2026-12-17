using FeedKitchen.Buyer.Extensions;
using FeedKitchen.Shared.Models;
using FluentAssertions;
using System;
using System.Threading.Tasks;

namespace FeedKitchen.IngredientsBuyer.Test;

public class FeedLoaderTests
{
    [Test]
    public async Task LoadAtomTest()
    {
        var ingredient = new IngredientModel
        {
            Url = new Uri("http://asp.net-hacker.rocks/atom.xml")
        };

        var fixings = await IngredientExtensions.Buy(ingredient, new RecipeModel { Id = "recipe" });

        fixings.Should().NotBeEmpty();
    }
}

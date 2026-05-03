using System.Text.Json;
using eShop.Basket.API.Model;
using eShop.Basket.API.Repositories;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StackExchange.Redis;

namespace eShop.Basket.UnitTests;

[TestClass]
public class RedisBasketRepositoryMergeTests
{
    public TestContext TestContext { get; set; }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    [TestMethod]
    public void MergeBasketItems_QuantityAccumulation_WhenSameProduct()
    {
        var userBasket = new CustomerBasket("user-1")
        {
            Items = new List<BasketItem>
            {
                new() { ProductId = 1, Quantity = 2, UnitPrice = 10.0m, LastUpdated = DateTimeOffset.UtcNow.AddHours(-1) }
            }
        };

        var anonBasket = new CustomerBasket("anon-1")
        {
            Items = new List<BasketItem>
            {
                new() { ProductId = 1, Quantity = 3, UnitPrice = 10.0m, LastUpdated = DateTimeOffset.UtcNow }
            }
        };

        var mergedBasket = MergeBasketItems(userBasket, anonBasket);

        Assert.AreEqual(1, mergedBasket.Items.Count);
        Assert.AreEqual(5, mergedBasket.Items[0].Quantity);
    }

    [TestMethod]
    public void MergeBasketItems_UsesNewerPrice_WhenAnonItemIsNewer()
    {
        var olderTime = DateTimeOffset.UtcNow.AddHours(-2);
        var newerTime = DateTimeOffset.UtcNow;

        var userBasket = new CustomerBasket("user-1")
        {
            Items = new List<BasketItem>
            {
                new() { ProductId = 1, Quantity = 2, UnitPrice = 10.0m, LastUpdated = olderTime, ProductName = "Old Name" }
            }
        };

        var anonBasket = new CustomerBasket("anon-1")
        {
            Items = new List<BasketItem>
            {
                new() { ProductId = 1, Quantity = 3, UnitPrice = 15.0m, LastUpdated = newerTime, ProductName = "New Name" }
            }
        };

        var mergedBasket = MergeBasketItems(userBasket, anonBasket);

        Assert.AreEqual(1, mergedBasket.Items.Count);
        Assert.AreEqual(5, mergedBasket.Items[0].Quantity);
        Assert.AreEqual(15.0m, mergedBasket.Items[0].UnitPrice);
        Assert.AreEqual(10.0m, mergedBasket.Items[0].OldUnitPrice);
        Assert.AreEqual("New Name", mergedBasket.Items[0].ProductName);
    }

    [TestMethod]
    public void MergeBasketItems_KeepsExistingPrice_WhenUserItemIsNewer()
    {
        var olderTime = DateTimeOffset.UtcNow.AddHours(-2);
        var newerTime = DateTimeOffset.UtcNow;

        var userBasket = new CustomerBasket("user-1")
        {
            Items = new List<BasketItem>
            {
                new() { ProductId = 1, Quantity = 2, UnitPrice = 15.0m, LastUpdated = newerTime, ProductName = "User Name" }
            }
        };

        var anonBasket = new CustomerBasket("anon-1")
        {
            Items = new List<BasketItem>
            {
                new() { ProductId = 1, Quantity = 3, UnitPrice = 10.0m, LastUpdated = olderTime, ProductName = "Anon Name" }
            }
        };

        var mergedBasket = MergeBasketItems(userBasket, anonBasket);

        Assert.AreEqual(1, mergedBasket.Items.Count);
        Assert.AreEqual(5, mergedBasket.Items[0].Quantity);
        Assert.AreEqual(15.0m, mergedBasket.Items[0].UnitPrice);
        Assert.AreEqual("User Name", mergedBasket.Items[0].ProductName);
    }

    [TestMethod]
    public void MergeBasketItems_CombinesDifferentProducts()
    {
        var userBasket = new CustomerBasket("user-1")
        {
            Items = new List<BasketItem>
            {
                new() { ProductId = 1, Quantity = 2, UnitPrice = 10.0m },
                new() { ProductId = 2, Quantity = 1, UnitPrice = 20.0m }
            }
        };

        var anonBasket = new CustomerBasket("anon-1")
        {
            Items = new List<BasketItem>
            {
                new() { ProductId = 3, Quantity = 5, UnitPrice = 30.0m }
            }
        };

        var mergedBasket = MergeBasketItems(userBasket, anonBasket);

        Assert.AreEqual(3, mergedBasket.Items.Count);
        Assert.IsTrue(mergedBasket.Items.Any(i => i.ProductId == 1));
        Assert.IsTrue(mergedBasket.Items.Any(i => i.ProductId == 2));
        Assert.IsTrue(mergedBasket.Items.Any(i => i.ProductId == 3));
    }

    [TestMethod]
    public async Task MergeBasketsAsync_ReturnsNull_WhenParametersInvalid()
    {
        var mockRedis = Substitute.For<IConnectionMultiplexer>();
        var logger = new NullLogger<RedisBasketRepository>();
        var repository = new RedisBasketRepository(logger, mockRedis);

        var result1 = await repository.MergeBasketsAsync(null!, "user-1");
        var result2 = await repository.MergeBasketsAsync("anon-1", null!);
        var result3 = await repository.MergeBasketsAsync("", "user-1");

        Assert.IsNull(result1);
        Assert.IsNull(result2);
        Assert.IsNull(result3);
    }

    [TestMethod]
    public async Task MergeBasketsAsync_ReturnsUserBasket_WhenSameId()
    {
        var mockRedis = Substitute.For<IConnectionMultiplexer>();
        var mockDb = Substitute.For<IDatabase>();
        mockRedis.GetDatabase().Returns(mockDb);

        var userBasket = new CustomerBasket("user-1")
        {
            Items = new List<BasketItem> { new() { ProductId = 1, Quantity = 2 } }
        };
        var userBasketJson = JsonSerializer.SerializeToUtf8Bytes(userBasket, JsonOptions);

        mockDb.StringGetLeaseAsync(Arg.Any<RedisKey>())
            .Returns(Task.FromResult<RedisValue?>(userBasketJson));

        var logger = new NullLogger<RedisBasketRepository>();
        var repository = new RedisBasketRepository(logger, mockRedis);

        var result = await repository.MergeBasketsAsync("user-1", "user-1");

        Assert.IsNotNull(result);
        Assert.AreEqual("user-1", result.BuyerId);
    }

    private static CustomerBasket MergeBasketItems(CustomerBasket userBasket, CustomerBasket anonymousBasket)
    {
        var mergedItems = new Dictionary<int, BasketItem>();

        foreach (var item in userBasket.Items)
        {
            mergedItems[item.ProductId] = item;
        }

        foreach (var anonItem in anonymousBasket.Items)
        {
            if (mergedItems.TryGetValue(anonItem.ProductId, out var existingItem))
            {
                existingItem.Quantity += anonItem.Quantity;

                if (anonItem.LastUpdated > existingItem.LastUpdated)
                {
                    existingItem.OldUnitPrice = existingItem.UnitPrice;
                    existingItem.UnitPrice = anonItem.UnitPrice;
                    existingItem.ProductName = anonItem.ProductName;
                    existingItem.PictureUrl = anonItem.PictureUrl;
                    existingItem.LastUpdated = anonItem.LastUpdated;
                }
            }
            else
            {
                mergedItems[anonItem.ProductId] = new BasketItem
                {
                    Id = Guid.NewGuid().ToString(),
                    ProductId = anonItem.ProductId,
                    ProductName = anonItem.ProductName,
                    UnitPrice = anonItem.UnitPrice,
                    OldUnitPrice = anonItem.OldUnitPrice,
                    Quantity = anonItem.Quantity,
                    PictureUrl = anonItem.PictureUrl,
                    LastUpdated = anonItem.LastUpdated
                };
            }
        }

        return new CustomerBasket(userBasket.BuyerId)
        {
            Items = mergedItems.Values.ToList()
        };
    }
}

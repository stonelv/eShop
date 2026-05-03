using System.Text.Json.Serialization;
using eShop.Basket.API.Model;

namespace eShop.Basket.API.Repositories;

public class RedisBasketRepository(ILogger<RedisBasketRepository> logger, IConnectionMultiplexer redis) : IBasketRepository
{
    private readonly IDatabase _database = redis.GetDatabase();
    private const int MergeRetryCount = 3;
    private const int MergeRetryDelayMs = 100;

    private static RedisKey BasketKeyPrefix = "/basket/"u8.ToArray();

    private static RedisKey GetBasketKey(string userId) => BasketKeyPrefix.Append(userId);

    public async Task<bool> DeleteBasketAsync(string id)
    {
        return await _database.KeyDeleteAsync(GetBasketKey(id));
    }

    public async Task<CustomerBasket> GetBasketAsync(string customerId)
    {
        using var data = await _database.StringGetLeaseAsync(GetBasketKey(customerId));

        if (data is null || data.Length == 0)
        {
            return null;
        }
        return JsonSerializer.Deserialize(data.Span, BasketSerializationContext.Default.CustomerBasket);
    }

    public async Task<CustomerBasket> UpdateBasketAsync(CustomerBasket basket)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(basket, BasketSerializationContext.Default.CustomerBasket);
        var created = await _database.StringSetAsync(GetBasketKey(basket.BuyerId), json);

        if (!created)
        {
            logger.LogInformation("Problem occurred persisting the item.");
            return null;
        }


        logger.LogInformation("Basket item persisted successfully.");
        return await GetBasketAsync(basket.BuyerId);
    }

    public async Task<CustomerBasket> MergeBasketsAsync(string anonymousId, string userId)
    {
        if (string.IsNullOrEmpty(anonymousId) || string.IsNullOrEmpty(userId))
        {
            logger.LogWarning("MergeBasketsAsync called with invalid parameters: anonymousId={AnonymousId}, userId={UserId}", anonymousId, userId);
            return null;
        }

        if (anonymousId == userId)
        {
            logger.LogWarning("MergeBasketsAsync called with same anonymousId and userId: {Id}", anonymousId);
            return await GetBasketAsync(userId);
        }

        for (var retry = 0; retry < MergeRetryCount; retry++)
        {
            var result = await TryMergeBasketsWithTransactionAsync(anonymousId, userId);
            if (result != null)
            {
                return result;
            }

            logger.LogWarning("Merge transaction failed, retrying {Retry}/{MaxRetries}...", retry + 1, MergeRetryCount);
            await Task.Delay(MergeRetryDelayMs * (retry + 1));
        }

        logger.LogError("MergeBasketsAsync failed after {RetryCount} retries for anonymousId={AnonymousId}, userId={UserId}", MergeRetryCount, anonymousId, userId);
        return null;
    }

    private async Task<CustomerBasket> TryMergeBasketsWithTransactionAsync(string anonymousId, string userId)
    {
        var anonymousKey = GetBasketKey(anonymousId);
        var userKey = GetBasketKey(userId);

        var transaction = _database.CreateTransaction();

        transaction.AddCondition(Condition.KeyExists(anonymousKey));

        var anonymousBasketData = await _database.StringGetLeaseAsync(anonymousKey);
        var userBasketData = await _database.StringGetLeaseAsync(userKey);

        CustomerBasket anonymousBasket = null;
        CustomerBasket userBasket = null;

        if (anonymousBasketData is not null && anonymousBasketData.Length > 0)
        {
            anonymousBasket = JsonSerializer.Deserialize(anonymousBasketData.Span, BasketSerializationContext.Default.CustomerBasket);
        }

        if (userBasketData is not null && userBasketData.Length > 0)
        {
            userBasket = JsonSerializer.Deserialize(userBasketData.Span, BasketSerializationContext.Default.CustomerBasket);
        }

        if (anonymousBasket == null || !anonymousBasket.Items.Any())
        {
            logger.LogInformation("Anonymous basket is empty or does not exist, nothing to merge");
            return userBasket ?? new CustomerBasket(userId);
        }

        var mergedBasket = MergeBasketItems(userBasket ?? new CustomerBasket(userId), anonymousBasket);

        var mergedJson = JsonSerializer.SerializeToUtf8Bytes(mergedBasket, BasketSerializationContext.Default.CustomerBasket);

        _ = transaction.StringSetAsync(userKey, mergedJson);
        _ = transaction.KeyDeleteAsync(anonymousKey);

        var committed = await transaction.ExecuteAsync();

        if (committed)
        {
            logger.LogInformation("Successfully merged anonymous basket {AnonymousId} into user basket {UserId}", anonymousId, userId);
            return mergedBasket;
        }

        logger.LogWarning("Transaction not committed for merge operation");
        return null;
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

[JsonSerializable(typeof(CustomerBasket))]
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
public partial class BasketSerializationContext : JsonSerializerContext
{

}

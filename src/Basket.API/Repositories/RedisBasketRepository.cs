using System.Text;
using System.Text.Json.Serialization;
using eShop.Basket.API.Model;
using StackExchange.Redis;

namespace eShop.Basket.API.Repositories;

public class RedisBasketRepository(ILogger<RedisBasketRepository> logger, IConnectionMultiplexer redis) : IBasketRepository
{
    private readonly IDatabase _database = redis.GetDatabase();
    private const int MergeRetryCount = 5;
    private const int MergeRetryDelayMs = 50;

    private const string MergeBasketsScript = @"
        local anonKey = KEYS[1]
        local userKey = KEYS[2]
        
        local expectedAnon = ARGV[1]
        local expectedUser = ARGV[2]
        local mergedValue = ARGV[3]
        local userId = ARGV[4]
        
        local currentAnon = redis.call('GET', anonKey)
        local currentUser = redis.call('GET', userKey)
        
        local function isEmpty(value)
            return value == nil or value == false or value == ''
        end
        
        if not isEmpty(expectedAnon) then
            if currentAnon ~= expectedAnon then
                return redis.error_reply('ANONYMOUS_BASKET_MODIFIED')
            end
        end
        
        if not isEmpty(expectedUser) then
            if currentUser ~= expectedUser then
                return redis.error_reply('USER_BASKET_MODIFIED')
            end
        end
        
        if isEmpty(expectedAnon) or isEmpty(currentAnon) then
            if not isEmpty(currentUser) then
                return currentUser
            else
                local emptyBasket = cjson.encode({ BuyerId = userId, Items = {} })
                redis.call('SET', userKey, emptyBasket)
                return emptyBasket
            end
        end
        
        redis.call('SET', userKey, mergedValue)
        redis.call('DEL', anonKey)
        
        return mergedValue
    ";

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
            var result = await TryMergeBasketsAtomicallyAsync(anonymousId, userId);
            if (result != null)
            {
                return result;
            }

            logger.LogWarning("Merge failed due to concurrent modification, retrying {Retry}/{MaxRetries}...", retry + 1, MergeRetryCount);
            await Task.Delay(MergeRetryDelayMs * (retry + 1));
        }

        logger.LogError("MergeBasketsAsync failed after {RetryCount} retries for anonymousId={AnonymousId}, userId={UserId}", MergeRetryCount, anonymousId, userId);
        return null;
    }

    private async Task<CustomerBasket> TryMergeBasketsAtomicallyAsync(string anonymousId, string userId)
    {
        var anonymousKey = GetBasketKey(anonymousId);
        var userKey = GetBasketKey(userId);

        var anonValue = await _database.StringGetAsync(anonymousKey);
        var userValue = await _database.StringGetAsync(userKey);

        CustomerBasket? anonBasket = null;
        CustomerBasket? userBasket = null;

        if (anonValue.HasValue && !anonValue.IsNullOrEmpty)
        {
            try
            {
                anonBasket = JsonSerializer.Deserialize(anonValue, BasketSerializationContext.Default.CustomerBasket);
            }
            catch (JsonException ex)
            {
                logger.LogError(ex, "Failed to deserialize anonymous basket");
                anonBasket = null;
            }
        }

        if (userValue.HasValue && !userValue.IsNullOrEmpty)
        {
            try
            {
                userBasket = JsonSerializer.Deserialize(userValue, BasketSerializationContext.Default.CustomerBasket);
            }
            catch (JsonException ex)
            {
                logger.LogError(ex, "Failed to deserialize user basket");
                userBasket = null;
            }
        }

        if (anonBasket == null || !anonBasket.Items.Any())
        {
            logger.LogInformation("Anonymous basket is empty or does not exist, nothing to merge");
            return userBasket ?? new CustomerBasket(userId);
        }

        var mergedBasket = MergeBasketItems(userBasket ?? new CustomerBasket(userId), anonBasket);
        var mergedJson = JsonSerializer.Serialize(mergedBasket, BasketSerializationContext.Default.CustomerBasket);

        try
        {
            var keys = new RedisKey[] { anonymousKey, userKey };
            var values = new RedisValue[]
            {
                anonValue.IsNullOrEmpty ? RedisValue.EmptyString : anonValue,
                userValue.IsNullOrEmpty ? RedisValue.EmptyString : userValue,
                mergedJson,
                userId
            };

            var result = await _database.ScriptEvaluateAsync(MergeBasketsScript, keys, values);

            if (result.IsNull)
            {
                logger.LogWarning("Lua script returned null, merge may have failed");
                return null;
            }

            var resultStr = result.ToString();
            if (string.IsNullOrEmpty(resultStr))
            {
                return null;
            }

            var finalBasket = JsonSerializer.Deserialize(resultStr, BasketSerializationContext.Default.CustomerBasket);

            logger.LogInformation("Successfully merged anonymous basket {AnonymousId} into user basket {UserId}, resulting in {ItemCount} items",
                anonymousId, userId, finalBasket?.Items.Count ?? 0);

            return finalBasket;
        }
        catch (RedisServerException ex) when (ex.Message.Contains("ANONYMOUS_BASKET_MODIFIED") || ex.Message.Contains("USER_BASKET_MODIFIED"))
        {
            logger.LogWarning("Concurrent modification detected during merge: {Message}", ex.Message);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error executing merge script");
            return null;
        }
    }

    public async Task<(bool Success, string? Error)> TestMergeScriptAsync(string anonymousId, string userId, CustomerBasket mergedBasket)
    {
        var anonymousKey = GetBasketKey(anonymousId);
        var userKey = GetBasketKey(userId);

        var anonValue = await _database.StringGetAsync(anonymousKey);
        var userValue = await _database.StringGetAsync(userKey);
        var mergedJson = JsonSerializer.Serialize(mergedBasket, BasketSerializationContext.Default.CustomerBasket);

        try
        {
            var keys = new RedisKey[] { anonymousKey, userKey };
            var values = new RedisValue[]
            {
                anonValue.IsNullOrEmpty ? RedisValue.EmptyString : anonValue,
                userValue.IsNullOrEmpty ? RedisValue.EmptyString : userValue,
                mergedJson,
                userId
            };

            var result = await _database.ScriptEvaluateAsync(MergeBasketsScript, keys, values);
            return (true, null);
        }
        catch (RedisServerException ex)
        {
            return (false, ex.Message);
        }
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

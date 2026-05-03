using System.Diagnostics.CodeAnalysis;
using eShop.Basket.API.Repositories;
using eShop.Basket.API.Extensions;
using eShop.Basket.API.Model;
using Google.Protobuf.WellKnownTypes;

namespace eShop.Basket.API.Grpc;

public class BasketService(
    IBasketRepository repository,
    ILogger<BasketService> logger) : Basket.BasketBase
{
    [AllowAnonymous]
    public override async Task<CustomerBasketResponse> GetBasket(GetBasketRequest request, ServerCallContext context)
    {
        var userId = context.GetUserIdentity();
        var anonymousId = request.AnonymousId;

        var effectiveId = userId ?? anonymousId;

        if (string.IsNullOrEmpty(effectiveId))
        {
            return new();
        }

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("Begin GetBasketById call from method {Method} for basket id {Id}", context.Method, effectiveId);
        }

        var data = await repository.GetBasketAsync(effectiveId);

        if (data is not null)
        {
            return MapToCustomerBasketResponse(data);
        }

        return new();
    }

    public override async Task<CustomerBasketResponse> UpdateBasket(UpdateBasketRequest request, ServerCallContext context)
    {
        var userId = context.GetUserIdentity();
        var buyerId = string.IsNullOrEmpty(request.BuyerId) ? userId : request.BuyerId;

        if (string.IsNullOrEmpty(buyerId))
        {
            ThrowNotAuthenticated();
        }

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("Begin UpdateBasket call from method {Method} for basket id {Id}", context.Method, buyerId);
        }

        var customerBasket = MapToCustomerBasket(buyerId, request);
        var response = await repository.UpdateBasketAsync(customerBasket);
        if (response is null)
        {
            ThrowBasketDoesNotExist(buyerId);
        }

        return MapToCustomerBasketResponse(response);
    }

    public override async Task<DeleteBasketResponse> DeleteBasket(DeleteBasketRequest request, ServerCallContext context)
    {
        var userId = context.GetUserIdentity();
        var buyerId = string.IsNullOrEmpty(request.BuyerId) ? userId : request.BuyerId;

        if (string.IsNullOrEmpty(buyerId))
        {
            ThrowNotAuthenticated();
        }

        await repository.DeleteBasketAsync(buyerId);
        return new();
    }

    public override async Task<CustomerBasketResponse> MergeBaskets(MergeBasketsRequest request, ServerCallContext context)
    {
        var userId = context.GetUserIdentity();
        var anonymousId = request.AnonymousId;

        if (string.IsNullOrEmpty(userId))
        {
            ThrowNotAuthenticated();
        }

        if (string.IsNullOrEmpty(anonymousId))
        {
            logger.LogWarning("MergeBaskets called without anonymousId for user {UserId}", userId);
            var existingBasket = await repository.GetBasketAsync(userId);
            return existingBasket != null ? MapToCustomerBasketResponse(existingBasket) : new();
        }

        if (anonymousId == userId)
        {
            logger.LogWarning("MergeBaskets called with same anonymousId and userId: {Id}", userId);
            var existingBasket = await repository.GetBasketAsync(userId);
            return existingBasket != null ? MapToCustomerBasketResponse(existingBasket) : new();
        }

        logger.LogInformation("Merging anonymous basket {AnonymousId} into user basket {UserId}", anonymousId, userId);

        var mergedBasket = await repository.MergeBasketsAsync(anonymousId, userId);

        if (mergedBasket == null)
        {
            logger.LogError("MergeBaskets failed for anonymousId={AnonymousId}, userId={UserId}", anonymousId, userId);
            return new();
        }

        return MapToCustomerBasketResponse(mergedBasket);
    }

    [DoesNotReturn]
    private static void ThrowNotAuthenticated() => throw new RpcException(new Status(StatusCode.Unauthenticated, "The caller is not authenticated."));

    [DoesNotReturn]
    private static void ThrowBasketDoesNotExist(string userId) => throw new RpcException(new Status(StatusCode.NotFound, $"Basket with buyer id {userId} does not exist"));

    private static CustomerBasketResponse MapToCustomerBasketResponse(CustomerBasket customerBasket)
    {
        var response = new CustomerBasketResponse
        {
            BuyerId = customerBasket.BuyerId
        };

        foreach (var item in customerBasket.Items)
        {
            response.Items.Add(new BasketItem()
            {
                Id = item.Id ?? string.Empty,
                ProductId = item.ProductId,
                ProductName = item.ProductName ?? string.Empty,
                UnitPrice = (double)item.UnitPrice,
                OldUnitPrice = (double)item.OldUnitPrice,
                Quantity = item.Quantity,
                PictureUrl = item.PictureUrl ?? string.Empty,
                LastUpdated = item.LastUpdated.ToTimestamp()
            });
        }

        return response;
    }

    private static CustomerBasket MapToCustomerBasket(string userId, UpdateBasketRequest customerBasketRequest)
    {
        var response = new CustomerBasket
        {
            BuyerId = userId
        };

        foreach (var item in customerBasketRequest.Items)
        {
            response.Items.Add(new()
            {
                Id = string.IsNullOrEmpty(item.Id) ? Guid.NewGuid().ToString() : item.Id,
                ProductId = item.ProductId,
                ProductName = item.ProductName,
                UnitPrice = (decimal)item.UnitPrice,
                OldUnitPrice = (decimal)item.OldUnitPrice,
                Quantity = item.Quantity,
                PictureUrl = item.PictureUrl,
                LastUpdated = item.LastUpdated != null ? item.LastUpdated.ToDateTimeOffset() : DateTimeOffset.UtcNow
            });
        }

        return response;
    }
}

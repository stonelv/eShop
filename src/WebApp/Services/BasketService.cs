using eShop.Basket.API.Grpc;
using Microsoft.AspNetCore.Http;
using GrpcBasketItem = eShop.Basket.API.Grpc.BasketItem;
using GrpcBasketClient = eShop.Basket.API.Grpc.Basket.BasketClient;

namespace eShop.WebApp.Services;

public class BasketService(
    GrpcBasketClient basketClient,
    IAnonymousIdService anonymousIdService,
    IHttpContextAccessor httpContextAccessor)
{
    public async Task<IReadOnlyCollection<BasketQuantity>> GetBasketAsync()
    {
        var request = new GetBasketRequest();

        var httpContext = httpContextAccessor.HttpContext;
        if (httpContext != null)
        {
            var user = httpContext.User;
            if (!user.Identity?.IsAuthenticated ?? true)
            {
                var anonymousId = anonymousIdService.GetAnonymousId(httpContext);
                if (!string.IsNullOrEmpty(anonymousId))
                {
                    request.AnonymousId = anonymousId;
                }
            }
        }

        var result = await basketClient.GetBasketAsync(request);
        return MapToBasket(result);
    }

    public async Task DeleteBasketAsync()
    {
        var request = new DeleteBasketRequest();

        var httpContext = httpContextAccessor.HttpContext;
        if (httpContext != null)
        {
            var user = httpContext.User;
            if (!user.Identity?.IsAuthenticated ?? true)
            {
                var anonymousId = anonymousIdService.GetAnonymousId(httpContext);
                if (!string.IsNullOrEmpty(anonymousId))
                {
                    request.BuyerId = anonymousId;
                }
            }
        }

        await basketClient.DeleteBasketAsync(request);
    }

    public async Task UpdateBasketAsync(IReadOnlyCollection<BasketQuantity> basket)
    {
        var updatePayload = new UpdateBasketRequest();

        var httpContext = httpContextAccessor.HttpContext;
        if (httpContext != null)
        {
            var user = httpContext.User;
            if (!user.Identity?.IsAuthenticated ?? true)
            {
                var anonymousId = anonymousIdService.GetOrCreateAnonymousId(httpContext);
                updatePayload.BuyerId = anonymousId;
            }
        }

        foreach (var item in basket)
        {
            var updateItem = new GrpcBasketItem
            {
                ProductId = item.ProductId,
                Quantity = item.Quantity,
            };
            updatePayload.Items.Add(updateItem);
        }

        await basketClient.UpdateBasketAsync(updatePayload);
    }

    public async Task<CustomerBasketResponse?> MergeBasketsAsync(string anonymousId)
    {
        try
        {
            return await basketClient.MergeBasketsAsync(new MergeBasketsRequest
            {
                AnonymousId = anonymousId
            });
        }
        catch
        {
            return null;
        }
    }

    private static List<BasketQuantity> MapToBasket(CustomerBasketResponse response)
    {
        var result = new List<BasketQuantity>();
        foreach (var item in response.Items)
        {
            result.Add(new BasketQuantity(item.ProductId, item.Quantity));
        }

        return result;
    }
}

public record BasketQuantity(int ProductId, int Quantity);

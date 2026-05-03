using eShop.Basket.API.Grpc;
using Grpc.Core;

namespace eShop.WebApp.Services;

public class BasketMergerService(
    Basket.BasketClient basketClient,
    IAnonymousIdService anonymousIdService,
    ILogger<BasketMergerService> logger)
{
    public async Task<CustomerBasketResponse?> MergeAnonymousBasketOnLoginAsync(HttpContext context)
    {
        var anonymousId = anonymousIdService.GetAnonymousId(context);

        if (string.IsNullOrEmpty(anonymousId))
        {
            logger.LogDebug("No anonymous basket found to merge");
            return null;
        }

        logger.LogInformation("Attempting to merge anonymous basket {AnonymousId} on user login", anonymousId);

        try
        {
            var response = await basketClient.MergeBasketsAsync(new MergeBasketsRequest
            {
                AnonymousId = anonymousId
            });

            if (response != null)
            {
                logger.LogInformation("Successfully merged anonymous basket {AnonymousId}, resulting basket has {ItemCount} items",
                    anonymousId, response.Items.Count);

                anonymousIdService.ClearAnonymousId(context);
            }

            return response;
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.Unauthenticated)
        {
            logger.LogWarning("MergeBaskets failed: User not authenticated");
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to merge anonymous basket {AnonymousId}", anonymousId);
            return null;
        }
    }
}

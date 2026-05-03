using System.Security.Claims;
using eShop.Basket.API.Repositories;
using eShop.Basket.API.Grpc;
using eShop.Basket.API.Model;
using eShop.Basket.UnitTests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;
using BasketItem = eShop.Basket.API.Model.BasketItem;

namespace eShop.Basket.UnitTests;

[TestClass]
public class BasketServiceTests
{
    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task GetBasketReturnsEmptyForNoUser()
    {
        var mockRepository = Substitute.For<IBasketRepository>();
        var service = new BasketService(mockRepository, NullLogger<BasketService>.Instance);
        var serverCallContext = TestServerCallContext.Create(cancellationToken: TestContext.CancellationToken);
        serverCallContext.SetUserState("__HttpContext", new DefaultHttpContext());

        var response = await service.GetBasket(new GetBasketRequest(), serverCallContext);

        Assert.IsInstanceOfType<CustomerBasketResponse>(response);
        Assert.IsEmpty(response.Items);
    }

    [TestMethod]
    public async Task GetBasketReturnsItemsForValidUserId()
    {
        var mockRepository = Substitute.For<IBasketRepository>();
        List<BasketItem> items = [new BasketItem { Id = "some-id" }];
        mockRepository.GetBasketAsync("1").Returns(Task.FromResult(new CustomerBasket { BuyerId = "1", Items = items }));
        var service = new BasketService(mockRepository, NullLogger<BasketService>.Instance);
        var serverCallContext = TestServerCallContext.Create(cancellationToken: TestContext.CancellationToken);
        var httpContext = new DefaultHttpContext();
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")]));
        serverCallContext.SetUserState("__HttpContext", httpContext);

        var response = await service.GetBasket(new GetBasketRequest(), serverCallContext);

        Assert.IsInstanceOfType<CustomerBasketResponse>(response);
        Assert.HasCount(1, response.Items);
    }

    [TestMethod]
    public async Task GetBasketReturnsItemsForAnonymousId()
    {
        var mockRepository = Substitute.For<IBasketRepository>();
        var anonymousId = "anon-123";
        List<BasketItem> items = [new BasketItem { Id = "some-id", ProductId = 1, Quantity = 2 }];
        mockRepository.GetBasketAsync(anonymousId).Returns(Task.FromResult(new CustomerBasket { BuyerId = anonymousId, Items = items }));
        var service = new BasketService(mockRepository, NullLogger<BasketService>.Instance);
        var serverCallContext = TestServerCallContext.Create(cancellationToken: TestContext.CancellationToken);
        serverCallContext.SetUserState("__HttpContext", new DefaultHttpContext());

        var response = await service.GetBasket(new GetBasketRequest { AnonymousId = anonymousId }, serverCallContext);

        Assert.IsInstanceOfType<CustomerBasketResponse>(response);
        Assert.HasCount(1, response.Items);
        Assert.AreEqual(1, response.Items[0].ProductId);
        Assert.AreEqual(2, response.Items[0].Quantity);
    }

    [TestMethod]
    public async Task GetBasketReturnsEmptyForInvalidUserId()
    {
        var mockRepository = Substitute.For<IBasketRepository>();
        List<BasketItem> items = [new BasketItem { Id = "some-id" }];
        mockRepository.GetBasketAsync("1").Returns(Task.FromResult(new CustomerBasket { BuyerId = "1", Items = items }));
        var service = new BasketService(mockRepository, NullLogger<BasketService>.Instance);
        var serverCallContext = TestServerCallContext.Create(cancellationToken: TestContext.CancellationToken);
        var httpContext = new DefaultHttpContext();
        serverCallContext.SetUserState("__HttpContext", httpContext);

        var response = await service.GetBasket(new GetBasketRequest(), serverCallContext);

        Assert.IsInstanceOfType<CustomerBasketResponse>(response);
        Assert.IsEmpty(response.Items);
    }

    [TestMethod]
    public async Task MergeBaskets_ThrowsUnauthenticated_WhenNoUserId()
    {
        var mockRepository = Substitute.For<IBasketRepository>();
        var service = new BasketService(mockRepository, NullLogger<BasketService>.Instance);
        var serverCallContext = TestServerCallContext.Create(cancellationToken: TestContext.CancellationToken);
        serverCallContext.SetUserState("__HttpContext", new DefaultHttpContext());

        var exception = await Assert.ThrowsExceptionAsync<RpcException>(() =>
            service.MergeBaskets(new MergeBasketsRequest { AnonymousId = "anon-123" }, serverCallContext));

        Assert.AreEqual(StatusCode.Unauthenticated, exception.StatusCode);
    }

    [TestMethod]
    public async Task MergeBaskets_ReturnsUserBasket_WhenAnonymousIdEmpty()
    {
        var mockRepository = Substitute.For<IBasketRepository>();
        var userId = "user-1";
        List<BasketItem> userItems = [new BasketItem { Id = "item-1", ProductId = 1, Quantity = 1 }];
        mockRepository.GetBasketAsync(userId).Returns(Task.FromResult(new CustomerBasket { BuyerId = userId, Items = userItems }));
        var service = new BasketService(mockRepository, NullLogger<BasketService>.Instance);
        var serverCallContext = TestServerCallContext.Create(cancellationToken: TestContext.CancellationToken);
        var httpContext = new DefaultHttpContext();
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", userId)]));
        serverCallContext.SetUserState("__HttpContext", httpContext);

        var response = await service.MergeBaskets(new MergeBasketsRequest { AnonymousId = "" }, serverCallContext);

        Assert.IsNotNull(response);
        Assert.HasCount(1, response.Items);
        await mockRepository.DidNotReceive().MergeBasketsAsync(Arg.Any<string>(), Arg.Any<string>());
    }

    [TestMethod]
    public async Task MergeBaskets_CallsRepositoryAndReturnsMergedBasket()
    {
        var mockRepository = Substitute.For<IBasketRepository>();
        var userId = "user-1";
        var anonymousId = "anon-123";
        var mergedItems = new List<BasketItem>
        {
            new() { Id = "item-1", ProductId = 1, Quantity = 3 },
            new() { Id = "item-2", ProductId = 2, Quantity = 1 }
        };
        var mergedBasket = new CustomerBasket { BuyerId = userId, Items = mergedItems };
        mockRepository.MergeBasketsAsync(anonymousId, userId).Returns(Task.FromResult(mergedBasket));

        var service = new BasketService(mockRepository, NullLogger<BasketService>.Instance);
        var serverCallContext = TestServerCallContext.Create(cancellationToken: TestContext.CancellationToken);
        var httpContext = new DefaultHttpContext();
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", userId)]));
        serverCallContext.SetUserState("__HttpContext", httpContext);

        var response = await service.MergeBaskets(new MergeBasketsRequest { AnonymousId = anonymousId }, serverCallContext);

        Assert.IsNotNull(response);
        Assert.AreEqual(userId, response.BuyerId);
        Assert.HasCount(2, response.Items);
        await mockRepository.Received().MergeBasketsAsync(anonymousId, userId);
    }

    [TestMethod]
    public async Task MergeBaskets_ReturnsEmpty_WhenMergeFails()
    {
        var mockRepository = Substitute.For<IBasketRepository>();
        var userId = "user-1";
        var anonymousId = "anon-123";
        mockRepository.MergeBasketsAsync(anonymousId, userId).Returns(Task.FromResult<CustomerBasket>(null));

        var service = new BasketService(mockRepository, NullLogger<BasketService>.Instance);
        var serverCallContext = TestServerCallContext.Create(cancellationToken: TestContext.CancellationToken);
        var httpContext = new DefaultHttpContext();
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", userId)]));
        serverCallContext.SetUserState("__HttpContext", httpContext);

        var response = await service.MergeBaskets(new MergeBasketsRequest { AnonymousId = anonymousId }, serverCallContext);

        Assert.IsNotNull(response);
        Assert.IsEmpty(response.BuyerId);
        Assert.IsEmpty(response.Items);
    }

    [TestMethod]
    public async Task UpdateBasket_AllowsBuyerIdOverride()
    {
        var mockRepository = Substitute.For<IBasketRepository>();
        var anonymousId = "anon-123";
        var items = new List<BasketItem>
        {
            new() { ProductId = 1, Quantity = 2 }
        };
        var updatedBasket = new CustomerBasket { BuyerId = anonymousId, Items = items };
        mockRepository.UpdateBasketAsync(Arg.Any<CustomerBasket>()).Returns(Task.FromResult(updatedBasket));

        var service = new BasketService(mockRepository, NullLogger<BasketService>.Instance);
        var serverCallContext = TestServerCallContext.Create(cancellationToken: TestContext.CancellationToken);
        var httpContext = new DefaultHttpContext();
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "user-1")]));
        serverCallContext.SetUserState("__HttpContext", httpContext);

        var request = new UpdateBasketRequest
        {
            BuyerId = anonymousId
        };
        request.Items.Add(new global::eShop.Basket.API.Grpc.BasketItem { ProductId = 1, Quantity = 2 });

        var response = await service.UpdateBasket(request, serverCallContext);

        Assert.IsNotNull(response);
        await mockRepository.Received().UpdateBasketAsync(Arg.Is<CustomerBasket>(b => b.BuyerId == anonymousId));
    }
}

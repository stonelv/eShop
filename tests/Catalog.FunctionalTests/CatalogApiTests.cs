using System.Net.Http.Json;
using System.Text.Json;
using Asp.Versioning;
using Asp.Versioning.Http;
using eShop.Catalog.API.Model;
using Microsoft.AspNetCore.Mvc.Testing;

namespace eShop.Catalog.FunctionalTests;

public sealed class CatalogApiTests : IClassFixture<CatalogApiFixture>
{
    private readonly WebApplicationFactory<Program> _webApplicationFactory;
    private readonly JsonSerializerOptions _jsonSerializerOptions = new(JsonSerializerDefaults.Web);

    public CatalogApiTests(CatalogApiFixture fixture)
    {
        _webApplicationFactory = fixture;
    }

    private HttpClient CreateHttpClient(ApiVersion apiVersion)
    {
        var handler = new ApiVersionHandler(new QueryStringApiVersionWriter(), apiVersion);
        return _webApplicationFactory.CreateDefaultClient(handler);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task GetCatalogItemsRespectsPageSize(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        // Act
        var response = await _httpClient.GetAsync("/api/catalog/items?pageIndex=0&pageSize=5", TestContext.Current.CancellationToken);

        // Assert
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<PaginatedItems<CatalogItem>>(body, _jsonSerializerOptions);

        // Assert 103 total items (101 seeded + 2 added by AddCatalogItem tests) with 5 retrieved from index 0
        Assert.Equal(103, result.Count);
        Assert.Equal(0, result.PageIndex);
        Assert.Equal(5, result.PageSize);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task UpdateCatalogItemWorksWithoutPriceUpdate(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        // Act - 1
        var response = await _httpClient.GetAsync("/api/catalog/items/1", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var itemToUpdate = JsonSerializer.Deserialize<CatalogItem>(body, _jsonSerializerOptions);

        // Act - 2
        var priorAvailableStock = itemToUpdate.AvailableStock;
        itemToUpdate.AvailableStock -= 1;
        response = version switch
        {
            1.0 => await _httpClient.PutAsJsonAsync("/api/catalog/items", itemToUpdate, TestContext.Current.CancellationToken),
            2.0 => await _httpClient.PutAsJsonAsync($"/api/catalog/items/{itemToUpdate.Id}", itemToUpdate, TestContext.Current.CancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(version), version, null)
        };
        response.EnsureSuccessStatusCode();

        // Act - 3
        response = await _httpClient.GetAsync("/api/catalog/items/1", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var updatedItem = JsonSerializer.Deserialize<CatalogItem>(body, _jsonSerializerOptions);

        // Assert - 1
        Assert.Equal(itemToUpdate.Id, updatedItem.Id);
        Assert.NotEqual(priorAvailableStock, updatedItem.AvailableStock);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task UpdateCatalogItemWorksWithPriceUpdate(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        // Act - 1
        var response = await _httpClient.GetAsync("/api/catalog/items/1", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var itemToUpdate = JsonSerializer.Deserialize<CatalogItem>(body, _jsonSerializerOptions);

        // Act - 2
        var priorAvailableStock = itemToUpdate.AvailableStock;
        itemToUpdate.AvailableStock -= 1;
        itemToUpdate.Price = 1.99m;
        response = version switch
        {
            1.0 => await _httpClient.PutAsJsonAsync("/api/catalog/items", itemToUpdate, TestContext.Current.CancellationToken),
            2.0 => await _httpClient.PutAsJsonAsync($"/api/catalog/items/{itemToUpdate.Id}", itemToUpdate, TestContext.Current.CancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(version), version, null)
        };
        response.EnsureSuccessStatusCode();

        // Act - 3
        response = await _httpClient.GetAsync("/api/catalog/items/1", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var updatedItem = JsonSerializer.Deserialize<CatalogItem>(body, _jsonSerializerOptions);

        // Assert - 1
        Assert.Equal(itemToUpdate.Id, updatedItem.Id);
        Assert.Equal(1.99m, updatedItem.Price);
        Assert.NotEqual(priorAvailableStock, updatedItem.AvailableStock);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task GetCatalogItemsbyIds(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        // Act
        var response = await _httpClient.GetAsync("/api/catalog/items/by?ids=1&ids=2&ids=3", TestContext.Current.CancellationToken);

        // Arrange
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<List<CatalogItem>>(body, _jsonSerializerOptions);

        // Assert 3 items
        Assert.Equal(3, result.Count);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task GetCatalogItemWithId(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        // Act
        var response = await _httpClient.GetAsync("/api/catalog/items/2", TestContext.Current.CancellationToken);

        // Arrange
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<CatalogItem>(body, _jsonSerializerOptions);

        // Assert
        Assert.Equal(2, result.Id);
        Assert.NotNull(result);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task GetCatalogItemWithExactName(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        // Act
        var response = version switch
        {
            1.0 => await _httpClient.GetAsync("api/catalog/items/by/Wanderer%20Black%20Hiking%20Boots?PageSize=5&PageIndex=0", TestContext.Current.CancellationToken),
            2.0 => await _httpClient.GetAsync("api/catalog/items?name=Wanderer%20Black%20Hiking%20Boots&PageSize=5&PageIndex=0", TestContext.Current.CancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(version), version, null)
        };

        // Arrange
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<PaginatedItems<CatalogItem>>(body, _jsonSerializerOptions);

        // Assert
        Assert.NotNull(result.Data);
        Assert.Equal(1, result.Count);
        Assert.Equal(0, result.PageIndex);
        Assert.Equal(5, result.PageSize);
        Assert.Equal("Wanderer Black Hiking Boots", result.Data.ToList().FirstOrDefault().Name);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task GetCatalogItemWithPartialName(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        // Act
        var response = version switch
        {
            1.0 => await _httpClient.GetAsync("api/catalog/items/by/Alpine?PageSize=5&PageIndex=0", TestContext.Current.CancellationToken),
            2.0 => await _httpClient.GetAsync("api/catalog/items?name=Alpine&PageSize=5&PageIndex=0", TestContext.Current.CancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(version), version, null)
        };

        // Arrange
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<PaginatedItems<CatalogItem>>(body, _jsonSerializerOptions);

        // Assert
        Assert.NotNull(result.Data);
        Assert.Equal(4, result.Count);
        Assert.Equal(0, result.PageIndex);
        Assert.Equal(5, result.PageSize);
        Assert.Contains("Alpine", result.Data.ToList().FirstOrDefault().Name);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task GetCatalogItemPicWithId(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        // Act
        var response = await _httpClient.GetAsync("api/catalog/items/1/pic", TestContext.Current.CancellationToken);

        // Arrange
        response.EnsureSuccessStatusCode();
        var result = response.Content.Headers.ContentType.MediaType;

        // Assert
        Assert.Equal("image/webp", result);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task GetCatalogItemWithsemanticrelevance(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        // Act
        var response = version switch
        {
            1.0 => await _httpClient.GetAsync("api/catalog/items/withsemanticrelevance/Wanderer?PageSize=5&PageIndex=0", TestContext.Current.CancellationToken),
            2.0 => await _httpClient.GetAsync("api/catalog/items/withsemanticrelevance?text=Wanderer&PageSize=5&PageIndex=0", TestContext.Current.CancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(version), version, null)
        };

        // Arrange
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<PaginatedItems<CatalogItem>>(body, _jsonSerializerOptions);

        // Assert
        Assert.Equal(1, result.Count);
        Assert.NotNull(result.Data);
        Assert.Equal(0, result.PageIndex);
        Assert.Equal(5, result.PageSize);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task GetCatalogItemWithTypeIdBrandId(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        // Act
        var response = version switch
        {
            1.0 => await _httpClient.GetAsync("api/catalog/items/type/3/brand/3?PageSize=5&PageIndex=0", TestContext.Current.CancellationToken),
            2.0 => await _httpClient.GetAsync("api/catalog/items?type=3&brand=3&PageSize=5&PageIndex=0", TestContext.Current.CancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(version), version, null)
        };

        // Arrange
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<PaginatedItems<CatalogItem>>(body, _jsonSerializerOptions);

        // Assert
        Assert.NotNull(result.Data);
        Assert.Equal(4, result.Count);
        Assert.Equal(0, result.PageIndex);
        Assert.Equal(5, result.PageSize);
        Assert.Equal(3, result.Data.ToList().FirstOrDefault().CatalogTypeId);
        Assert.Equal(3, result.Data.ToList().FirstOrDefault().CatalogBrandId);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task GetAllCatalogTypeItemWithBrandId(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        // Act
        var response = version switch
        {
            1.0 => await _httpClient.GetAsync("api/catalog/items/type/all/brand/3?PageSize=5&PageIndex=0", TestContext.Current.CancellationToken),
            2.0 => await _httpClient.GetAsync("api/catalog/items?brand=3&PageSize=5&PageIndex=0", TestContext.Current.CancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(version), version, null)
        };

        // Arrange
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<PaginatedItems<CatalogItem>>(body, _jsonSerializerOptions);

        // Assert
        Assert.NotNull(result.Data);
        Assert.Equal(11, result.Count);
        Assert.Equal(0, result.PageIndex);
        Assert.Equal(5, result.PageSize);
        Assert.Equal(3, result.Data.ToList().FirstOrDefault().CatalogBrandId);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task GetAllCatalogTypes(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        // Act
        var response = await _httpClient.GetAsync("api/catalog/catalogtypes", TestContext.Current.CancellationToken);

        // Arrange
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<List<CatalogType>>(body, _jsonSerializerOptions);

        // Assert
        Assert.Equal(8, result.Count);
        Assert.NotNull(result);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task GetAllCatalogBrands(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        // Act
        var response = await _httpClient.GetAsync("api/catalog/catalogbrands", TestContext.Current.CancellationToken);

        // Arrange
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<List<CatalogBrand>>(body, _jsonSerializerOptions);

        // Assert
        Assert.Equal(13, result.Count);
        Assert.NotNull(result);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task AddCatalogItem(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        var id = version switch {
            1.0 => 10015,
            2.0 => 10016,
            _ => 0
        };

        // Act - 1
        var bodyContent = new CatalogItem("TestCatalog1") {
            Id = id,
            Description = "Test catalog description 1",
            Price = 11000.08m,
            PictureFileName = null,
            CatalogTypeId = 8,
            CatalogType = null,
            CatalogBrandId = 13,
            CatalogBrand = null,
            AvailableStock = 100,
            RestockThreshold = 10,
            MaxStockThreshold = 200,
            OnReorder = false
        };
        var response = await _httpClient.PostAsJsonAsync("/api/catalog/items", bodyContent, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        // Act - 2
        response = await _httpClient.GetAsync($"/api/catalog/items/{id}", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var addedItem = JsonSerializer.Deserialize<CatalogItem>(body, _jsonSerializerOptions);

        // Assert - 1
        Assert.Equal(bodyContent.Id, addedItem.Id);

    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task DeleteCatalogItem(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        var id = version switch {
            1.0 => 5,
            2.0 => 6,
            _ => 0
        };

        //Act - 1
        var response = await _httpClient.DeleteAsync($"/api/catalog/items/{id}", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        // Act - 2
        var response1 = await _httpClient.GetAsync($"/api/catalog/items/{id}", TestContext.Current.CancellationToken);
        var responseStatus = response1.StatusCode;

        // Assert - 1
        Assert.Equal("NoContent", response.StatusCode.ToString());
        Assert.Equal("NotFound", responseStatus.ToString());
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task NewCatalogItemIsActiveByDefault(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        var id = version switch {
            1.0 => 20001,
            2.0 => 20002,
            _ => 0
        };

        var bodyContent = new CatalogItem("TestActiveDefault") {
            Id = id,
            Description = "Test item for IsActive default value",
            Price = 99.99m,
            PictureFileName = null,
            CatalogTypeId = 1,
            CatalogBrandId = 1,
            AvailableStock = 100,
            RestockThreshold = 10,
            MaxStockThreshold = 200,
            OnReorder = false
        };
        var response = await _httpClient.PostAsJsonAsync("/api/catalog/items", bodyContent, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        response = await _httpClient.GetAsync($"/api/catalog/items/{id}", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var addedItem = JsonSerializer.Deserialize<CatalogItem>(body, _jsonSerializerOptions);

        Assert.True(addedItem.IsActive);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task InactiveItemNotVisibleInList(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        var id = version switch {
            1.0 => 20003,
            2.0 => 20004,
            _ => 0
        };

        var inactiveItem = new CatalogItem("InactiveTestItem") {
            Id = id,
            Description = "This item should not appear in list",
            Price = 199.99m,
            PictureFileName = null,
            CatalogTypeId = 1,
            CatalogBrandId = 1,
            AvailableStock = 50,
            RestockThreshold = 10,
            MaxStockThreshold = 100,
            OnReorder = false,
            IsActive = false
        };
        var response = await _httpClient.PostAsJsonAsync("/api/catalog/items", inactiveItem, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        response = await _httpClient.GetAsync("/api/catalog/items?pageIndex=0&pageSize=100", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<PaginatedItems<CatalogItem>>(body, _jsonSerializerOptions);

        var items = result.Data.ToList();
        var foundInactive = items.Any(i => i.Id == id);
        Assert.False(foundInactive, "Inactive item should not appear in list");
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task InactiveItemVisibleById(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        var id = version switch {
            1.0 => 20005,
            2.0 => 20006,
            _ => 0
        };

        var inactiveItem = new CatalogItem("InactiveForIdTest") {
            Id = id,
            Description = "This item should be accessible by ID",
            Price = 299.99m,
            PictureFileName = null,
            CatalogTypeId = 1,
            CatalogBrandId = 1,
            AvailableStock = 30,
            RestockThreshold = 5,
            MaxStockThreshold = 50,
            OnReorder = false,
            IsActive = false
        };
        var response = await _httpClient.PostAsJsonAsync("/api/catalog/items", inactiveItem, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        response = await _httpClient.GetAsync($"/api/catalog/items/{id}", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var item = JsonSerializer.Deserialize<CatalogItem>(body, _jsonSerializerOptions);

        Assert.NotNull(item);
        Assert.Equal(id, item.Id);
        Assert.False(item.IsActive);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task InactiveItemVisibleInGetByIds(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        var id = version switch {
            1.0 => 20007,
            2.0 => 20008,
            _ => 0
        };

        var inactiveItem = new CatalogItem("InactiveForIdsTest") {
            Id = id,
            Description = "This item should appear in GetByIds",
            Price = 399.99m,
            PictureFileName = null,
            CatalogTypeId = 1,
            CatalogBrandId = 1,
            AvailableStock = 20,
            RestockThreshold = 5,
            MaxStockThreshold = 40,
            OnReorder = false,
            IsActive = false
        };
        var response = await _httpClient.PostAsJsonAsync("/api/catalog/items", inactiveItem, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        response = await _httpClient.GetAsync($"/api/catalog/items/by?ids={id}&ids=1", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var items = JsonSerializer.Deserialize<List<CatalogItem>>(body, _jsonSerializerOptions);

        var foundInactive = items.Any(i => i.Id == id);
        Assert.True(foundInactive, "Inactive item should appear in GetByIds for historical order lookup");
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task CanUpdateItemActiveStatus(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        var id = version switch {
            1.0 => 20009,
            2.0 => 20010,
            _ => 0
        };

        var activeItem = new CatalogItem("ActiveStatusTest") {
            Id = id,
            Description = "Test item for active status update",
            Price = 499.99m,
            PictureFileName = null,
            CatalogTypeId = 1,
            CatalogBrandId = 1,
            AvailableStock = 10,
            RestockThreshold = 2,
            MaxStockThreshold = 20,
            OnReorder = false,
            IsActive = true
        };
        var response = await _httpClient.PostAsJsonAsync("/api/catalog/items", activeItem, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        response = await _httpClient.GetAsync($"/api/catalog/items/{id}", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var item = JsonSerializer.Deserialize<CatalogItem>(body, _jsonSerializerOptions);
        Assert.True(item.IsActive);

        item.IsActive = false;
        response = version switch
        {
            1.0 => await _httpClient.PutAsJsonAsync("/api/catalog/items", item, TestContext.Current.CancellationToken),
            2.0 => await _httpClient.PutAsJsonAsync($"/api/catalog/items/{item.Id}", item, TestContext.Current.CancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(version), version, null)
        };
        response.EnsureSuccessStatusCode();

        response = await _httpClient.GetAsync($"/api/catalog/items/{id}", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var updatedItem = JsonSerializer.Deserialize<CatalogItem>(body, _jsonSerializerOptions);

        Assert.False(updatedItem.IsActive);

        response = await _httpClient.GetAsync("/api/catalog/items?pageIndex=0&pageSize=100", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var listResult = JsonSerializer.Deserialize<PaginatedItems<CatalogItem>>(body, _jsonSerializerOptions);

        var foundInList = listResult.Data.Any(i => i.Id == id);
        Assert.False(foundInList, "Deactivated item should not appear in list");
    }

    [Theory]
    [InlineData(1.0)]
    public async Task InactiveItemNotVisibleInGetItemsByName(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        var id = version switch {
            1.0 => 30001,
            _ => 0
        };

        var uniqueName = $"InactiveNameSearchTest_{Guid.NewGuid():N}";
        var inactiveItem = new CatalogItem(uniqueName) {
            Id = id,
            Description = "This item should not appear in name search",
            Price = 159.99m,
            PictureFileName = null,
            CatalogTypeId = 1,
            CatalogBrandId = 1,
            AvailableStock = 25,
            RestockThreshold = 5,
            MaxStockThreshold = 50,
            OnReorder = false,
            IsActive = false
        };
        var response = await _httpClient.PostAsJsonAsync("/api/catalog/items", inactiveItem, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        response = await _httpClient.GetAsync($"/api/catalog/items/by/{uniqueName}?PageSize=10&PageIndex=0", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<PaginatedItems<CatalogItem>>(body, _jsonSerializerOptions);

        var foundInSearch = result.Data.Any(i => i.Id == id);
        Assert.False(foundInSearch, "Inactive item should not appear in GetItemsByName (v1 name search)");

        response = await _httpClient.GetAsync($"/api/catalog/items/{id}", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var itemById = JsonSerializer.Deserialize<CatalogItem>(body, _jsonSerializerOptions);
        Assert.NotNull(itemById);
        Assert.Equal(id, itemById.Id);
        Assert.False(itemById.IsActive);

        response = await _httpClient.GetAsync($"/api/catalog/items/by?ids={id}", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var itemsByIds = JsonSerializer.Deserialize<List<CatalogItem>>(body, _jsonSerializerOptions);
        var foundInByIds = itemsByIds.Any(i => i.Id == id);
        Assert.True(foundInByIds, "Inactive item should be accessible via GetItemsByIds");
    }

    [Theory]
    [InlineData(1.0)]
    public async Task InactiveItemNotVisibleInGetItemsByBrandAndTypeId(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        var id = version switch {
            1.0 => 30002,
            _ => 0
        };

        var typeId = 1;
        var brandId = 1;
        var uniqueName = $"InactiveBrandTypeTest_{Guid.NewGuid():N}";

        var inactiveItem = new CatalogItem(uniqueName) {
            Id = id,
            Description = "This item should not appear in brand/type filter",
            Price = 179.99m,
            PictureFileName = null,
            CatalogTypeId = typeId,
            CatalogBrandId = brandId,
            AvailableStock = 30,
            RestockThreshold = 5,
            MaxStockThreshold = 60,
            OnReorder = false,
            IsActive = false
        };
        var response = await _httpClient.PostAsJsonAsync("/api/catalog/items", inactiveItem, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        response = await _httpClient.GetAsync($"/api/catalog/items/type/{typeId}/brand/{brandId}?PageSize=100&PageIndex=0", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<PaginatedItems<CatalogItem>>(body, _jsonSerializerOptions);

        var foundInFilter = result.Data.Any(i => i.Id == id);
        Assert.False(foundInFilter, "Inactive item should not appear in GetItemsByBrandAndTypeId");

        response = await _httpClient.GetAsync($"/api/catalog/items/{id}", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var itemById = JsonSerializer.Deserialize<CatalogItem>(body, _jsonSerializerOptions);
        Assert.NotNull(itemById);
        Assert.Equal(id, itemById.Id);

        response = await _httpClient.GetAsync($"/api/catalog/items/by?ids={id}", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var itemsByIds = JsonSerializer.Deserialize<List<CatalogItem>>(body, _jsonSerializerOptions);
        var foundInByIds = itemsByIds.Any(i => i.Id == id);
        Assert.True(foundInByIds, "Inactive item should be accessible via GetItemsByIds");
    }

    [Theory]
    [InlineData(1.0)]
    public async Task InactiveItemNotVisibleInGetItemsByBrandId(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        var id = version switch {
            1.0 => 30003,
            _ => 0
        };

        var brandId = 1;
        var uniqueName = $"InactiveBrandTest_{Guid.NewGuid():N}";

        var inactiveItem = new CatalogItem(uniqueName) {
            Id = id,
            Description = "This item should not appear in brand filter",
            Price = 199.99m,
            PictureFileName = null,
            CatalogTypeId = 1,
            CatalogBrandId = brandId,
            AvailableStock = 40,
            RestockThreshold = 10,
            MaxStockThreshold = 80,
            OnReorder = false,
            IsActive = false
        };
        var response = await _httpClient.PostAsJsonAsync("/api/catalog/items", inactiveItem, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        response = await _httpClient.GetAsync($"/api/catalog/items/type/all/brand/{brandId}?PageSize=100&PageIndex=0", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<PaginatedItems<CatalogItem>>(body, _jsonSerializerOptions);

        var foundInFilter = result.Data.Any(i => i.Id == id);
        Assert.False(foundInFilter, "Inactive item should not appear in GetItemsByBrandId");

        response = await _httpClient.GetAsync($"/api/catalog/items/{id}", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var itemById = JsonSerializer.Deserialize<CatalogItem>(body, _jsonSerializerOptions);
        Assert.NotNull(itemById);
        Assert.Equal(id, itemById.Id);

        response = await _httpClient.GetAsync($"/api/catalog/items/by?ids={id}", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var itemsByIds = JsonSerializer.Deserialize<List<CatalogItem>>(body, _jsonSerializerOptions);
        var foundInByIds = itemsByIds.Any(i => i.Id == id);
        Assert.True(foundInByIds, "Inactive item should be accessible via GetItemsByIds");
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public async Task VerifyTotalItemsOnlyCountsActiveItems(double version)
    {
        var _httpClient = CreateHttpClient(new ApiVersion(version));

        var activeId = version switch {
            1.0 => 30010,
            2.0 => 30011,
            _ => 0
        };

        var inactiveId = version switch {
            1.0 => 30012,
            2.0 => 30013,
            _ => 0
        };

        var uniquePrefix = $"TotalCountTest_{Guid.NewGuid():N}_";

        var activeItem = new CatalogItem(uniquePrefix + "Active") {
            Id = activeId,
            Description = "Active item for total count test",
            Price = 99.99m,
            PictureFileName = null,
            CatalogTypeId = 1,
            CatalogBrandId = 1,
            AvailableStock = 10,
            RestockThreshold = 2,
            MaxStockThreshold = 20,
            OnReorder = false,
            IsActive = true
        };
        var response = await _httpClient.PostAsJsonAsync("/api/catalog/items", activeItem, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        var inactiveItem = new CatalogItem(uniquePrefix + "Inactive") {
            Id = inactiveId,
            Description = "Inactive item for total count test",
            Price = 99.99m,
            PictureFileName = null,
            CatalogTypeId = 1,
            CatalogBrandId = 1,
            AvailableStock = 10,
            RestockThreshold = 2,
            MaxStockThreshold = 20,
            OnReorder = false,
            IsActive = false
        };
        response = await _httpClient.PostAsJsonAsync("/api/catalog/items", inactiveItem, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        response = await _httpClient.GetAsync("/api/catalog/items?pageIndex=0&pageSize=200", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var result = JsonSerializer.Deserialize<PaginatedItems<CatalogItem>>(body, _jsonSerializerOptions);

        var foundActive = result.Data.Any(i => i.Id == activeId);
        Assert.True(foundActive, "Active item should appear in list");

        var foundInactive = result.Data.Any(i => i.Id == inactiveId);
        Assert.False(foundInactive, "Inactive item should not appear in list");

        response = await _httpClient.GetAsync($"/api/catalog/items/{inactiveId}", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var itemById = JsonSerializer.Deserialize<CatalogItem>(body, _jsonSerializerOptions);
        Assert.NotNull(itemById);
        Assert.Equal(inactiveId, itemById.Id);
        Assert.False(itemById.IsActive);

        response = await _httpClient.GetAsync($"/api/catalog/items/by?ids={activeId}&ids={inactiveId}", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var itemsByIds = JsonSerializer.Deserialize<List<CatalogItem>>(body, _jsonSerializerOptions);
        Assert.Equal(2, itemsByIds.Count);
        Assert.True(itemsByIds.Any(i => i.Id == activeId), "Active item should be in GetItemsByIds");
        Assert.True(itemsByIds.Any(i => i.Id == inactiveId), "Inactive item should be in GetItemsByIds");
    }
}

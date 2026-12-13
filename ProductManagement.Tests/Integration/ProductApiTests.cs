using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Moq;
using ProductManagement.Application.DTOs;
using ProductManagement.Application.Exceptions;
using ProductManagement.Application.Interfaces;
using ProductManagement.Infrastructure.Data;

namespace ProductManagement.Tests.Integration;

public sealed class ProductApiTests : IDisposable
{
    private const string Products = "/api/products";
    private readonly ProductApiFactory _factory = new();
    private readonly HttpClient _client;

    public ProductApiTests()
    {
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
    }

    public void Dispose() => _factory.Dispose();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Update_PreservesCurrentStock_WhenStockIsOmittedOrStale(bool includeStaleStock)
    {
        var original = await CreateProductAsync();
        using var sale = await _client.PutAsync($"{Products}/decrement-stock/{original.Id}/3", null);
        Assert.Equal(HttpStatusCode.OK, sale.StatusCode);

        var edit = new JsonObject
        {
            ["productNumber"] = original.ProductNumber,
            ["name"] = "Updated lens",
            ["category"] = original.Category,
            ["price"] = 25.50m
        };
        if (includeStaleStock)
            edit["stockAvailable"] = original.StockAvailable;

        using var response = await _client.PutAsJsonAsync($"{Products}/{original.Id}", edit);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<ProductResponse>();
        Assert.NotNull(updated);
        Assert.Equal(7, updated.StockAvailable);

        var products = await _client.GetFromJsonAsync<ProductResponse[]>(Products);
        Assert.NotNull(products);
        var saved = Assert.Single(products);
        Assert.Equal(original.Id, saved.Id);
        Assert.Equal("Updated lens", saved.Name);
        Assert.Equal(25.50m, saved.Price);
        Assert.Equal(7, saved.StockAvailable);
    }

    [Fact]
    public async Task GetAll_ReturnsEachProductsCurrentStock()
    {
        var first = await CreateProductAsync("ZX-01");
        var second = await CreateProductAsync("ZX-02");
        using var sale = await _client.PutAsync($"{Products}/decrement-stock/{first.Id}/3", null);
        using var restock = await _client.PutAsync($"{Products}/add-to-stock/{second.Id}/2", null);
        Assert.Equal(HttpStatusCode.OK, sale.StatusCode);
        Assert.Equal(HttpStatusCode.OK, restock.StatusCode);

        var products = await _client.GetFromJsonAsync<ProductResponse[]>(Products);
        Assert.NotNull(products);
        var stock = products.ToDictionary(p => p.Id, p => p.StockAvailable);
        Assert.Equal(2, stock.Count);
        Assert.Equal(7, stock[first.Id]);
        Assert.Equal(12, stock[second.Id]);
    }

    [Fact]
    public async Task Create_RejectsNegativeInitialStock()
    {
        using var response = await _client.PostAsJsonAsync(Products, NewProduct(-1));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_WhenIdsAreExhausted_ReturnsProblemWithoutDatabaseDetails()
    {
        var generator = new Mock<IProductIdGenerator>();
        generator.Setup(g => g.GenerateAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ProductIdExhaustedException(new Exception("database details")));
        using var host = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(
            services => services.AddSingleton(generator.Object)));
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        using var response = await client.PostAsJsonAsync(Products, NewProduct(1));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Product ID limit reached", body);
        Assert.DoesNotContain("database details", body);
    }

    [Fact]
    public async Task Create_RejectsDuplicateProductNumber()
    {
        var original = await CreateProductAsync();
        using var duplicate = await _client.PostAsJsonAsync(Products, NewProduct(2));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        await AssertStockAsync(original.Id, 10);
    }

    [Fact]
    public async Task Stock_CanBeDepletedAndReplenished()
    {
        var product = await CreateProductAsync();
        using var sale = await _client.PutAsync($"{Products}/decrement-stock/{product.Id}/10", null);
        Assert.Equal(HttpStatusCode.OK, sale.StatusCode);
        await AssertStockAsync(product.Id, 0);

        using var restock = await _client.PutAsync($"{Products}/add-to-stock/{product.Id}/5", null);
        Assert.Equal(HttpStatusCode.OK, restock.StatusCode);
        await AssertStockAsync(product.Id, 5);
    }

    [Theory]
    [InlineData("decrement-stock", -1, HttpStatusCode.BadRequest)]
    [InlineData("decrement-stock", 0, HttpStatusCode.BadRequest)]
    [InlineData("add-to-stock", -1, HttpStatusCode.BadRequest)]
    [InlineData("add-to-stock", 0, HttpStatusCode.BadRequest)]
    [InlineData("decrement-stock", 11, HttpStatusCode.Conflict)]
    [InlineData("add-to-stock", int.MaxValue, HttpStatusCode.Conflict)]
    public async Task RejectedStockChange_LeavesStockUnchanged(
        string operation, int quantity, HttpStatusCode expected)
    {
        var product = await CreateProductAsync();
        using var response = await _client.PutAsync($"{Products}/{operation}/{product.Id}/{quantity}", null);
        Assert.Equal(expected, response.StatusCode);
        await AssertStockAsync(product.Id, 10);
    }

    [Theory]
    [InlineData(99_999)]
    [InlineData(1_000_000)]
    public async Task GetById_RejectsIdsOutsideSixDigitRange(int id)
    {
        using var response = await _client.GetAsync($"{Products}/{id}");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Delete_RemovesProductAndSubsequentRequestsReturnNotFound()
    {
        var product = await CreateProductAsync();
        var url = $"{Products}/{product.Id}";
        using var deleted = await _client.DeleteAsync(url);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        using var lookup = await _client.GetAsync(url);
        Assert.Equal(HttpStatusCode.NotFound, lookup.StatusCode);
        using var restock = await _client.PutAsync($"{Products}/add-to-stock/{product.Id}/1", null);
        Assert.Equal(HttpStatusCode.NotFound, restock.StatusCode);
    }

    private static ProductCreateRequest NewProduct(int stock, string number = "ZX-01") => new()
    {
        ProductNumber = number,
        Name = "Optical lens",
        Category = "Optics",
        Price = 15.20m,
        StockAvailable = stock
    };

    private async Task<ProductResponse> CreateProductAsync(string number = "ZX-01")
    {
        using var response = await _client.PostAsJsonAsync(Products, NewProduct(10, number));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var product = await response.Content.ReadFromJsonAsync<ProductResponse>();
        Assert.NotNull(product);
        Assert.InRange(product.Id, 100_000, 999_999);
        Assert.Equal(10, product.StockAvailable);
        return product;
    }

    private async Task AssertStockAsync(int id, int expected)
    {
        var product = await _client.GetFromJsonAsync<ProductResponse>($"{Products}/{id}");
        Assert.NotNull(product);
        Assert.Equal(expected, product.StockAvailable);
    }
}

internal sealed class ProductApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<ApplicationDbContext>();
            services.RemoveAll<IProductIdGenerator>();
            services.AddSingleton<IProductIdGenerator, TestProductIdGenerator>();
            services.AddSingleton(_ => CreateDatabase());
            services.AddDbContext<ApplicationDbContext>((provider, options) =>
                options.UseSqlite(provider.GetRequiredService<SqliteConnection>()));
        });
    }

    // Keep one connection open per test. SQLite lacks SQL Server sequences and rowversion.
    private static SqliteConnection CreateDatabase()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Products (
                Id INTEGER PRIMARY KEY, ProductNumber TEXT UNIQUE NOT NULL, Name TEXT NOT NULL,
                Description TEXT, Price TEXT NOT NULL, StockAvailable INTEGER NOT NULL CHECK (StockAvailable >= 0),
                Category TEXT NOT NULL, CreatedAtUtc TEXT NOT NULL, UpdatedAtUtc TEXT,
                RowVersion BLOB NOT NULL DEFAULT (randomblob(8))
            );
            CREATE TRIGGER RefreshRowVersion AFTER UPDATE OF Name, StockAvailable ON Products
            BEGIN
                UPDATE Products SET RowVersion = randomblob(8) WHERE Id = NEW.Id;
            END;
            """;
        command.ExecuteNonQuery();
        return connection;
    }

    private sealed class TestProductIdGenerator : IProductIdGenerator
    {
        private int _lastId = 99_999;

        public Task<int> GenerateAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(Interlocked.Increment(ref _lastId));
    }
}

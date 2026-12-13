using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ProductManagement.Application.DTOs;
using ProductManagement.Infrastructure.Data;

namespace ProductManagement.Tests.Integration;

public sealed class SqlServerConcurrencyTests
{
    private const string ConnectionVariable = "PRODUCT_TEST_SQLSERVER";
    private const string Products = "/api/products";

    [SqlServerFact]
    public Task ParallelCreatesAcrossHosts_ReturnDistinctSixDigitIds() =>
        WithHostsAsync(async (first, second, _) =>
        {
            var ids = await Task.WhenAll(Enumerable.Range(1, 20).Select(i =>
                CreateAsync(i % 2 == 0 ? first : second, $"LENS-{i}")));

            Assert.All(ids, id => Assert.InRange(id, 100_000, 999_999));
            Assert.Equal(ids.Length, ids.Distinct().Count());
        });

    [SqlServerFact]
    public Task CompetingCreates_WithSameProductNumber_CreateOnlyOneProduct() =>
        WithHostsAsync(async (first, second, _) =>
        {
            var statuses = await Task.WhenAll(
                StatusAsync(first.PostAsJsonAsync(Products, Product("SAME-1"))),
                StatusAsync(second.PostAsJsonAsync(Products, Product("SAME-1"))));

            Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }, statuses.Order());
            var saved = await first.GetFromJsonAsync<ProductResponse[]>(Products);
            Assert.NotNull(saved);
            Assert.Equal("SAME-1", Assert.Single(saved).ProductNumber);
        });

    [SqlServerFact]
    public Task CompetingDecrements_OfFourFromFive_LeaveOneInStock() =>
        WithHostsAsync(async (first, second, _) =>
        {
            var id = await CreateAsync(first, "STOCK-1");
            var path = $"{Products}/decrement-stock/{id}/4";
            var statuses = await Task.WhenAll(
                StatusAsync(first.PutAsync(path, null)),
                StatusAsync(second.PutAsync(path, null)));

            Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }, statuses.Order());
            var saved = await second.GetFromJsonAsync<ProductResponse>($"{Products}/{id}");
            Assert.NotNull(saved);
            Assert.Equal(1, saved.StockAvailable);
        });

    [SqlServerFact]
    public Task LastId_IsIssuedOnce_ThenOtherHostReturnsServiceUnavailable() =>
        WithHostsAsync(async (first, second, db) =>
        {
            await db.Database.ExecuteSqlRawAsync("ALTER SEQUENCE dbo.ProductIdSequence RESTART WITH 999999;");
            Assert.Equal(999_999, await CreateAsync(first, "LAST-1"));

            using var response = await second.PostAsJsonAsync(Products, Product("OVER-1"));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal(999_999, await db.Products.Select(p => p.Id).SingleAsync());
        });

    private static ProductCreateRequest Product(string number) => new()
    {
        ProductNumber = number,
        Name = "Optical Lens",
        Category = "Optics",
        Price = 125,
        StockAvailable = 5
    };

    private static async Task<int> CreateAsync(HttpClient client, string number)
    {
        using var response = await client.PostAsJsonAsync(Products, Product(number));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var product = await response.Content.ReadFromJsonAsync<ProductResponse>();
        Assert.NotNull(product);
        Assert.Equal(number, product.ProductNumber);
        return product.Id;
    }

    private static async Task<HttpStatusCode> StatusAsync(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        return response.StatusCode;
    }

    private static async Task WithHostsAsync(Func<HttpClient, HttpClient, ApplicationDbContext, Task> test)
    {
        var server = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(ConnectionVariable))
        {
            InitialCatalog = "master",
            Pooling = false
        };
        server.Remove("AttachDbFilename");
        if (string.IsNullOrWhiteSpace(server.DataSource))
            throw new InvalidOperationException($"{ConnectionVariable} must specify a SQL Server.");

        var master = server.ConnectionString;
        var database = $"ProductTests_{Guid.NewGuid():N}";
        // Enter the cleanup scope only after CREATE succeeds, so a collision can never drop an existing DB.
        await ExecuteOnMasterAsync(master, $"CREATE DATABASE [{database}];");
        try
        {
            server.InitialCatalog = database;
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(server.ConnectionString).Options;
            await using var db = new ApplicationDbContext(options);
            await db.Database.MigrateAsync();

            await using var firstHost = new ApiHost(options);
            await using var secondHost = new ApiHost(options);
            var settings = new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") };
            using var first = firstHost.CreateClient(settings);
            using var second = secondHost.CreateClient(settings);
            await test(first, second, db);
        }
        finally
        {
            // Close any lingering sessions after a failed request before dropping this test database.
            await ExecuteOnMasterAsync(master, $"""
                ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{database}];
                """);
        }
    }

    private static async Task ExecuteOnMasterAsync(string connectionString, string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private sealed class ApiHost(DbContextOptions<ApplicationDbContext> options) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureLogging(logging => logging.ClearProviders());
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
                services.AddSingleton(options);
            });
        }
    }

    private sealed class SqlServerFactAttribute : FactAttribute
    {
        public SqlServerFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
                Skip = $"Set {ConnectionVariable} to run this SQL Server integration test.";
        }
    }
}

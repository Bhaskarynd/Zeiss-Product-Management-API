using Moq;
using ProductManagement.Application.DTOs;
using ProductManagement.Application.Exceptions;
using ProductManagement.Application.Interfaces;
using ProductManagement.Application.Services;
using ProductManagement.Domain.Entities;

namespace ProductManagement.Tests.Services;

public class ProductServiceTests
{
    private readonly Mock<IProductRepository> _repository = new();
    private readonly Mock<IProductIdGenerator> _idGenerator = new();
    private readonly ProductService _service;

    public ProductServiceTests()
    {
        _service = new ProductService(_repository.Object, _idGenerator.Object);
    }

    [Fact]
    public async Task CreateAsync_ShouldCreateProductWithGeneratedId()
    {
        // Arrange
        var request = new ProductCreateRequest
        {
            ProductNumber = "ZEISS-1001",
            Name = "Optical Lens",
            Price = 1500,
            StockAvailable = 100,
            Category = "Optics"
        };

        _repository
            .Setup(r => r.ProductNumberExistsAsync(
                request.ProductNumber, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _idGenerator
            .Setup(g => g.GenerateAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(100000);

        Product? savedProduct = null;

        _repository
            .Setup(r => r.AddAsync(It.IsAny<Product>(), It.IsAny<CancellationToken>()))
            .Callback<Product, CancellationToken>((p, _) => savedProduct = p)
            .Returns(Task.CompletedTask);

        // Act
        var result = await _service.CreateAsync(request, CancellationToken.None);

        // Assert
        Assert.Equal(100000, result.Id);
        Assert.Equal("ZEISS-1001", result.ProductNumber);
        Assert.Equal(100, result.StockAvailable);
        Assert.NotNull(savedProduct);
    }

    [Fact]
    public async Task CreateAsync_ShouldRejectDuplicateProductNumber()
    {
        // Arrange
        var request = new ProductCreateRequest
        {
            ProductNumber = "ZEISS-1001",
            Name = "Optical Lens",
            Price = 1500,
            StockAvailable = 100,
            Category = "Optics"
        };

        _repository
            .Setup(r => r.ProductNumberExistsAsync(
                request.ProductNumber, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var exception = await Assert.ThrowsAsync<ConflictException>(
            () => _service.CreateAsync(request, CancellationToken.None));

        // Assert
        Assert.Contains("already exists", exception.Message);
        _idGenerator.Verify(
            g => g.GenerateAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetByIdAsync_ShouldThrowWhenProductDoesNotExist()
    {
        _repository
            .Setup(r => r.GetByIdAsync(100000, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Product?)null);

        await Assert.ThrowsAsync<NotFoundException>(
            () => _service.GetByIdAsync(100000, CancellationToken.None));
    }

    [Fact]
    public async Task UpdateAsync_ShouldPreserveStockAndExcludeCurrentProductFromDuplicateCheck()
    {
        var product = new Product { Id = 100000, ProductNumber = "ZX-01", StockAvailable = 7 };
        _repository.Setup(r => r.GetByIdAsync(product.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(product);
        var request = new ProductUpdateRequest
        {
            ProductNumber = product.ProductNumber,
            Name = "Updated lens",
            Price = 25.50m,
            Category = "Optics"
        };

        var updated = await _service.UpdateAsync(product.Id, request, CancellationToken.None);

        Assert.Equal(7, updated.StockAvailable);
        Assert.Equal(request.Name, updated.Name);
        _repository.Verify(r => r.ProductNumberExistsAsync(
            "ZX-01", 100000, It.IsAny<CancellationToken>()), Times.Once);
        _repository.Verify(r => r.UpdateAsync(
            It.Is<Product>(p => p.Id == 100000 && p.StockAvailable == 7),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_ShouldReportMissingProductWhenNoRowIsRemoved()
    {
        _repository.Setup(r => r.DeleteAsync(100000, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        await Assert.ThrowsAsync<NotFoundException>(
            () => _service.DeleteAsync(100000, CancellationToken.None));
    }

    [Fact]
    public async Task DecrementStockAsync_ShouldThrowConflictWhenStockIsInsufficient()
    {
        _repository
            .Setup(r => r.DecrementStockAsync(
                100000, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _repository
            .Setup(r => r.ExistsAsync(100000, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await Assert.ThrowsAsync<ConflictException>(
            () => _service.DecrementStockAsync(100000, 10, CancellationToken.None));
    }

    [Fact]
    public async Task DecrementStockAsync_ShouldRejectZeroQuantity()
    {
        await Assert.ThrowsAsync<ValidationException>(
            () => _service.DecrementStockAsync(100000, 0, CancellationToken.None));
    }

    [Fact]
    public async Task AddStockAsync_ShouldCallRepositoryForValidQuantity()
    {
        _repository
            .Setup(r => r.AddStockAsync(
                100000, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await _service.AddStockAsync(100000, 5, CancellationToken.None);

        _repository.Verify(
            r => r.AddStockAsync(100000, 5, It.IsAny<CancellationToken>()),
            Times.Once);
    }
}

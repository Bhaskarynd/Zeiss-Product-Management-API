using ProductManagement.Application.DTOs;
using ProductManagement.Application.Exceptions;
using ProductManagement.Application.Interfaces;
using ProductManagement.Domain.Entities;

namespace ProductManagement.Application.Services;

public sealed class ProductService : IProductService
{
    private readonly IProductRepository _repository;
    private readonly IProductIdGenerator _idGenerator;

    public ProductService(IProductRepository repository, IProductIdGenerator idGenerator)
    {
        _repository = repository;
        _idGenerator = idGenerator;
    }

    public async Task<ProductResponse> CreateAsync(
        ProductCreateRequest request,
        CancellationToken cancellationToken)
    {
        ValidateProductNumber(request.ProductNumber);

        if (await _repository.ProductNumberExistsAsync(
                request.ProductNumber.Trim(), null, cancellationToken))
        {
            throw new ConflictException(
                $"Product number '{request.ProductNumber}' already exists.");
        }

        var product = new Product
        {
            Id = await _idGenerator.GenerateAsync(cancellationToken),
            ProductNumber = request.ProductNumber.Trim(),
            Name = request.Name.Trim(),
            Description = request.Description?.Trim(),
            Price = request.Price,
            StockAvailable = request.StockAvailable,
            Category = request.Category.Trim(),
            CreatedAtUtc = DateTime.UtcNow
        };

        await _repository.AddAsync(product, cancellationToken);

        return Map(product);
    }

    public async Task<IReadOnlyList<ProductResponse>> GetAllAsync(
        CancellationToken cancellationToken)
    {
        var products = await _repository.GetAllAsync(cancellationToken);
        return products.Select(Map).ToList();
    }

    public async Task<ProductResponse> GetByIdAsync(
        int id,
        CancellationToken cancellationToken)
    {
        ValidateId(id);

        var product = await _repository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException($"Product with ID {id} was not found.");

        return Map(product);
    }

    public async Task<ProductResponse> UpdateAsync(
        int id,
        ProductUpdateRequest request,
        CancellationToken cancellationToken)
    {
        ValidateId(id);
        ValidateProductNumber(request.ProductNumber);

        var product = await _repository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException($"Product with ID {id} was not found.");

        if (await _repository.ProductNumberExistsAsync(
                request.ProductNumber.Trim(), id, cancellationToken))
        {
            throw new ConflictException(
                $"Product number '{request.ProductNumber}' already exists.");
        }

        product.ProductNumber = request.ProductNumber.Trim();
        product.Name = request.Name.Trim();
        product.Description = request.Description?.Trim();
        product.Price = request.Price;
        product.StockAvailable = request.StockAvailable;
        product.Category = request.Category.Trim();
        product.UpdatedAtUtc = DateTime.UtcNow;

        await _repository.UpdateAsync(product, cancellationToken);

        return Map(product);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        ValidateId(id);

        var deleted = await _repository.DeleteAsync(id, cancellationToken);
        if (!deleted)
        {
            throw new NotFoundException($"Product with ID {id} was not found.");
        }
    }

    public async Task DecrementStockAsync(
        int id,
        int quantity,
        CancellationToken cancellationToken)
    {
        ValidateId(id);
        ValidateQuantity(quantity);

        var updated = await _repository.DecrementStockAsync(id, quantity, cancellationToken);
        if (updated)
            return;

        if (!await _repository.ExistsAsync(id, cancellationToken))
            throw new NotFoundException($"Product with ID {id} was not found.");

        throw new ConflictException("Insufficient stock available.");
    }

    public async Task AddStockAsync(
        int id,
        int quantity,
        CancellationToken cancellationToken)
    {
        ValidateId(id);
        ValidateQuantity(quantity);

        var updated = await _repository.AddStockAsync(id, quantity, cancellationToken);
        if (updated)
            return;

        if (!await _repository.ExistsAsync(id, cancellationToken))
            throw new NotFoundException($"Product with ID {id} was not found.");

        throw new ConflictException("The requested stock addition exceeds the supported stock limit.");
    }

    private static void ValidateId(int id)
    {
        if (id is < 100000 or > 999999)
            throw new ValidationException("Product ID must be a six-digit number.");
    }

    private static void ValidateQuantity(int quantity)
    {
        if (quantity <= 0)
            throw new ValidationException("Quantity must be greater than zero.");
    }

    private static void ValidateProductNumber(string productNumber)
    {
        if (string.IsNullOrWhiteSpace(productNumber))
            throw new ValidationException("Product number is required.");
    }

    private static ProductResponse Map(Product product) => new()
    {
        Id = product.Id,
        ProductNumber = product.ProductNumber,
        Name = product.Name,
        Description = product.Description,
        Price = product.Price,
        StockAvailable = product.StockAvailable,
        Category = product.Category,
        CreatedAtUtc = product.CreatedAtUtc,
        UpdatedAtUtc = product.UpdatedAtUtc
    };
}

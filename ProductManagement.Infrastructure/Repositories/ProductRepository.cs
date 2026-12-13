using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ProductManagement.Application.Exceptions;
using ProductManagement.Application.Interfaces;
using ProductManagement.Domain.Entities;
using ProductManagement.Infrastructure.Data;

namespace ProductManagement.Infrastructure.Repositories;

public sealed class ProductRepository : IProductRepository
{
    private readonly ApplicationDbContext _dbContext;

    public ProductRepository(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(Product product, CancellationToken cancellationToken)
    {
        _dbContext.Products.Add(product);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            throw new ConflictException(
                $"Product number '{product.ProductNumber}' already exists.");
        }
    }

    public async Task<Product?> GetByIdAsync(int id, CancellationToken cancellationToken)
    {
        return await _dbContext.Products
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<Product>> GetAllAsync(CancellationToken cancellationToken)
    {
        return await _dbContext.Products
            .AsNoTracking()
            .OrderBy(p => p.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<bool> ProductNumberExistsAsync(
        string productNumber,
        int? excludingId,
        CancellationToken cancellationToken)
    {
        return _dbContext.Products.AnyAsync(
            p => p.ProductNumber == productNumber
                 && (!excludingId.HasValue || p.Id != excludingId.Value),
            cancellationToken);
    }

    public async Task UpdateAsync(Product product, CancellationToken cancellationToken)
    {
        // Only these fields belong to a details edit. Stock changes use separate atomic updates.
        var entry = _dbContext.Products.Attach(product);
        entry.Property(p => p.ProductNumber).IsModified = true;
        entry.Property(p => p.Name).IsModified = true;
        entry.Property(p => p.Description).IsModified = true;
        entry.Property(p => p.Price).IsModified = true;
        entry.Property(p => p.Category).IsModified = true;
        entry.Property(p => p.UpdatedAtUtc).IsModified = true;

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException(
                "This product was modified by another request. Retrieve it and try again.");
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            throw new ConflictException(
                $"Product number '{product.ProductNumber}' already exists.");
        }
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var affected = await _dbContext.Products
            .Where(p => p.Id == id)
            .ExecuteDeleteAsync(cancellationToken);

        return affected > 0;
    }

    public async Task<bool> DecrementStockAsync(
        int id,
        int quantity,
        CancellationToken cancellationToken)
    {
        // One atomic SQL UPDATE prevents two buyers from taking the stock below zero.
        var affected = await _dbContext.Products
            .Where(p => p.Id == id && p.StockAvailable >= quantity)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    p => p.StockAvailable,
                    p => p.StockAvailable - quantity),
                cancellationToken);

        return affected > 0;
    }

    public async Task<bool> AddStockAsync(
        int id,
        int quantity,
        CancellationToken cancellationToken)
    {
        // Guard against integer overflow before adding stock.
        var maximumCurrentStock = int.MaxValue - quantity;

        var affected = await _dbContext.Products
            .Where(p => p.Id == id && p.StockAvailable <= maximumCurrentStock)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    p => p.StockAvailable,
                    p => p.StockAvailable + quantity),
                cancellationToken);

        return affected > 0;
    }

    public Task<bool> ExistsAsync(int id, CancellationToken cancellationToken)
    {
        return _dbContext.Products.AnyAsync(p => p.Id == id, cancellationToken);
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException exception)
    {
        return exception.InnerException is SqlException sqlException
            && (sqlException.Number == 2601 || sqlException.Number == 2627);
    }
}

using ProductManagement.Application.DTOs;

namespace ProductManagement.Application.Interfaces;

public interface IProductService
{
    Task<ProductResponse> CreateAsync(ProductCreateRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProductResponse>> GetAllAsync(CancellationToken cancellationToken);
    Task<ProductResponse> GetByIdAsync(int id, CancellationToken cancellationToken);
    Task<ProductResponse> UpdateAsync(int id, ProductUpdateRequest request, CancellationToken cancellationToken);
    Task DeleteAsync(int id, CancellationToken cancellationToken);
    Task DecrementStockAsync(int id, int quantity, CancellationToken cancellationToken);
    Task AddStockAsync(int id, int quantity, CancellationToken cancellationToken);
}

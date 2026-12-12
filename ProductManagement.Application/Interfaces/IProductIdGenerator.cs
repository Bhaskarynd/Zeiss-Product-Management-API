namespace ProductManagement.Application.Interfaces;

public interface IProductIdGenerator
{
    Task<int> GenerateAsync(CancellationToken cancellationToken = default);
}

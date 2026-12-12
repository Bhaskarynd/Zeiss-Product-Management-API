namespace ProductManagement.Application.DTOs;

public sealed class ProductResponse
{
    public int Id { get; init; }
    public string ProductNumber { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public decimal Price { get; init; }
    public int StockAvailable { get; init; }
    public string Category { get; init; } = string.Empty;
    public DateTime CreatedAtUtc { get; init; }
    public DateTime? UpdatedAtUtc { get; init; }
}

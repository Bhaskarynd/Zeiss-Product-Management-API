namespace ProductManagement.Domain.Entities;

public class Product
{
    public int Id { get; set; }

    public string ProductNumber { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public decimal Price { get; set; }

    public int StockAvailable { get; set; }

    public string Category { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime? UpdatedAtUtc { get; set; }

    // SQL Server rowversion. EF Core uses this as an optimistic concurrency token.
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}

using System.ComponentModel.DataAnnotations;

namespace ProductManagement.Application.DTOs;

public sealed class ProductCreateRequest
{
    [Required]
    [StringLength(50, MinimumLength = 2)]
    public string ProductNumber { get; init; } = string.Empty;

    [Required]
    [StringLength(150, MinimumLength = 2)]
    public string Name { get; init; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; init; }

    [Range(typeof(decimal), "0.01", "9999999999999999.99")]
    public decimal Price { get; init; }

    [Range(0, int.MaxValue)]
    public int StockAvailable { get; init; }

    [Required]
    [StringLength(100, MinimumLength = 2)]
    public string Category { get; init; } = string.Empty;
}

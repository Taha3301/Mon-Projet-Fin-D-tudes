using System.ComponentModel.DataAnnotations;

public class ProductCharacteristicDto
{
    [Required]
    [MaxLength(50)]
    public required string Key { get; set; }
    
    [Required]
    [MaxLength(100)]
    public required string Value { get; set; }
}

public class ProductCreateDto
{
    [Required]
    public required string Name { get; set; }

    public string? Description { get; set; }

    [Required]
    [Range(0.01, double.MaxValue, ErrorMessage = "Price must be greater than 0")]
    public required decimal Price { get; set; }

    public decimal? Discount { get; set; }

    [Required]
    [Range(0, int.MaxValue, ErrorMessage = "Stock quantity must be non-negative")]
    public required int StockQuantity { get; set; }

    [Required]
    public required int CategoryId { get; set; }

    public List<IFormFile>? Images { get; set; }

    // Additional characteristics (dynamic key-value pairs)
    public List<ProductCharacteristicDto>? Characteristics { get; set; }

    // New attributes
    [Required]
    [MaxLength(50)]
    public required string Marque { get; set; } // Brand of the product

    [MaxLength(20)]
    public string? Taille { get; set; } // Size of the product

    [Range(0, double.MaxValue, ErrorMessage = "Weight must be non-negative")]
    public double? Poids { get; set; } // Weight of the product in kilograms

    [MaxLength(100)]
    public string? Reference { get; set; } // Reference code for the product (optional, will be generated if null)

    [Range(0, 100, ErrorMessage = "VAT rate must be between 0 and 100")]
    public decimal VatRate { get; set; } = 19; // Default VAT rate of 19%

    [Range(0, double.MaxValue, ErrorMessage = "Shipping cost must be non-negative")]
    public decimal ShippingCost { get; set; } = 7; // Default shipping cost of 7 DT

    public bool FreeShipping { get; set; } = false; // Whether shipping is free for this product
}

public class ProductUpdateDto : ProductCreateDto
{
    public string[]? ExistingImageUrls { get; set; }
}

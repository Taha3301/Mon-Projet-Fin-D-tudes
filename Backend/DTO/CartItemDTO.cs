using System.ComponentModel.DataAnnotations;

public class CartItemDTO
{
    public Guid CartItemId { get; set; }

    [Required(ErrorMessage = "CartId is required.")]
    public Guid CartId { get; set; }

    [Required(ErrorMessage = "ProductId is required.")]
    public Guid ProductId { get; set; }

    public string ProductName { get; set; }
    
    public string ImageUrl { get; set; }

    [Required]
    [Range(1, int.MaxValue, ErrorMessage = "Quantity must be at least 1.")]
    public int Quantity { get; set; }

    [Required]
    [Range(0.01, double.MaxValue, ErrorMessage = "UnitPrice must be a positive value.")]
    public decimal UnitPrice { get; set; }
}

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PfeNexusApi.Models
{
    public class Product
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [MaxLength(100)]
        public string Name { get; set; }

        public string Description { get; set; }

        [Required]
        public decimal Price { get; set; }

        [Required]
        public int StockQuantity { get; set; }

        public decimal? Discount { get; set; }

        public string[] ImageUrls { get; set; } = new string[0]; // ✅ Store images as a flat array of URLs

        [Required]
        public Guid EntrepriseId { get; set; }

        [ForeignKey("EntrepriseId")]
        public Entreprise Entreprise { get; set; } // ✅ Fixed missing relationship

        [Required]
        public int CategoryId { get; set; }

        [ForeignKey("CategoryId")]
        public Category Category { get; set; } // ✅ Fixed missing relationship

        [Required]
        [MaxLength(50)]
        public string SKU { get; set; } // ✅ Fixed missing SKU

        public string Slug { get; set; } // ✅ SEO-friendly URL

        public ICollection<WishlistItem> WishlistItems { get; set; } = new List<WishlistItem>(); // ✅ Wishlist Relationship
        public ICollection<Review> Reviews { get; set; }
        
        // Collection of product characteristics
        public ICollection<ProductCharacteristic> Characteristics { get; set; } = new List<ProductCharacteristic>();

        // New properties
        [Required]
        [MaxLength(50)]
        public string Marque { get; set; } // Brand of the product

        [MaxLength(20)]
        public string Taille { get; set; } // Size of the product

        [Range(0, double.MaxValue)]
        public double Poids { get; set; } // Weight of the product in kilograms

        [MaxLength(100)]
        public string Reference { get; set; } // Reference code for the product
        
        // Commission rate for the product (percentage as decimal, e.g., 0.20 for 20%)
        // Nullable to allow fallback to the entreprise's default commission rate
        [Column(TypeName = "decimal(5,4)")]
        public decimal? CommissionRate { get; set; }
        
        // Creation timestamp
        public DateTime CreatedAt { get; set; } = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc);

        // VAT and Shipping properties
        [Required]
        [Range(0, 100)]
        public decimal VatRate { get; set; } = 19; // Default VAT rate of 19%

        [Required]
        [Range(0, double.MaxValue)]
        public decimal ShippingCost { get; set; } = 7; // Default shipping cost of 7 DT

        [Required]
        public bool FreeShipping { get; set; } = false; // Whether shipping is free for this product
    }
}

using System;
using System.Collections.Generic;
using PfeNexusApi.Models;

namespace PfeNexusApi.DTO
{
    public class DevisDTO
    {
        public Guid DevisId { get; set; }
        
        public string DevisCode { get; set; }
        
        public DateTime GeneratedAt { get; set; }
        
        public DateTime? ValidUntil { get; set; }
        
        public string Status { get; set; }
        
        public string PdfPath { get; set; }
        
        public decimal SubtotalAmount { get; set; } // Subtotal before VAT and shipping
        
        public decimal VatAmount { get; set; } // VAT amount
        
        public decimal ShippingAmount { get; set; } // Shipping cost
        
        public decimal TotalAmount { get; set; } // Final total (subtotal + VAT + shipping)
        
        public string RejectReason { get; set; }
        
        public Guid ClientId { get; set; }
        
        public string ClientName { get; set; }
        
        public string ClientEmail { get; set; }
        
        public Guid EntrepriseId { get; set; }
        
        public string EntrepriseName { get; set; }
        
        public string EntrepriseRib { get; set; }
        
        public List<DevisItemDTO> Items { get; set; }
    }
    
    public class DevisItemDTO
    {
        public Guid DevisItemId { get; set; }
        
        public Guid ProductId { get; set; }
        
        public string ProductName { get; set; }
        
        public string ProductImageUrl { get; set; }
        
        public int Quantity { get; set; }
        
        public decimal UnitPrice { get; set; }
        
        public decimal TotalPrice { get; set; }
        
        public decimal VatRate { get; set; } // VAT rate for this item
        
        public decimal VatAmount { get; set; } // VAT amount for this item
        
        public decimal TotalPriceWithVat { get; set; } // Total price with VAT
        
        public bool FreeShipping { get; set; } // Whether shipping is free
        
        public decimal ShippingCost { get; set; } // Shipping cost if not free
    }
    
    public class DevisCreateDTO
    {
        public Guid ClientId { get; set; }
        
        public Guid EntrepriseId { get; set; }
        
        public List<DevisItemCreateDTO> Items { get; set; }
    }
    
    public class DevisItemCreateDTO
    {
        public Guid ProductId { get; set; }
        
        public int Quantity { get; set; }
    }
    
    public class DevisUpdateDTO
    {
        public string Status { get; set; }  // 👈 now a string
        public string RejectReason { get; set; }
    }

} 
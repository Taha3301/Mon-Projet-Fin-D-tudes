using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PfeNexusApi.Models
{
    public class DevisItem
    {
        [Key]
        public Guid DevisItemId { get; set; }
        
        public Guid DevisId { get; set; }
        
        [ForeignKey("DevisId")]
        public Devis Devis { get; set; }
        
        public Guid ProductId { get; set; }
        
        [ForeignKey("ProductId")]
        public Product Product { get; set; }
        
        public int Quantity { get; set; }
        
        [Column(TypeName = "decimal(18,2)")]
        public decimal UnitPrice { get; set; }
    }
} 
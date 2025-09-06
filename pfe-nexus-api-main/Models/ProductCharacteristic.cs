using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PfeNexusApi.Models
{
    public class ProductCharacteristic
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();
        
        [Required]
        public Guid ProductId { get; set; }
        
        [ForeignKey("ProductId")]
        public Product Product { get; set; }
        
        [Required]
        [MaxLength(50)]
        public string Key { get; set; }
        
        [Required]
        [MaxLength(100)]
        public string Value { get; set; }
    }
} 
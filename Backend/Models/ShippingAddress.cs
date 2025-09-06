using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PfeNexusApi.Models
{
    public class ShippingAddress
    {
        [Key]
        public Guid ShippingAddressId { get; set; }
        
        public Guid OrderId { get; set; }
        
        [Required]
        [MaxLength(100)]
        public string FullName { get; set; }
        
        [Required]
        [MaxLength(20)]
        public string Phone { get; set; }
        
        [Required]
        [MaxLength(100)]
        [EmailAddress]
        public string Email { get; set; }
        
        [Required]
        [MaxLength(200)]
        public string Address { get; set; }
        
        [Required]
        [MaxLength(100)]
        public string City { get; set; }
        
        [Required]
        [MaxLength(20)]
        public string PostalCode { get; set; }
        
        // Navigation property
        [ForeignKey("OrderId")]
        public Order Order { get; set; }
    }
} 
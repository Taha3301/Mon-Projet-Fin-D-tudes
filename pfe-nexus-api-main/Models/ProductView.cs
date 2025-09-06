using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PfeNexusApi.Models
{
    public class ProductView
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        public Guid ProductId { get; set; }

        [ForeignKey("ProductId")]
        public Product Product { get; set; }

        public Guid? UserId { get; set; }
        
        [ForeignKey("UserId")]
        public User User { get; set; }

        public string IPAddress { get; set; }
        
        public DateTime ViewedAt { get; set; } = DateTime.UtcNow;
    }
} 
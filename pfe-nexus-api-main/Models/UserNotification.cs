using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PfeNexusApi.Models
{
    public class UserNotification
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        public Guid UserId { get; set; }

        [ForeignKey("UserId")]
        public User User { get; set; }

        [Required]
        public string Type { get; set; } // e.g., "new_product", "price_change", etc.

        [Required]
        public string Message { get; set; }

        // Optional reference to related entities
        public Guid? EntrepriseId { get; set; }
        public Guid? ProductId { get; set; }

        [ForeignKey("EntrepriseId")]
        public Entreprise Entreprise { get; set; }

        [ForeignKey("ProductId")]
        public Product Product { get; set; }

        [Required]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [Required]
        public bool IsRead { get; set; } = false;
    }
}
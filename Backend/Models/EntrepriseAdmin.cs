using System;
using System.ComponentModel.DataAnnotations;

namespace PfeNexusApi.Models
{
    public class EntrepriseAdmin
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        public Guid UserId { get; set; }
        public User User { get; set; }
        public bool IsOwner { get; set; } = false; // ✅ Add this property
        public bool IsApproved { get; set; } = false; // Default: FALSE (Admins need approval)

        [Required]
        public Guid EntrepriseId { get; set; }
        public Entreprise Entreprise { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public bool CanManageProducts { get; set; } = false;  // Default: FALSE

    }
}

using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PfeNexusApi.Models
{
    public class EntrepriseFollower
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        public Guid UserId { get; set; }

        [ForeignKey("UserId")]
        public User User { get; set; }

        [Required]
        public Guid EntrepriseId { get; set; }

        [ForeignKey("EntrepriseId")]
        public Entreprise Entreprise { get; set; }

        public DateTime FollowedAt { get; set; } = DateTime.UtcNow;
    }
} 
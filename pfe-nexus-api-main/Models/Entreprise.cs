using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Collections.Generic;

namespace PfeNexusApi.Models
{
    public class Entreprise
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        public string Name { get; set; }

        [Required, EmailAddress]
        public string Email { get; set; }

        public string Phone { get; set; }
        public string Address { get; set; }

        [Required]
        public string TaxId { get; set; }

        [Required]
        public string Rib { get; set; }

        // Logo URL for the enterprise
        public string LogoUrl { get; set; } = "/default-enterprise-logo.png";

        [Column(TypeName = "decimal(5,4)")]
        public decimal DefaultCommissionRate { get; set; } = 0.20m;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;



        public virtual ICollection<Product> Products { get; set; }
        public virtual ICollection<EntrepriseAdmin> EntrepriseAdmins { get; set; }
        public virtual ICollection<EntrepriseFollower> Followers { get; set; } = new List<EntrepriseFollower>();

    }
}

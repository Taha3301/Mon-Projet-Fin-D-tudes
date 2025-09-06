using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PfeNexusApi.Models
{
    public class CommissionLog
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid FactureId { get; set; }
        
        [ForeignKey("FactureId")]
        public Facture Facture { get; set; }

        public Guid EntrepriseId { get; set; }
        
        [ForeignKey("EntrepriseId")]
        public Entreprise Entreprise { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        public bool IsPaid { get; set; } = false;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        
        public DateTime? PaidAt { get; set; } = null;
    }
} 
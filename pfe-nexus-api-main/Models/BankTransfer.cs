using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PfeNexusApi.Models
{
    public class BankTransfer
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        public Guid FactureId { get; set; }

        [MaxLength(50)]
        public string FactureCode { get; set; }

        [Required]
        public Guid ClientId { get; set; }

        [MaxLength(100)]
        public string ClientName { get; set; }

        [MaxLength(100)]
        public string ClientEmail { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        [MaxLength(100)]
        public string Reference { get; set; }

        public DateTime Date { get; set; } = DateTime.UtcNow;

        [MaxLength(20)]
        public string Status { get; set; } = "pending"; // pending, approved, rejected

        [Required]
        public Guid EntrepriseId { get; set; }

        [MaxLength(100)]
        public string EntrepriseName { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        [ForeignKey("FactureId")]
        public Facture Facture { get; set; }
    }
} 
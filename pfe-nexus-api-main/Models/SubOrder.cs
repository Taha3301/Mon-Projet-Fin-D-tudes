using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace PfeNexusApi.Models
{
    public class SubOrder
    {
        [Key]
        public Guid SubOrderId { get; set; }

        [Required]
        public Guid GlobalOrderId { get; set; }

        [Required]
        public Guid EntrepriseId { get; set; }

        public decimal TotalAmount { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("GlobalOrderId")]
        public Order GlobalOrder { get; set; }

        [ForeignKey("EntrepriseId")]
        public Entreprise Entreprise { get; set; }

        public ICollection<OrderItem> OrderItems { get; set; }
        public Facture Facture { get; set; }
    }
}

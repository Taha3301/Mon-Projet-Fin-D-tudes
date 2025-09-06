using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;

namespace PfeNexusApi.Models
{
    public class Facture
    {
        [Key]
        public Guid FactureId { get; set; }

        [Required]
        public Guid SubOrderId { get; set; }

        [MaxLength(100)]
        public string FactureCode { get; set; }

        /// <summary>
        /// Path to the PDF file, stored relative to wwwroot (e.g., "invoices/FACT-ABC-20240325-0001.pdf")
        /// </summary>
        public string? PdfPath { get; set; }

        public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Indicates whether the invoice has been paid
        /// We keep this for backward compatibility but prefer using PaymentStatus
        /// </summary>
        public bool IsPaid { get; set; } = false;

        /// <summary>
        /// The current payment status of the invoice
        /// </summary>
        [Column(TypeName = "int")]
        public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Pending;

        /// <summary>
        /// The current fulfillment status of the invoice
        /// </summary>
        [Column(TypeName = "int")]
        public FulfillmentStatus FulfillmentStatus { get; set; } = FulfillmentStatus.Pending;

        /// <summary>
        /// The date and time when the invoice was paid
        /// </summary>
        public DateTime? PaidAt { get; set; }

        /// <summary>
        /// The payment method used (e.g., "card", "paypal")
        /// </summary>
        [MaxLength(50)]
        public string? PaymentMethod { get; set; }

        /// <summary>
        /// The total amount of the invoice
        /// </summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal TotalAmount { get; set; }

        /// <summary>
        /// The VAT amount of the invoice
        /// </summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal VatAmount { get; set; }

        /// <summary>
        /// The shipping cost of the invoice
        /// </summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal ShippingCost { get; set; }

        /// <summary>
        /// The client who owns this invoice
        /// </summary>
        public Guid ClientId { get; set; }

        /// <summary>
        /// The ID of the Devis this invoice was created from (if applicable)
        /// </summary>
        public Guid? DevisId { get; set; }

        /// <summary>
        /// Indicates whether a bank transfer has been initiated for this invoice.
        /// When false, the invoice is in its initial state (not paid, no transfer created yet).
        /// When true, a bank transfer has been initiated and is awaiting approval.
        /// </summary>
        public bool HasBankTransferData { get; set; } = false;

        [ForeignKey("SubOrderId")]
        public SubOrder SubOrder { get; set; }
    }
}

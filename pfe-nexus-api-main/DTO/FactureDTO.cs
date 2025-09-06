using PfeNexusApi.Models;

namespace PfeNexusApi.DTO
{
    public class FactureDTO
    {
        public Guid FactureId { get; set; }
        public string FactureCode { get; set; }
        public DateTime GeneratedAt { get; set; }
        public Guid SubOrderId { get; set; }
        public string PdfPath { get; set; }
        
        // Added fields for enhanced invoice views
        public string ClientName { get; set; }
        public string EntrepriseName { get; set; }
        public string EntrepriseRib { get; set; }
        public decimal TotalAmount { get; set; }
        
        // Payment information
        public bool IsPaid { get; set; } = false; // Keeping for backward compatibility
        public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Pending;
        public string PaymentStatusDisplay { get; set; } = "Pending";
        public DateTime? PaidAt { get; set; }
        public string PaymentMethod { get; set; }
        
        // Fulfillment information
        public FulfillmentStatus FulfillmentStatus { get; set; } = FulfillmentStatus.Pending;
        public string FulfillmentStatusDisplay { get; set; } = "Pending";
        
        // Link to the Devis (if created from a quote)
        public Guid? DevisId { get; set; }
    }
}

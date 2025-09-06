using PfeNexusApi.Models;

namespace PfeNexusApi.DTO
{
    public class UpdateFulfillmentStatusDTO
    {
        /// <summary>
        /// The new fulfillment status to set for the invoice
        /// </summary>
        public FulfillmentStatus FulfillmentStatus { get; set; }
        
        /// <summary>
        /// Optional notes about the status update (e.g., tracking number, reason for cancellation)
        /// </summary>
        public string Notes { get; set; }
    }
}

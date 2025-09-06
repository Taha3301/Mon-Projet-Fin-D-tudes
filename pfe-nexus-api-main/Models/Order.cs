using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;
using System;

namespace PfeNexusApi.Models
{
    public enum OrderStatus
    {
        // Only delivery statuses - not payment statuses
        Pending = 1,
        Processing = 2,
        Shipped = 3,
        Delivered = 4,
        Canceled = 5,
        
        // Keep this temporarily to handle existing data in the database
        // It will be migrated to a combination of Pending + IsPaid=false
        [Obsolete("Use combination of Pending status and IsPaid=false instead")]
        PendingPayment = 6
    }
    public class Order
    {
        public Guid OrderId { get; set; }
        public Guid UserId { get; set; }
        public decimal TotalAmount { get; set; }

        [Column(TypeName = "text")] // ✅ Ensures database stores it as text
        public OrderStatus Status { get; set; } = OrderStatus.Pending; // Default to Pending for delivery status

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Indicates whether the order has been paid - this is the primary payment status indicator
        /// Completely separate from the delivery Status field
        /// </summary>
        public bool IsPaid { get; set; } = false;

        /// <summary>
        /// The date and time when the order was paid
        /// </summary>
        public DateTime? PaidAt { get; set; }

        /// <summary>
        /// The payment method used (e.g., "card", "paypal")
        /// </summary>
        [MaxLength(50)]
        public string? PaymentMethod { get; set; }

        public User User { get; set; }
        public List<OrderItem> OrderItems { get; set; }
        public ICollection<SubOrder> SubOrders { get; set; } // ✅ Add this now
        
        // Navigation property for shipping address
        public ShippingAddress ShippingAddress { get; set; }
    }
}

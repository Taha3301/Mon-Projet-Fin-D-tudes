using PfeNexusApi.Models;

namespace PfeNexusApi.DTO
{
    public class OrderDTO
    {
        public Guid OrderId { get; set; }
        public Guid UserId { get; set; }
        public decimal TotalAmount { get; set; }
        
        /// <summary>
        /// Order delivery status (pending, processing, shipped, delivered, canceled)
        /// This is separate from payment status
        /// </summary>
        public OrderStatus? Status { get; set; } = OrderStatus.Pending;
        
        public DateTime CreatedAt { get; set; }
        
        /// <summary>
        /// Indicates whether the order has been paid
        /// This is the primary payment status indicator (true/false)
        /// </summary>
        public bool? IsPaid { get; set; }
        
        /// <summary>
        /// The date and time when the order was paid
        /// </summary>
        public DateTime? PaidAt { get; set; }
        
        /// <summary>
        /// The payment method used (e.g., "card", "paypal")
        /// </summary>
        public string PaymentMethod { get; set; }
        
        // Add shipping address information
        public ShippingAddressDTO ShippingAddress { get; set; }
    }
    
    public class OrderCreateDTO
    {
        public Guid UserId { get; set; }
        
        // Add shipping address information
        public ShippingAddressDTO ShippingAddress { get; set; }
        
        // Add payment method
        public string PaymentMethod { get; set; }
    }
    
    public class ShippingAddressDTO
    {
        public string FullName { get; set; }
        public string Phone { get; set; }
        public string Email { get; set; }
        public string Address { get; set; }
        public string City { get; set; }
        public string PostalCode { get; set; }
    }
}

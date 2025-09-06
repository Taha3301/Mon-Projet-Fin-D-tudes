using System.ComponentModel.DataAnnotations.Schema;

namespace PfeNexusApi.Models
{
    public class OrderItem
    {
        public Guid OrderItemId { get; set; }
        public Guid OrderId { get; set; }
        public Guid ProductId { get; set; }
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        
        /// <summary>
        /// The original price of the product before any discounts
        /// </summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal OriginalPrice { get; set; }
        
        /// <summary>
        /// The discount percentage applied to this item
        /// </summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal? Discount { get; set; }


        public Order Order { get; set; }
        public Product Product { get; set; }

        public Guid? SubOrderId { get; set; }

        [ForeignKey("SubOrderId")]
        public SubOrder? SubOrder { get; set; }

    }
}

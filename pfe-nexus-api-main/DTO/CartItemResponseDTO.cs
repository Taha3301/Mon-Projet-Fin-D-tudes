namespace PfeNexusApi.DTO
{
    public class CartItemResponseDTO
    {
        public Guid CartItemId { get; set; }
        public Guid ProductId { get; set; }
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public string ProductName { get; set; } // optional: enhance the UX
    }
}

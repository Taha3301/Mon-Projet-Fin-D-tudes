namespace PfeNexusApi.DTO
{
    public class CartItemCreateDTO
    {
        public Guid ProductId { get; set; }
        public int Quantity { get; set; }
    }
}

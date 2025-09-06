using System.ComponentModel.DataAnnotations;

namespace PfeNexusApi.Models
{
    public class Cart
    {
        [Key]
        public Guid CartId { get; set; }
        public Guid UserId { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public User User { get; set; }
        public ICollection<CartItem> CartItems { get; set; } = new List<CartItem>(); // ✅ Relation avec les articles du panier

    }
}

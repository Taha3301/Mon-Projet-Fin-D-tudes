using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PfeNexusApi.Models
{
    public class WishlistItem
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid(); // ✅ Ensure Id is Guid

        [Required]
        public Guid UserId { get; set; } // ✅ Ensure UserId is Guid

        [ForeignKey("UserId")]
        public User User { get; set; }

        [Required]
        public Guid ProductId { get; set; } // ✅ Ensure ProductId is Guid

        [ForeignKey("ProductId")]
        public Product Product { get; set; }
    }
}

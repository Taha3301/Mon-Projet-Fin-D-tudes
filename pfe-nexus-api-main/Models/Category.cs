using System.ComponentModel.DataAnnotations;
using System.Collections.Generic;

namespace PfeNexusApi.Models
{
    public class Category
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public string Name { get; set; }

        public string? IconName { get; set; } // Font Awesome icon class name (e.g., "fa-mobile-alt")

        public int DomainId { get; set; }
        public Domain Domain { get; set; }  // Foreign key relation

        // Many-to-Many: A category can have multiple products
        public List<Product> Products { get; set; } = new List<Product>();
    }
}

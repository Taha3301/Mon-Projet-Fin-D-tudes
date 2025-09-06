using System.ComponentModel.DataAnnotations;
using System.Collections.Generic;
namespace PfeNexusApi.Models
{
    public class Domain
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public string Name { get; set; }

        public string? IconName { get; set; } // Font Awesome icon class name

        // One-to-Many: A domain has multiple categories
        public List<Category> Categories { get; set; } = new List<Category>();
    }
}

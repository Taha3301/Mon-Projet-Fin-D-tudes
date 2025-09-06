using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PfeNexusApi.Models
{
    public class CategoryCharacteristicKey
    {
        [Key]
        public int Id { get; set; }
        
        [Required]
        public int CategoryId { get; set; }
        
        [ForeignKey("CategoryId")]
        public Category Category { get; set; }
        
        [Required]
        [MaxLength(50)]
        public string Key { get; set; }
        
        // Count of products using this key in this category
        public int UsageCount { get; set; } = 1;
        
        // DateTime when this key was first used
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
} 
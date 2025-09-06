using System;
using System.ComponentModel.DataAnnotations;

namespace PfeNexusApi.Models
{
    public class Advertisement
    {
        public int Id { get; set; }

        [Required]
        [MaxLength(200)]
        public string Title { get; set; }

        [MaxLength(1000)]
        public string Description { get; set; }

        [Required]
        [MaxLength(50000)]
        public string ImageUrl { get; set; }

        [MaxLength(100)]
        public string ButtonText { get; set; }

        [MaxLength(500)]
        public string LinkUrl { get; set; }

        [MaxLength(50)]
        public string BackgroundColor { get; set; }

        [MaxLength(50)]
        public string ButtonColorHex { get; set; } = "#ec4899"; // default pink

        public int DisplayOrder { get; set; }

        public bool Active { get; set; } = true;

        public DateTime? StartDate { get; set; }

        public DateTime? EndDate { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime? UpdatedAt { get; set; }
    }
} 
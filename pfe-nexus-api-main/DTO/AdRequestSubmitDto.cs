using System;
using System.ComponentModel.DataAnnotations;

namespace PfeNexusApi.DTO
{
    public class AdRequestSubmitDto
    {
        [Required]
        [MaxLength(100)]
        public string Name { get; set; }

        [Required]
        [MaxLength(100)]
        [EmailAddress]
        public string Email { get; set; }

        [Required]
        [MaxLength(200)]
        public string Title { get; set; }

        [MaxLength(1000)]
        public string Description { get; set; }

        [Required]
        [MaxLength(500)]
        public string LinkUrl { get; set; }

        [Required]
        public List<string> ImageUrls { get; set; }

        public DateTime? StartDate { get; set; }

        public DateTime? EndDate { get; set; }

        [MaxLength(1000)]
        public string Notes { get; set; }
    }
} 
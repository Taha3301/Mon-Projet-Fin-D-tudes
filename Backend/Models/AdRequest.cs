using System;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace PfeNexusApi.Models
{
    public class AdRequest
    {
        public int Id { get; set; }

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
        public string ImageUrls { get; set; }

        public DateTime? StartDate { get; set; }

        public DateTime? EndDate { get; set; }

        [MaxLength(1000)]
        public string Notes { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [Required]
        [MaxLength(20)]
        public string Status { get; set; } = "Pending";

        [MaxLength(1000)]
        public string? RejectionReason { get; set; }

        // Helper methods to handle ImageUrls as JSON
        public List<string> GetImageUrlsList()
        {
            if (string.IsNullOrEmpty(ImageUrls))
                return new List<string>();
            
            return JsonSerializer.Deserialize<List<string>>(ImageUrls);
        }

        public void SetImageUrlsList(List<string> urls)
        {
            ImageUrls = JsonSerializer.Serialize(urls);
        }
    }
} 
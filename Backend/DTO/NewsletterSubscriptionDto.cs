using System.ComponentModel.DataAnnotations;

namespace PfeNexusApi.DTO
{
    public class NewsletterSubscriptionDto
    {
        [Required]
        [EmailAddress]
        public string Email { get; set; }
    }
} 
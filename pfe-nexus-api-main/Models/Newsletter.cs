using System;
using System.ComponentModel.DataAnnotations;

namespace PfeNexusApi.Models
{
    public class Newsletter
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [EmailAddress]
        public string Email { get; set; }

        public DateTime SubscribedAt { get; set; } = DateTime.UtcNow;

        public bool IsActive { get; set; } = true;

        public string UnsubscribeToken { get; set; } = Guid.NewGuid().ToString();
    }
} 
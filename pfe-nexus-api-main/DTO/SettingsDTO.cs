using System;
using System.ComponentModel.DataAnnotations;

namespace PfeNexusApi.DTOs
{
    public class SettingsDTO
    {
        [Required]
        public string FullName { get; set; }

        [Required, EmailAddress]
        public string Email { get; set; }

        [Phone]
        [MaxLength(15)]
        public string PhoneNumber { get; set; }

        [Required]
        [MaxLength(255)]
        public string Address1 { get; set; }

        [MaxLength(255)]
        public string Address2 { get; set; }

        [Required]
        [MaxLength(100)]
        public string City { get; set; }

        [Required]
        [MaxLength(100)]
        public string State { get; set; }

        [Required]
        [MaxLength(20)]
        public string PostalCode { get; set; }

        [Required]
        [MaxLength(100)]
        public string Country { get; set; }

        [Required]
        public DateTime DateOfBirth { get; set; }

        public bool PromotionalNotifications { get; set; } = false;

        public bool SmsNotifications { get; set; } = false;

        public bool EmailNotifications { get; set; } = false;
    }
}

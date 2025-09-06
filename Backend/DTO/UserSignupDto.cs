using System;
using System.ComponentModel.DataAnnotations;

namespace PfeNexusApi.DTO
{
    public class UserSignupDto
    {
        [Required]
        public required string FullName { get; set; }

        [Required, EmailAddress]
        public required string Email { get; set; }

        [Required]
        public required string Password { get; set; }

        [Required]
        public required string Role { get; set; }  // Allowed roles: Admin, EntrepriseAdmin, Client

        // ✅ Required only when Role is EntrepriseAdmin
        public Guid? EntrepriseId { get; set; }
        // ✅ New field for EntrepriseAdmin validation
        public string? TaxId { get; set; }
    }
}

using System;
using System.ComponentModel.DataAnnotations;

namespace PfeNexusApi.DTO
{
    public class AdminCreateDto
    {
        [Required]
        public required string FullName { get; set; }

        [Required, EmailAddress]
        public required string Email { get; set; }

        [Required]
        public required string Password { get; set; }
    }
} 
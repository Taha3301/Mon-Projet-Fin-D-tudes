using System;
using System.ComponentModel.DataAnnotations;

namespace PfeNexusApi.Models
{
    public class PasswordResetToken
    {
        [Key]
        public Guid Id { get; set; }
        
        [Required]
        public string Email { get; set; }
        
        [Required]
        public string Token { get; set; }
        
        public DateTime CreatedAt { get; set; }
        
        public DateTime ExpiresAt { get; set; }
        
        public bool IsUsed { get; set; }
    }
}

using Microsoft.AspNetCore.Http;
using System.ComponentModel.DataAnnotations;

namespace PfeNexusApi.DTO
{
    public class ContactFormDto
    {
        [Required]
        public string Name { get; set; }
        
        [Required]
        [EmailAddress]
        public string Email { get; set; }
        
        [Required]
        public string Subject { get; set; }
        
        [Required]
        public string Message { get; set; }
        
        public string? Phone { get; set; }
        
        public string? OrderId { get; set; }
        
        public List<IFormFile> Attachments { get; set; } = new List<IFormFile>();
    }
}

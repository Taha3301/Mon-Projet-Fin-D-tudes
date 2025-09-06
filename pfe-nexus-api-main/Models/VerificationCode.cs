using System.ComponentModel.DataAnnotations;

namespace PfeNexusApi.Models
{
    public class VerificationCode
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public string Email { get; set; }

        [Required]
        public string Code { get; set; }

        [Required]
        public DateTime Expiration { get; set; }
    }
}

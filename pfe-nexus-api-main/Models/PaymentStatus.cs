using System.ComponentModel.DataAnnotations;

namespace PfeNexusApi.Models
{
    public enum PaymentStatus
    {
        [Display(Name = "Pending")]
        Pending = 1,
        
        [Display(Name = "Paid")]
        Paid = 2,
        
        [Display(Name = "Failed")]
        Failed = 3,
        
        [Display(Name = "Refunded")]
        Refunded = 4,
        
        [Display(Name = "Rejected")]
        Rejected = 5
    }
}

using System.ComponentModel.DataAnnotations;

namespace PfeNexusApi.Models
{
    public enum FulfillmentStatus
    {
        [Display(Name = "Pending")]
        Pending = 1,
        
        [Display(Name = "Confirmed")]
        Confirmed = 2,
        
        [Display(Name = "Shipped")]
        Shipped = 3,
        
        [Display(Name = "Delivered")]
        Delivered = 4,
        
        [Display(Name = "Cancelled")]
        Cancelled = 5,
        
        [Display(Name = "Returned")]
        Returned = 6
    }
}

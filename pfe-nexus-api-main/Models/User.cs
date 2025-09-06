using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Collections.Generic;

namespace PfeNexusApi.Models
{
    public class User
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        public string FullName { get; set; }

        [Required, EmailAddress]
        public string Email { get; set; }

        [Required]
        public string PasswordHash { get; set; }

        [Required]
        public string Role { get; set; }  // Allowed roles: Admin, EntrepriseAdmin, Client

        public Guid? EntrepriseId { get; set; }  // For EntrepriseAdmin role

        [ForeignKey("EntrepriseId")]
        public Entreprise? Entreprise { get; set; }
        
        public Guid? OwnedEntrepriseId { get; set; }  // For Owner role

        [Required]
        public string ApiKey { get; set; }

        [Required]
        public DateTime ApiKeyExpirationDate { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // New field to track approval status
        public bool IsApproved { get; set; } = false;
        public bool IsOwner { get; set; } = false;

        public ICollection<WishlistItem> WishlistItems { get; set; } = new List<WishlistItem>(); // ✅ Wishlist Relationship
        public virtual ICollection<EntrepriseFollower> FollowedEntreprises { get; set; } = new List<EntrepriseFollower>();
        public Cart? Cart { get; set; }
        public ICollection<Order> Orders { get; set; } = new List<Order>();

        [MaxLength(255)]
        public string? Address1 { get; set; }

        [MaxLength(255)]
        public string? Address2 { get; set; }

        [MaxLength(100)]
        public string? City { get; set; }

        [MaxLength(100)]
        public string? State { get; set; }

        [MaxLength(20)]
        public string? PostalCode { get; set; }

        [MaxLength(100)]
        public string? Country { get; set; }

        [Phone]
        [MaxLength(15)]
        public string? PhoneNumber { get; set; }

        public bool PromotionalNotifications { get; set; } = false; // Notifications de promotion
        public bool SmsNotifications { get; set; } = false;         // Notifications par SMS
        public bool EmailNotifications { get; set; } = false;       // Notifications par e-mail

        public DateTime DateOfBirth { get; set; }
    }
}

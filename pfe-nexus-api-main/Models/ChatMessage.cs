using System;

namespace PfeNexusApi.Models
{
    public class ChatMessage
    {
        public Guid Id { get; set; }
        public Guid SenderId { get; set; }
        public string SenderName { get; set; } // Added to store the sender's name
        public string? SenderRole { get; set; } // Added to store the sender's role (Admin, Client, etc.)
        public Guid ReceiverId { get; set; }
        public Guid EntrepriseId { get; set; }
        public Guid? ProductId { get; set; } // optional
        public string Message { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        public bool IsDeleted { get; set; } = false;
        public bool IsSeen { get; set; } = false;

        // Navigation properties
        public User Sender { get; set; }
        public User Receiver { get; set; }
        public Entreprise Entreprise { get; set; }
        public Product Product { get; set; }
    }
} 
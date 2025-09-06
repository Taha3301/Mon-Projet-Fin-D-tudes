using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PfeNexusApi.Models
{
    public class Devis
    {
        [Key]
        public Guid DevisId { get; set; }
        
        public string DevisCode { get; set; }
        
        public DateTime GeneratedAt { get; set; }
        
        public DateTime? ValidUntil { get; set; }
        
        public string Status { get; set; } // Pending, Accepted, Rejected
        
        public string PdfPath { get; set; }
        
        public decimal TotalAmount { get; set; }
        
        public string? RejectReason { get; set; }
        
        // Foreign keys and relationships
        public Guid ClientId { get; set; }
        
        [ForeignKey("ClientId")]
        public User Client { get; set; }
        
        public Guid EntrepriseId { get; set; }
        
        [ForeignKey("EntrepriseId")]
        public Entreprise Entreprise { get; set; }
        
        // Collection of products in the devis
        public virtual ICollection<DevisItem> DevisItems { get; set; }
    }
} 
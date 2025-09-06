using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PfeNexusApi.Models
{
    public class DevisSequence
    {
        [Key]
        public int Id { get; set; }
        
        public Guid EntrepriseId { get; set; }
        
        [ForeignKey("EntrepriseId")]
        public Entreprise Entreprise { get; set; }
        
        public DateTime Date { get; set; }
        
        public int LastSequence { get; set; }
    }
} 
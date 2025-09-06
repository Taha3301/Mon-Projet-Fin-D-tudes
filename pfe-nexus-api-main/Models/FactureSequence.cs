using Microsoft.EntityFrameworkCore.Metadata.Internal;
using System.ComponentModel.DataAnnotations;

namespace PfeNexusApi.Models
{
    public class FactureSequence
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid EntrepriseId { get; set; }
        public DateTime Date { get; set; }
        public int LastSequence { get; set; }

        public Entreprise Entreprise { get; set; }
    }
}

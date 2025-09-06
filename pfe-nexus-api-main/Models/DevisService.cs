using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Services;
using System;
using System.Threading.Tasks;

namespace PfeNexusApi.Models
{
    public class DevisService : IDevisService
    {
        private readonly AppDbContext _context;

        public DevisService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<string> GenerateDevisCodeAsync(Guid entrepriseId)
        {
            var entreprise = await _context.Entreprises.FindAsync(entrepriseId);
            if (entreprise == null)
                throw new Exception("Entreprise not found.");

            string datePart = DateTime.UtcNow.ToString("yyyyMMdd");

            // Sequence tracking per entreprise per day
            var today = DateTime.UtcNow.Date;

            var sequence = await _context.DevisSequences
                .FirstOrDefaultAsync(ds => ds.EntrepriseId == entrepriseId && ds.Date == today);

            int nextSeq = 1;
            if (sequence == null)
            {
                sequence = new DevisSequence
                {
                    EntrepriseId = entrepriseId,
                    Date = today,
                    LastSequence = 1
                };
                _context.DevisSequences.Add(sequence);
            }
            else
            {
                sequence.LastSequence++;
                nextSeq = sequence.LastSequence;
            }

            await _context.SaveChangesAsync();

            // Use either name or tax ID for devis code
            string entrepriseCode = entreprise.TaxId.ToUpper();
            string devisCode = $"DEVIS-{entrepriseCode}-{datePart}-{nextSeq.ToString("D4")}";

            return devisCode;
        }
    }
} 
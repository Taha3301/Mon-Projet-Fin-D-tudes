using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Services;

namespace PfeNexusApi.Models
{
    public class FactureService : IFactureService
    {
        private readonly AppDbContext _context;

        public FactureService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<string> GenerateFactureCodeAsync(Guid entrepriseId)
        {
            var entreprise = await _context.Entreprises.FindAsync(entrepriseId);
            if (entreprise == null)
                throw new Exception("Entreprise not found.");

            string datePart = DateTime.UtcNow.ToString("yyyyMMdd");

            // Sequence tracking per entreprise per day
            var today = DateTime.UtcNow.Date;

            var sequence = await _context.FactureSequences
                .FirstOrDefaultAsync(fs => fs.EntrepriseId == entrepriseId && fs.Date == today);

            int nextSeq = 1;
            if (sequence == null)
            {
                sequence = new FactureSequence
                {
                    EntrepriseId = entrepriseId,
                    Date = today,
                    LastSequence = 1
                };
                _context.FactureSequences.Add(sequence);
            }
            else
            {
                sequence.LastSequence++;
                nextSeq = sequence.LastSequence;
            }

            await _context.SaveChangesAsync();

            // Choose either Name or TaxId for facture code
            string entrepriseCode = entreprise.TaxId.ToUpper(); // OR use .Name.ToUpper().Replace(" ", "")
            string factureCode = $"FACT-{entrepriseCode}-{datePart}-{nextSeq.ToString("D4")}";

            return factureCode;
        }

    }
}

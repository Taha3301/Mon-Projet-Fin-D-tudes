using System;
using System.Threading.Tasks;

namespace PfeNexusApi.Services
{
    public interface IDevisPdfGeneratorService
    {
        /// <summary>
        /// Generates a PDF for the specified devis ID
        /// </summary>
        /// <param name="devisId">The ID of the devis to generate a PDF for</param>
        /// <returns>The relative path to the generated PDF file</returns>
        Task<string> GenerateDevisPdfAsync(Guid devisId);
    }
} 
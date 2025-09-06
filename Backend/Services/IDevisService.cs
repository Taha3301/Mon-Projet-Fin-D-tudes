using System;
using System.Threading.Tasks;

namespace PfeNexusApi.Services
{
    public interface IDevisService
    {
        /// <summary>
        /// Generates a unique code for a devis based on the enterprise ID
        /// </summary>
        /// <param name="entrepriseId">The ID of the enterprise</param>
        /// <returns>A unique devis code</returns>
        Task<string> GenerateDevisCodeAsync(Guid entrepriseId);
    }
} 
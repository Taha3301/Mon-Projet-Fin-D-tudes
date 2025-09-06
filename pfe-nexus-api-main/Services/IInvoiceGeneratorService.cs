namespace PfeNexusApi.Services
{
    public interface IInvoiceGeneratorService
    {
        /// <summary>
        /// Generates a PDF invoice for the specified facture ID
        /// </summary>
        /// <param name="factureId">The ID of the facture to generate a PDF for</param>
        /// <returns>The relative path to the generated PDF file</returns>
        Task<string> GenerateInvoicePdfAsync(Guid factureId);
    }
} 
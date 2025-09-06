namespace PfeNexusApi.Services
{
    public interface IFactureService
    {
        Task<string> GenerateFactureCodeAsync(Guid entrepriseId);

    }
}

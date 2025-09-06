namespace PfeNexusApi.DTO
{
    public class CategoryCreateDto
    {
        public required string Name { get; set; }
        public required int DomainId { get; set; }
        public string? IconName { get; set; }
    }

}

namespace PfeNexusApi.DTOs
{
    public class EntrepriseCreateDto
    {
        public required string Name { get; set; }
        public required string Email { get; set; }
        public string? Phone { get; set; } // ✅ Optional
        public string? Address { get; set; } // ✅ Optional
        public required string TaxId { get; set; }
        public required string Rib { get; set; }
        public string? LogoUrl { get; set; } // ✅ Optional enterprise logo
    }

    // New DTO for Admin creating an enterprise with owner
    public class EnterpriseWithOwnerCreateDto
    {
        // Enterprise details
        public required string Name { get; set; }
        public required string Email { get; set; }
        public string? Phone { get; set; }
        public string? Address { get; set; }
        public required string TaxId { get; set; }
        public required string Rib { get; set; }
        public string? LogoUrl { get; set; } // ✅ Optional enterprise logo
        
        // Owner details
        public required string OwnerFullName { get; set; }
        public required string OwnerEmail { get; set; }
        public required string OwnerPassword { get; set; }
    }
}

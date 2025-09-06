using System;

namespace PfeNexusApi.DTO
{
    public class EntrepriseFollowerDTO
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public Guid EntrepriseId { get; set; }
        public string UserName { get; set; }
        public string EntrepriseName { get; set; }
        public DateTime FollowedAt { get; set; }
    }

    public class EntrepriseWithFollowInfoDTO
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public string Email { get; set; }
        public string Phone { get; set; }
        public string Address { get; set; }
        public string TaxId { get; set; }
        public DateTime CreatedAt { get; set; }
        public int FollowersCount { get; set; }
        public bool IsFollowedByCurrentUser { get; set; }
    }
} 
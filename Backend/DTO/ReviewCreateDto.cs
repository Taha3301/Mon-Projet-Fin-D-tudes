namespace PfeNexusApi.DTO
{
    public class ReviewCreateDto
    {
        public Guid? Id { get; set; }             // Nullable for Create
        public Guid UserId { get; set; }
        public Guid ProductId { get; set; }
        public int Rating { get; set; }
        public string Comment { get; set; }
        public DateTime? CreatedAt { get; set; }  // Nullable for Create/Update
    }
}

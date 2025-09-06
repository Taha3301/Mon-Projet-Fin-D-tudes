using System;
using Microsoft.AspNetCore.Http;
using System.Text.Json.Serialization; // ⬅️ ADD THIS

namespace PfeNexusApi.DTO
{
    public class AdvertisementDTO
    {
        public string Title { get; set; }
        public string Description { get; set; }
        public string ImageUrl { get; set; }

        [JsonIgnore] // ⬅️ ADD THIS
        public IFormFile Image { get; set; }  // For file uploads only when using FormData

        public string ButtonText { get; set; }
        public string LinkUrl { get; set; }
        public string BackgroundColor { get; set; }
        public string ButtonColorHex { get; set; }
        public int DisplayOrder { get; set; }
        public bool Active { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
    }
}

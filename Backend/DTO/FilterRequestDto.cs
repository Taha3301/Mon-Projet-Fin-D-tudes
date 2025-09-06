using System.Collections.Generic;
using System;

namespace PfeNexusApi.DTO
{
    public class FilterRequestDto
    {
        public int? CategoryId { get; set; }
        public int? DomainId { get; set; }
        public Dictionary<string, string> Filters { get; set; } = new Dictionary<string, string>();
        public decimal? MinPrice { get; set; }
        public decimal? MaxPrice { get; set; }
        public bool? InStock { get; set; }
        public string? SortBy { get; set; }
        public bool? SortDescending { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public string? Search { get; set; }
        public bool? DiscountedOnly { get; set; }
        public bool? InStockOnly { get; set; }
        public int? MinRating { get; set; }
        public bool? NewestOnly { get; set; }
        public string? Sort { get; set; }
        public Guid? ExcludeProductId { get; set; }
    }
} 
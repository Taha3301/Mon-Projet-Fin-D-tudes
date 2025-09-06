using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PfeNexusApi.Controllers.Catalog
{
    [Route("api/filters")]
    [ApiController]
    public class FiltersController : ControllerBase
    {
        private readonly AppDbContext _context;

        public FiltersController(AppDbContext context)
        {
            _context = context;
        }

        // GET: api/filters?domainId=1&categoryId=3&search=gaming
        [HttpGet]
        public async Task<IActionResult> GetFilters([FromQuery] int? domainId, [FromQuery] int? categoryId, [FromQuery] string? search = null)
        {
            try
            {
                Console.WriteLine($"GetFilters called with domainId: {(domainId.HasValue ? domainId.Value.ToString() : "null")}, " +
                                 $"categoryId: {(categoryId.HasValue ? categoryId.Value.ToString() : "null")}, " +
                                 $"search: {(string.IsNullOrEmpty(search) ? "null" : search)}");
                
                // Add this check to ensure we're operating with valid data
                if (domainId.HasValue)
                {
                    var domainExists = await _context.Domaines.AnyAsync(d => d.Id == domainId.Value);
                    if (!domainExists)
                    {
                        Console.WriteLine($"Domain ID {domainId.Value} does not exist. Returning empty filters.");
                        return Ok(new
                        {
                            staticFilters = new Dictionary<string, List<string>>(),
                            dynamicFilters = new Dictionary<string, List<string>>()
                        });
                    }
                }
                
                // Check if all filter parameters are null - return minimal data to avoid errors
                if (!domainId.HasValue && !categoryId.HasValue && string.IsNullOrEmpty(search))
                {
                    Console.WriteLine("Warning: No filter parameters provided. Returning empty filters.");
                    return Ok(new
                    {
                        staticFilters = new Dictionary<string, List<string>>(),
                        dynamicFilters = new Dictionary<string, List<string>>()
                    });
                }

                // Special debugging for the specific URL case
                if (domainId == 1 && categoryId == 3)
                {
                    // Check if this domain and category actually exist
                    var domainExists = await _context.Domaines.AnyAsync(d => d.Id == 1);
                    var categoryExists = await _context.Categories.AnyAsync(c => c.Id == 3);
                    
                    Console.WriteLine($"Special debug: Domain ID 1 exists: {domainExists}, Category ID 3 exists: {categoryExists}");
                    
                    // Check if this category belongs to this domain
                    var categoryBelongsToDomain = await _context.Categories
                        .AnyAsync(c => c.Id == 3 && c.DomainId == 1);
                    
                    Console.WriteLine($"Special debug: Category 3 belongs to Domain 1: {categoryBelongsToDomain}");
                    
                    // Check if there are any products with this category
                    var productsInCategory = await _context.Products
                        .Where(p => p.CategoryId == 3)
                        .ToListAsync();
                    
                    Console.WriteLine($"Special debug: Number of products in Category 3: {productsInCategory.Count}");
                }

                // Build query for products based on domain, category, and/or search
                var productsQuery = _context.Products.AsQueryable();
                
                // Special debugging for the relevant URL case
                if (domainId == 1 && categoryId == 4)
                {
                    // Check if this domain and category actually exist
                    var domainExists = await _context.Domaines.AnyAsync(d => d.Id == 1);
                    var categoryExists = await _context.Categories.AnyAsync(c => c.Id == 4);
                    
                    Console.WriteLine($"Special debug: Domain ID 1 exists: {domainExists}, Category ID 4 exists: {categoryExists}");
                    
                    // Check if this category belongs to this domain
                    if (categoryExists && domainExists)
                    {
                        var categoryInfo = await _context.Categories
                            .Where(c => c.Id == 4)
                            .Select(c => new { c.Id, c.Name, c.DomainId })
                            .FirstOrDefaultAsync();
                            
                        Console.WriteLine($"Special debug: Category 4 info: Id={categoryInfo?.Id}, Name={categoryInfo?.Name}, DomainId={categoryInfo?.DomainId}");
                    }
                }
                
                // Apply domain filter
                if (domainId.HasValue && categoryId.HasValue)
                {
                    // Make sure the category exists
                    var categoryExists = await _context.Categories.AnyAsync(c => c.Id == categoryId.Value);
                    if (!categoryExists)
                    {
                        Console.WriteLine($"Category {categoryId} does not exist. Returning empty filters.");
                        return Ok(new
                        {
                            staticFilters = new Dictionary<string, List<string>>(),
                            dynamicFilters = new Dictionary<string, List<string>>()
                        });
                    }
                    
                    // Make sure the category belongs to that domain
                    var isValid = await _context.Categories.AnyAsync(c =>
                        c.Id == categoryId.Value && c.DomainId == domainId.Value);

                    if (!isValid)
                    {
                        Console.WriteLine($"Category {categoryId} does not belong to domain {domainId}. Returning empty filters.");
                        return Ok(new
                        {
                            staticFilters = new Dictionary<string, List<string>>(),
                            dynamicFilters = new Dictionary<string, List<string>>()
                        });
                    }

                    productsQuery = productsQuery.Where(p => p.CategoryId == categoryId.Value);
                }
else if (domainId.HasValue)
{
    var categoryIds = await _context.Categories
        .Where(c => c.DomainId == domainId.Value)
        .Select(c => c.Id)
        .ToListAsync();

    if (!categoryIds.Any())
    {
        return Ok(new
        {
            staticFilters = new Dictionary<string, List<string>>(),
            dynamicFilters = new Dictionary<string, List<string>>()
        });
    }

    productsQuery = productsQuery.Where(p => categoryIds.Contains(p.CategoryId));
}
else if (categoryId.HasValue)
{
    productsQuery = productsQuery.Where(p => p.CategoryId == categoryId.Value);
}


                // Apply search filter
                if (!string.IsNullOrEmpty(search))
                {
                    Console.WriteLine($"Filtering by search term: {search}");
                    // Search in name, description and other relevant fields
                    var searchTerm = search.ToLower();
                    productsQuery = productsQuery.Where(p => 
                        p.Name.ToLower().Contains(searchTerm) || 
                        p.Description.ToLower().Contains(searchTerm) || 
                        (p.Marque != null && p.Marque.ToLower().Contains(searchTerm)) ||
                        (p.Reference != null && p.Reference.ToLower().Contains(searchTerm))
                    );
                }

                // Get list of products for filtering
                var products = await productsQuery.ToListAsync();
                Console.WriteLine($"Found {products.Count} products matching the criteria");
                
                if (!products.Any())
                {
                    return Ok(new
                    {
                        staticFilters = new Dictionary<string, List<string>>(),
                        dynamicFilters = new Dictionary<string, List<string>>()
                    });
                }

                // 1. Get static filter values from Product properties
                var staticFilters = new Dictionary<string, List<string>>();
                
                // Filter out any properties that start with $ or _ which are likely system properties
                // Brand filter (previously Marque)
                var marques = products
                    .Select(p => p.Marque)
                    .Where(m => !string.IsNullOrEmpty(m))
                    .Distinct()
                    .OrderBy(m => m)
                    .ToList();
                
                if (marques.Any())
                    staticFilters["Brand"] = marques;
                
                // Size filter (previously Taille)
                var tailles = products
                    .Select(p => p.Taille)
                    .Where(t => !string.IsNullOrEmpty(t))
                    .Distinct()
                    .OrderBy(t => t)
                    .ToList();
                
                if (tailles.Any())
                    staticFilters["Size"] = tailles;
                
                // Weight filter (previously Poids)
                var poids = products
                    .Select(p => p.Poids.ToString())
                    .Where(p => !string.IsNullOrEmpty(p) && p != "0")
                    .Distinct()
                    .OrderBy(p => double.Parse(p))
                    .ToList();
                
                if (poids.Any())
                    staticFilters["Weight"] = poids;
                
                // Price ranges
                var prices = products
                    .Select(p => Math.Round((double)p.Price))
                    .Distinct()
                    .OrderBy(p => p)
                    .Select(p => p.ToString())
                    .ToList();
                
                if (prices.Any())
                    staticFilters["Price"] = prices;
                
                // Discount filter
                var discounts = products
                    .Where(p => p.Discount.HasValue && p.Discount > 0)
                    .Select(p => Math.Round((double)p.Discount.Value).ToString())
                    .Distinct()
                    .OrderBy(d => double.Parse(d))
                    .ToList();
                
                if (discounts.Any())
                    staticFilters["Discount"] = discounts;
                
                // 2. Get dynamic filter values from ProductCharacteristics
                var productIds = products.Select(p => p.Id).ToList();
                
                var characteristics = await _context.ProductCharacteristics
                    .Where(pc => productIds.Contains(pc.ProductId))
                    .ToListAsync();
                
                // Filter out any keys that start with $ or _ which are likely system properties
                var dynamicFilters = characteristics
                    .GroupBy(c => c.Key)
                    .Where(g => !g.Key.StartsWith("$") && !g.Key.StartsWith("_"))
                    .ToDictionary(
                        g => g.Key,
                        g => g.Select(c => c.Value)
                            .Distinct()
                            .OrderBy(v => v)
                            .ToList()
                    );

                // Log the filter data before returning
                Console.WriteLine($"Returning {staticFilters.Count} static filters and {dynamicFilters.Count} dynamic filters");
                foreach (var kv in staticFilters)
                {
                    Console.WriteLine($"Static filter: {kv.Key} with {kv.Value.Count} values");
                }
                foreach (var kv in dynamicFilters)
                {
                    Console.WriteLine($"Dynamic filter: {kv.Key} with {kv.Value.Count} values");
                }

                return Ok(new
                {
                    staticFilters = staticFilters
                        .ToDictionary(
                            kv => kv.Key,  // Use the filter name as the key
                            kv => kv.Value  // Use the list of values directly
                        ),
                    dynamicFilters = dynamicFilters
                        .ToDictionary(
                            kv => kv.Key,  // Use the filter name as the key
                            kv => kv.Value  // Use the list of values directly
                        )
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = $"Error fetching filters: {ex.Message}" });
            }
        }
    }
} 
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Models;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PfeNexusApi.Controllers.Catalog
{
    [Route("api/[controller]")]
    [ApiController]
    public class SmartFilterController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ILogger<SmartFilterController> _logger;

        public SmartFilterController(AppDbContext context, ILogger<SmartFilterController> logger)
        {
            _context = context;
            _logger = logger;
        }

        // GET: api/SmartFilter/client-filters?categoryId=1
        // GET: api/SmartFilter/client-filters?entrepriseId=guid
        [HttpGet("client-filters")]
        public async Task<IActionResult> GetClientFilters([FromQuery] int? categoryId, [FromQuery] Guid? entrepriseId)
        {
            try
            {
                _logger.LogInformation("GetClientFilters called with categoryId: {CategoryId}, entrepriseId: {EntrepriseId}",
                    categoryId, entrepriseId);

                if (!categoryId.HasValue && !entrepriseId.HasValue)
                {
                    return BadRequest("Either categoryId or entrepriseId must be provided");
                }

                IQueryable<Product> productsQuery = _context.Products
                    .Include(p => p.Characteristics);

                // Filter by category or entreprise
                if (categoryId.HasValue)
                {
                    productsQuery = productsQuery.Where(p => p.CategoryId == categoryId.Value);
                }
                else if (entrepriseId.HasValue)
                {
                    productsQuery = productsQuery.Where(p => p.EntrepriseId == entrepriseId.Value);
                }

                // Fetch products with their characteristics
                var products = await productsQuery.ToListAsync();
                
                if (!products.Any())
                {
                    return Ok(new Dictionary<string, List<string>>());
                }

                // Group all characteristics by key
                var characteristicsGrouped = products
                    .SelectMany(p => p.Characteristics)
                    .GroupBy(c => c.Key)
                    .ToDictionary(
                        g => g.Key,
                        g => g.Select(c => c.Value).Distinct().ToList()
                    );

                // Only return keys that have more than one distinct value
                var filteredCharacteristics = characteristicsGrouped
                    .Where(g => g.Value.Count > 1)
                    .ToDictionary(g => g.Key, g => g.Value);

                return Ok(filteredCharacteristics);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting client filters");
                return StatusCode(500, "An error occurred while processing your request");
            }
        }

        // GET: api/SmartFilter/category-keys?categoryId=1
        [HttpGet("category-keys")]
        public async Task<IActionResult> GetCategoryKeys([FromQuery] int categoryId)
        {
            try
            {
                _logger.LogInformation("GetCategoryKeys called with categoryId: {CategoryId}", categoryId);

                // Check if category exists
                var categoryExists = await _context.Categories.AnyAsync(c => c.Id == categoryId);
                if (!categoryExists)
                {
                    return NotFound($"Category with ID {categoryId} not found");
                }

                // Get all keys used in this category
                var keys = await _context.CategoryCharacteristicKeys
                    .Where(k => k.CategoryId == categoryId)
                    .OrderByDescending(k => k.UsageCount) // Order by usage count
                    .Select(k => k.Key)
                    .ToListAsync();

                return Ok(keys);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting category keys");
                return StatusCode(500, "An error occurred while processing your request");
            }
        }
        
        // GET: api/SmartFilter/key-values?categoryId=1&key=color
        [HttpGet("key-values")]
        public async Task<IActionResult> GetKeyValues([FromQuery] int categoryId, [FromQuery] string key)
        {
            try
            {
                _logger.LogInformation("GetKeyValues called with categoryId: {CategoryId}, key: {Key}", categoryId, key);

                // Check if category exists
                var categoryExists = await _context.Categories.AnyAsync(c => c.Id == categoryId);
                if (!categoryExists)
                {
                    return NotFound($"Category with ID {categoryId} not found");
                }

                // Get all values for this key in this category
                var values = await _context.Products
                    .Where(p => p.CategoryId == categoryId)
                    .SelectMany(p => p.Characteristics)
                    .Where(c => c.Key == key)
                    .Select(c => c.Value)
                    .Distinct()
                    .ToListAsync();

                return Ok(values);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting key values");
                return StatusCode(500, "An error occurred while processing your request");
            }
        }
    }
} 
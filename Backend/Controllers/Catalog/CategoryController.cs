using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.DTO;
using PfeNexusApi.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PfeNexusApi.Controllers.Catalog
{
    [Route("api/categories")]
    [ApiController]
    public class CategoryController : ControllerBase
    {
        private readonly AppDbContext _context;

        public CategoryController(AppDbContext context)
        {
            _context = context;
        }

        // ✅ Get all categories with their domains
        [HttpGet]
        public async Task<ActionResult<IEnumerable<object>>> GetCategories()
        {
            var categories = await _context.Categories
                .AsNoTracking() // ✅ Optimize read queries
                .Include(c => c.Domain)
                .Select(c => new
                {
                    id = c.Id,
                    name = c.Name,
                    iconName = c.IconName,
                    domainId = c.DomainId,
                    domain = c.Domain != null ? new { id = c.Domain.Id, name = c.Domain.Name, iconName = c.Domain.IconName } : null
                })
                .ToListAsync();

            if (!categories.Any())
                return NotFound("No categories found.");

            return Ok(categories);
        }

        // ✅ Get category by ID
        [HttpGet("{id}")]
        public async Task<ActionResult<object>> GetCategory(int id)
        {
            var category = await _context.Categories
                .AsNoTracking()
                .Include(c => c.Domain)
                .Select(c => new
                {
                    id = c.Id,
                    name = c.Name,
                    iconName = c.IconName,
                    domainId = c.DomainId,
                    domain = c.Domain != null ? new { id = c.Domain.Id, name = c.Domain.Name, iconName = c.Domain.IconName } : null
                })
                .FirstOrDefaultAsync(c => c.id == id);

            if (category == null)
                return NotFound($"Category with ID {id} not found.");

            return Ok(category);
        }

        // ✅ Create a new category
        [HttpPost]
        public async Task<ActionResult<Category>> CreateCategory([FromBody] CategoryCreateDto dto)
        {
            try
            {
                // Log the received payload
                Console.WriteLine($"Received category creation request: Name={dto?.Name ?? "null"}, DomainId={dto?.DomainId}");
                
                var cleanName = dto.Name?.Trim();
                if (string.IsNullOrWhiteSpace(cleanName))
                    return BadRequest("Category name is required.");

                // ✅ Ensure domain exists
                var domainExists = await _context.Domaines.AnyAsync(d => d.Id == dto.DomainId);
                if (!domainExists)
                    return BadRequest($"Invalid DomainId: {dto.DomainId}. Domain does not exist.");

                // Now check properly
                var existingCategory = await _context.Categories
                    .FirstOrDefaultAsync(c => c.DomainId == dto.DomainId && c.Name.Trim().ToLower() == cleanName.ToLower());

                if (existingCategory != null)
                    return BadRequest($"A category with the name '{cleanName}' already exists in this domain.");

                var category = new Category
                {
                    Name = cleanName, // 🛡️ Always save trimmed
                    DomainId = dto.DomainId,
                    IconName = dto.IconName
                };
                _context.Categories.Add(category);
                
                Console.WriteLine($"Saving category: {cleanName} with DomainId: {dto.DomainId}");
                await _context.SaveChangesAsync();
                Console.WriteLine($"Category created successfully with ID: {category.Id}");

                return CreatedAtAction(nameof(GetCategories), new { id = category.Id }, category);
            }
            catch (DbUpdateException dbEx)
            {
                Console.WriteLine($"Database error creating category: {dbEx.Message}");
                Console.WriteLine($"Inner exception: {dbEx.InnerException?.Message}");
                
                if (dbEx.InnerException?.Message.Contains("duplicate key") == true ||
                    dbEx.InnerException?.Message.Contains("unique constraint") == true)
                {
                    return BadRequest("A category with this name already exists in this domain.");
                }
                
                return StatusCode(500, "An error occurred while saving the category to the database.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error creating category: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                return StatusCode(500, "An unexpected error occurred while processing your request.");
            }
        }

        // ✅ Update an existing category
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateCategory(int id, [FromBody] CategoryCreateDto dto)
        {
            try
            {
                var cleanName = dto.Name?.Trim();
                if (string.IsNullOrWhiteSpace(cleanName))
                    return BadRequest("Category name is required.");

                var category = await _context.Categories.FindAsync(id);
                if (category == null)
                    return NotFound($"Category with ID {id} not found.");

                // ✅ Ensure domain exists
                var domainExists = await _context.Domaines.AnyAsync(d => d.Id == dto.DomainId);
                if (!domainExists)
                    return BadRequest($"Invalid DomainId: {dto.DomainId}. Domain does not exist.");

                // Check for duplicate name in the domain (if changing domain or name)
                if (dto.DomainId != category.DomainId || cleanName.ToLower() != category.Name.ToLower())
                {
                    var existingCategory = await _context.Categories
                        .FirstOrDefaultAsync(c => c.DomainId == dto.DomainId && 
                                                c.Name.ToLower() == cleanName.ToLower() && 
                                                c.Id != id);

                    if (existingCategory != null)
                        return BadRequest($"A category with the name '{cleanName}' already exists in this domain.");
                }

                category.Name = cleanName;
                category.DomainId = dto.DomainId;
                category.IconName = dto.IconName;

                await _context.SaveChangesAsync();
                return NoContent();
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!CategoryExists(id))
                    return NotFound($"Category with ID {id} no longer exists.");
                throw;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error updating category: {ex.Message}");
                return StatusCode(500, "An unexpected error occurred while processing your request.");
            }
        }

        // ✅ Delete a category
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteCategory(int id)
        {
            try
            {
                var category = await _context.Categories
                    .Include(c => c.Products)
                    .FirstOrDefaultAsync(c => c.Id == id);

                if (category == null)
                    return NotFound($"Category with ID {id} not found.");

                // Check if the category has products
                if (category.Products.Any())
                    return BadRequest("Cannot delete category because it has associated products. Please delete or move the products first.");

                _context.Categories.Remove(category);
                await _context.SaveChangesAsync();
                return NoContent();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error deleting category: {ex.Message}");
                return StatusCode(500, "An unexpected error occurred while processing your request.");
            }
        }

        [HttpGet("{categoryId}/filters")]
        public async Task<IActionResult> GetCategoryFilters(int categoryId)
        {
            // Verify the category exists
            var categoryExists = await _context.Categories.AnyAsync(c => c.Id == categoryId);
            if (!categoryExists)
            {
                return NotFound("Category not found");
            }

            try
            {
                // 🔹 Step 1: Get dynamic filters from ProductCharacteristics for this category
                var dynamicKeys = await _context.ProductCharacteristics
                    .Where(pc => pc.Product.CategoryId == categoryId)
                    .Select(pc => pc.Key)
                    .Distinct()
                    .ToListAsync();

                // Log the found dynamic keys
                Console.WriteLine($"Found {dynamicKeys.Count} dynamic filters for category {categoryId}: {string.Join(", ", dynamicKeys)}");

                // 🔹 Step 2: Define which Product fields are filterable
                var staticKeys = new List<string> { 
                    "Marque", 
                    "Taille", 
                    "Poids", 
                    "Price", 
                    "Discount", 
                    "Reference",
                    "StockQuantity"
                };

                // Ensure we return empty arrays rather than null
                return Ok(new
                {
                    staticFilters = staticKeys,
                    dynamicFilters = dynamicKeys
                });
            }
            catch (Exception ex)
            {
                // Log the error
                Console.WriteLine($"Error getting filters for category {categoryId}: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                
                // Return empty arrays to prevent client-side errors
                return Ok(new
                {
                    staticFilters = new List<string>(),
                    dynamicFilters = new List<string>()
                });
            }
        }

        private bool CategoryExists(int id)
        {
            return _context.Categories.Any(e => e.Id == id);
        }
    }
}

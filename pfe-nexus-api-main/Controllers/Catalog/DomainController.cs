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
    // Simple DTO for category
    public class CategoryDto
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string IconName { get; set; }
    }

    [Route("api/domains")]
    [ApiController]
    public class DomainController : ControllerBase
    {
        private readonly AppDbContext _context;

        public DomainController(AppDbContext context)
        {
            _context = context;
        }

        // ✅ Get all domains with their categories
        [HttpGet]
        public async Task<ActionResult<IEnumerable<object>>> GetDomains()
        {
            try
            {
                var domains = await _context.Domaines
                    .AsNoTracking()
                    .Include(d => d.Categories)
                    .Select(d => new
                    {
                        id = d.Id,
                        name = d.Name,
                        iconName = d.IconName,
                        categories = d.Categories != null 
                            ? d.Categories.Select(c => new CategoryDto { Id = c.Id, Name = c.Name, IconName = c.IconName }).ToList() 
                            : new List<CategoryDto>()
                    })
                    .ToListAsync();

                // Always return OK with the list (even if empty)
                return Ok(domains);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in GetDomains: {ex.Message}");
                // Return an empty array instead of an error
                return Ok(new List<object>());
            }
        }

        // ✅ Get domain by ID
        [HttpGet("{id}")]
        public async Task<ActionResult<Domain>> GetDomain(int id)
        {
            try
            {
                var domain = await _context.Domaines
                    .AsNoTracking()
                    .Include(d => d.Categories)
                    .Select(d => new
                    {
                        id = d.Id,
                        name = d.Name,
                        iconName = d.IconName,
                        categories = d.Categories != null 
                            ? d.Categories.Select(c => new CategoryDto { Id = c.Id, Name = c.Name, IconName = c.IconName }).ToList() 
                            : new List<CategoryDto>()
                    })
                    .FirstOrDefaultAsync(d => d.id == id);

                if (domain == null)
                    return NotFound($"Domain with ID {id} not found.");

                return Ok(domain);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in GetDomain: {ex.Message}");
                return StatusCode(500, "An error occurred while retrieving the domain.");
            }
        }

        // ✅ Create a new domain
        [HttpPost]
        public async Task<ActionResult<Domain>> CreateDomain([FromBody] DomainCreateDto dto)
        {
            if (dto == null || string.IsNullOrWhiteSpace(dto.Name))
                return BadRequest("Domain name is required.");

            var domain = new Domain 
            { 
                Name = dto.Name,
                IconName = dto.IconName
            };
            
            _context.Domaines.Add(domain);
            await _context.SaveChangesAsync();

            return CreatedAtAction(nameof(GetDomains), new { id = domain.Id }, domain);
        }

        // ✅ Update an existing domain
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateDomain(int id, [FromBody] DomainCreateDto dto)
        {
            if (dto == null || string.IsNullOrWhiteSpace(dto.Name))
                return BadRequest("Domain name is required.");

            var domain = await _context.Domaines.FindAsync(id);

            if (domain == null)
                return NotFound($"Domain with ID {id} not found.");

            domain.Name = dto.Name;
            domain.IconName = dto.IconName;

            try
            {
                await _context.SaveChangesAsync();
                return NoContent();
            }
            catch (DbUpdateConcurrencyException)
            {
                if (!DomainExists(id))
                    return NotFound($"Domain with ID {id} no longer exists.");
                throw;
            }
        }

        // ✅ Delete a domain
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteDomain(int id)
        {
            var domain = await _context.Domaines
                .Include(d => d.Categories)
                .FirstOrDefaultAsync(d => d.Id == id);

            if (domain == null)
                return NotFound($"Domain with ID {id} not found.");

            // Check if domain has categories
            if (domain.Categories.Any())
                return BadRequest("Cannot delete domain because it has associated categories. Please delete the categories first.");

            _context.Domaines.Remove(domain);
            await _context.SaveChangesAsync();

            return NoContent();
        }

        private bool DomainExists(int id)
        {
            return _context.Domaines.Any(e => e.Id == id);
        }
    }
}

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using System.Threading.Tasks;
using System.Collections.Generic;
using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Models;
using PfeNexusApi.DTO;

namespace PfeNexusApi.Controllers.Admin
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Admin")]
    public class AdvertisementController : ControllerBase
    {
        private readonly AppDbContext _context;

        public AdvertisementController(AppDbContext context)
        {
            _context = context;
        }

        // GET: api/Advertisement
        [HttpGet]
        [AllowAnonymous]
        public async Task<ActionResult<IEnumerable<Advertisement>>> GetActiveAdvertisements()
        {
            var now = DateTime.UtcNow;
            
            // Get only active advertisements that are within their date range
            var ads = await _context.Advertisements
                .Where(a => a.Active)
                .Where(a => a.StartDate == null || a.StartDate <= now)
                .Where(a => a.EndDate == null || a.EndDate >= now)
                .OrderBy(a => a.DisplayOrder)
                .ToListAsync();
            
            return ads;
        }

        // GET: api/Advertisement/all
        [HttpGet("all")]
        public async Task<ActionResult<IEnumerable<Advertisement>>> GetAllAdvertisements()
        {
            // Admin can see all advertisements
            var ads = await _context.Advertisements
                .OrderBy(a => a.DisplayOrder)
                .ToListAsync();
            
            return ads;
        }

        // GET: api/Advertisement/5
        [HttpGet("{id}")]
        public async Task<ActionResult<Advertisement>> GetAdvertisement(int id)
        {
            var advertisement = await _context.Advertisements.FindAsync(id);

            if (advertisement == null)
            {
                return NotFound();
            }

            return advertisement;
        }

        // POST: api/Advertisement
        [HttpPost]
        public async Task<ActionResult<Advertisement>> CreateAdvertisement()
        {
            try
            {
                AdvertisementDTO adDto;

                // Check if the Content-Type is multipart/form-data (file upload)
                if (Request.HasFormContentType)
                {
                    var form = await Request.ReadFormAsync();
                    adDto = new AdvertisementDTO
                    {
                        Title = form["Title"],
                        Description = form["Description"],
                        ImageUrl = form["ImageUrl"],
                        ButtonText = form["ButtonText"],
                        LinkUrl = form["LinkUrl"],
                        BackgroundColor = form["BackgroundColor"],
                        ButtonColorHex = form["ButtonColorHex"],
                        DisplayOrder = int.TryParse(form["DisplayOrder"], out var order) ? order : 0,
                        Active = bool.TryParse(form["Active"], out var active) ? active : true,
                        StartDate = DateTime.TryParse(form["StartDate"], out var startDate) ? startDate : null,
                        EndDate = DateTime.TryParse(form["EndDate"], out var endDate) ? endDate : null,
                        Image = form.Files.FirstOrDefault()
                    };
                }
                else
                {
                    // If it's JSON, read it normally
                    adDto = await System.Text.Json.JsonSerializer.DeserializeAsync<AdvertisementDTO>(Request.Body, new System.Text.Json.JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                }

                if (adDto == null)
                    return BadRequest("Invalid advertisement data.");

                if (string.IsNullOrEmpty(adDto.Title))
                    return BadRequest("Advertisement title is required.");

                string imageUrl = adDto.ImageUrl;

                if (adDto.Image != null && adDto.Image.Length > 0)
                {
                    // You can implement real upload to disk / Cloudinary if you want
                    if (string.IsNullOrEmpty(imageUrl))
                        imageUrl = "/default-product.jpg";
                }
                else if (string.IsNullOrEmpty(imageUrl))
                {
                    return BadRequest("Advertisement image is required (either file or URL).");
                }

                if (imageUrl.Length > 5000)
                {
                    return BadRequest("Image URL too long. Please use a hosted image.");
                }

                var advertisement = new Advertisement
                {
                    Title = adDto.Title,
                    Description = adDto.Description ?? string.Empty,
                    ImageUrl = imageUrl,
                    ButtonText = adDto.ButtonText ?? string.Empty,
                    LinkUrl = adDto.LinkUrl ?? string.Empty,
                    BackgroundColor = adDto.BackgroundColor ?? "#FFFFFF", // Default to white if not provided
                    ButtonColorHex = adDto.ButtonColorHex ?? "#ec4899", // Default to pink if not provided
                    DisplayOrder = adDto.DisplayOrder,
                    Active = adDto.Active,
                    StartDate = adDto.StartDate,
                    EndDate = adDto.EndDate,
                    CreatedAt = DateTime.UtcNow
                };

                _context.Advertisements.Add(advertisement);
                await _context.SaveChangesAsync();

                return CreatedAtAction(nameof(GetAdvertisement), new { id = advertisement.Id }, advertisement);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error creating advertisement: {ex.Message}");
                return StatusCode(500, "Internal server error");
            }
        }

        // PUT: api/Advertisement/5
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateAdvertisement(int id)
        {
            try
            {
                var advertisement = await _context.Advertisements.FindAsync(id);
                if (advertisement == null)
                {
                    return NotFound();
                }

                AdvertisementDTO adDto;

                // Check if the Content-Type is multipart/form-data (file upload)
                if (Request.HasFormContentType)
                {
                    var form = await Request.ReadFormAsync();
                    adDto = new AdvertisementDTO
                    {
                        Title = form["Title"],
                        Description = form["Description"],
                        ImageUrl = form["ImageUrl"],
                        ButtonText = form["ButtonText"],
                        LinkUrl = form["LinkUrl"],
                        BackgroundColor = form["BackgroundColor"],
                        ButtonColorHex = form["ButtonColorHex"],
                        DisplayOrder = int.TryParse(form["DisplayOrder"], out var order) ? order : 0,
                        Active = bool.TryParse(form["Active"], out var active) ? active : true,
                        StartDate = DateTime.TryParse(form["StartDate"], out var startDate) ? startDate : null,
                        EndDate = DateTime.TryParse(form["EndDate"], out var endDate) ? endDate : null,
                        Image = form.Files.FirstOrDefault()
                    };
                }
                else
                {
                    // If it's JSON, read it normally
                    adDto = await System.Text.Json.JsonSerializer.DeserializeAsync<AdvertisementDTO>(Request.Body, new System.Text.Json.JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                }

                if (adDto == null)
                    return BadRequest("Invalid advertisement data.");

                // Update basic properties
                advertisement.Title = adDto.Title ?? advertisement.Title;
                advertisement.Description = adDto.Description ?? advertisement.Description;
                advertisement.ButtonText = adDto.ButtonText ?? advertisement.ButtonText;
                advertisement.LinkUrl = adDto.LinkUrl ?? advertisement.LinkUrl;
                advertisement.BackgroundColor = adDto.BackgroundColor ?? advertisement.BackgroundColor;
                advertisement.ButtonColorHex = adDto.ButtonColorHex ?? advertisement.ButtonColorHex;
                advertisement.DisplayOrder = adDto.DisplayOrder;
                advertisement.Active = adDto.Active;
                
                // Ensure start and end dates are properly updated from the request
                // This fixes the issue where edited dates were not being saved
                if (adDto.StartDate.HasValue)
                {
                    advertisement.StartDate = adDto.StartDate;
                    Console.WriteLine($"Updated StartDate to: {adDto.StartDate.Value}");
                }
                
                if (adDto.EndDate.HasValue)
                {
                    advertisement.EndDate = adDto.EndDate;
                    Console.WriteLine($"Updated EndDate to: {adDto.EndDate.Value}");
                }
                
                advertisement.UpdatedAt = DateTime.UtcNow;

                // Handle image URL
                if (adDto.Image != null && adDto.Image.Length > 0)
                {
                    // You can implement real upload to disk / Cloudinary if you want
                    // For now, we're expecting frontend to upload the image and provide the URL
                }

                if (!string.IsNullOrEmpty(adDto.ImageUrl))
                {
                    // Check URL length
                    if (adDto.ImageUrl.Length > 5000)
                    {
                        return BadRequest("Image URL too long. Please use a hosted image.");
                    }
                    advertisement.ImageUrl = adDto.ImageUrl;
                }

                try
                {
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!AdvertisementExists(id))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }

                return NoContent();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error updating advertisement: {ex.Message}");
                return StatusCode(500, "Internal server error");
            }
        }

        // DELETE: api/Advertisement/5
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteAdvertisement(int id)
        {
            var advertisement = await _context.Advertisements.FindAsync(id);
            if (advertisement == null)
            {
                return NotFound();
            }

            _context.Advertisements.Remove(advertisement);
            await _context.SaveChangesAsync();

            return NoContent();
        }

        private bool AdvertisementExists(int id)
        {
            return _context.Advertisements.Any(e => e.Id == id);
        }

        // Add a specific endpoint for toggling active state
        [HttpPut("{id}/toggle-active")]
        public async Task<IActionResult> ToggleActive(int id)
        {
            try
            {
                var advertisement = await _context.Advertisements.FindAsync(id);
                if (advertisement == null)
                {
                    return NotFound(new { message = "Advertisement not found" });
                }

                // Toggle the active state
                advertisement.Active = !advertisement.Active;
                advertisement.UpdatedAt = DateTime.UtcNow;

                try
                {
                    await _context.SaveChangesAsync();
                    return Ok(new { active = advertisement.Active, message = $"Advertisement {(advertisement.Active ? "activated" : "deactivated")} successfully" });
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!AdvertisementExists(id))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error toggling advertisement active state: {ex.Message}");
                return StatusCode(500, "Internal server error");
            }
        }
    }
} 
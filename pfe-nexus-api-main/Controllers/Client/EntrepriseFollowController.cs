using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.DTO;
using PfeNexusApi.Models;
using PfeNexusApi.Services;

namespace PfeNexusApi.Controllers.Client
{
    [Route("api/follow")]
    [ApiController]
    [Authorize]
    public class EntrepriseFollowController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ApiKeyService _apiKeyService;

        public EntrepriseFollowController(AppDbContext context, ApiKeyService apiKeyService)
        {
            _context = context;
            _apiKeyService = apiKeyService;
        }

        // Helper method to get user from API key
        private async Task<User> GetUserFromApiKey()
        {
            string apiKey = HttpContext.Request.Headers["X-API-KEY"].FirstOrDefault();
            if (string.IsNullOrEmpty(apiKey))
            {
                return null;
            }

            var (isValid, userId, _) = await _apiKeyService.GetUserByApiKeyAsync(apiKey);
            if (!isValid || !userId.HasValue)
            {
                return null;
            }

            return await _context.Users.FindAsync(userId.Value);
        }

        // GET: api/following
        [HttpGet("following")]
        public async Task<ActionResult<IEnumerable<EntrepriseWithFollowInfoDTO>>> GetFollowedEnterprises()
        {
            try
            {
                var user = await GetUserFromApiKey();
                if (user == null)
                {
                    return Unauthorized(new { message = "Invalid API key or user not found." });
                }

                var followedEnterprises = await _context.EntrepriseFollowers
                    .Where(ef => ef.UserId == user.Id)
                    .Include(ef => ef.Entreprise)
                    .Select(ef => new EntrepriseWithFollowInfoDTO
                    {
                        Id = ef.Entreprise.Id,
                        Name = ef.Entreprise.Name,
                        Email = ef.Entreprise.Email,
                        Phone = ef.Entreprise.Phone,
                        Address = ef.Entreprise.Address,
                        TaxId = ef.Entreprise.TaxId,
                        CreatedAt = ef.Entreprise.CreatedAt,
                        FollowersCount = _context.EntrepriseFollowers.Count(f => f.EntrepriseId == ef.EntrepriseId),
                        IsFollowedByCurrentUser = true // Since these are followed enterprises
                    })
                    .ToListAsync();
                
                // Return as a plain list/array to avoid ASP.NET serialization quirks with $values
                return Ok(followedEnterprises.ToArray());
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = $"An error occurred while retrieving followed enterprises: {ex.Message}" });
            }
        }

        // POST: api/follow/{entrepriseId}
        [HttpPost("{entrepriseId}")]
        public async Task<IActionResult> FollowEntreprise(Guid entrepriseId)
        {
            try
            {
                var user = await GetUserFromApiKey();
                if (user == null)
                {
                    return Unauthorized(new { message = "Invalid API key or user not found." });
                }

                // Check if the enterprise exists
                var entreprise = await _context.Entreprises.FindAsync(entrepriseId);
                if (entreprise == null)
                {
                    return NotFound(new { message = "Enterprise not found." });
                }

                // Check if user is already following this enterprise
                var existingFollow = await _context.EntrepriseFollowers
                    .FirstOrDefaultAsync(ef => ef.UserId == user.Id && ef.EntrepriseId == entrepriseId);

                if (existingFollow != null)
                {
                    return Conflict(new { message = "You are already following this enterprise." });
                }

                // Create new follow record
                var follower = new EntrepriseFollower
                {
                    UserId = user.Id,
                    EntrepriseId = entrepriseId,
                    FollowedAt = DateTime.UtcNow
                };

                _context.EntrepriseFollowers.Add(follower);
                await _context.SaveChangesAsync();

                // Get follower count for response
                int followerCount = await _context.EntrepriseFollowers
                    .CountAsync(ef => ef.EntrepriseId == entrepriseId);

                return Ok(new
                {
                    message = "You are now following this enterprise.",
                    followerId = follower.Id,
                    followerCount = followerCount
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = $"An error occurred while following the enterprise: {ex.Message}" });
            }
        }

        // DELETE: api/follow/{entrepriseId}
        [HttpDelete("{entrepriseId}")]
        public async Task<IActionResult> UnfollowEntreprise(Guid entrepriseId)
        {
            try
            {
                var user = await GetUserFromApiKey();
                if (user == null)
                {
                    return Unauthorized(new { message = "Invalid API key or user not found." });
                }

                // Find the follow record
                var follower = await _context.EntrepriseFollowers
                    .FirstOrDefaultAsync(ef => ef.UserId == user.Id && ef.EntrepriseId == entrepriseId);

                if (follower == null)
                {
                    return NotFound(new { message = "You are not following this enterprise." });
                }

                // Remove the follow record
                _context.EntrepriseFollowers.Remove(follower);
                await _context.SaveChangesAsync();

                // Get follower count for response
                int followerCount = await _context.EntrepriseFollowers
                    .CountAsync(ef => ef.EntrepriseId == entrepriseId);

                return Ok(new
                {
                    message = "You have unfollowed this enterprise.",
                    followerCount = followerCount
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = $"An error occurred while unfollowing the enterprise: {ex.Message}" });
            }
        }
    }
} 
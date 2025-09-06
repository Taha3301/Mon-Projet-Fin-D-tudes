using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Models;
using Microsoft.AspNetCore.Authorization;

namespace PfeNexusApi.Controllers
{
    [Route("api/auth/users")]
    [ApiController]
    public class UserController : ControllerBase
    {
        private readonly AppDbContext _context;

        public UserController(AppDbContext context)
        {
            _context = context;
        }

        private async Task<User?> GetUserFromApiKeyAsync()
        {
            if (!Request.Headers.TryGetValue("X-API-KEY", out var apiKeyHeader))
                return null;

            var apiKey = apiKeyHeader.ToString();
            var user = await _context.Users.FirstOrDefaultAsync(u => u.ApiKey == apiKey);

            return user?.ApiKeyExpirationDate > DateTime.UtcNow ? user : null;
        }

        [HttpGet("current")]
        [Authorize]
        public async Task<ActionResult<object>> GetCurrentUser()
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            return Ok(new
            {
                id = user.Id,
                email = user.Email,
                fullName = user.FullName,
                role = user.Role,
                entrepriseId = user.EntrepriseId
            });
        }
    }
} 
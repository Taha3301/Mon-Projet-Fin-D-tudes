using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Models;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace PfeNexusApi.Controllers.Admin
{
    [Route("api/admin/[controller]")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class CommissionController : ControllerBase
    {
        private readonly AppDbContext _context;

        public CommissionController(AppDbContext context)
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

        // GET: api/admin/commission/commission-logs
        [HttpGet("commission-logs")]
        public async Task<IActionResult> GetCommissionLogs()
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            if (user.Role != "Admin")
                return Forbid("Only administrators can access commission logs.");

            try
            {
                var logs = await _context.CommissionLogs
                    .Include(cl => cl.Facture)
                    .Include(cl => cl.Entreprise)
                    .OrderByDescending(cl => cl.CreatedAt)
                    .Select(cl => new
                    {
                        cl.Id,
                        cl.Amount,
                        cl.IsPaid,
                        cl.CreatedAt,
                        FactureId = cl.FactureId,
                        FactureCode = cl.Facture.FactureCode,
                        EntrepriseName = cl.Entreprise.Name,
                        EntrepriseId = cl.EntrepriseId
                    })
                    .ToListAsync();

                return Ok(logs);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error retrieving commission logs: {ex.Message}");
                return StatusCode(500, "An error occurred while retrieving commission logs.");
            }
        }

        // POST: api/admin/commission/mark-paid/{id}
        [HttpPost("mark-paid/{id}")]
        public async Task<IActionResult> MarkCommissionAsPaid(Guid id)
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            if (user.Role != "Admin")
                return Forbid("Only administrators can mark commissions as paid.");

            try
            {
                var log = await _context.CommissionLogs.FindAsync(id);
                if (log == null) return NotFound("Commission log not found.");

                // Skip if already marked as paid
                if (log.IsPaid)
                    return BadRequest("This commission is already marked as paid.");
                    
                log.IsPaid = true;
                log.PaidAt = DateTime.UtcNow;
                await _context.SaveChangesAsync();

                return Ok(new { message = "Commission marked as paid successfully." });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error marking commission as paid: {ex.Message}");
                return StatusCode(500, "An error occurred while marking the commission as paid.");
            }
        }
        
        // GET: api/admin/commission/stats
        [HttpGet("stats")]
        public async Task<IActionResult> GetCommissionStats()
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            if (user.Role != "Admin")
                return Forbid("Only administrators can access commission statistics.");

            try
            {
                // Calculate total paid and unpaid commissions
                var totalPaid = await _context.CommissionLogs
                    .Where(cl => cl.IsPaid)
                    .SumAsync(cl => cl.Amount);
                    
                var totalUnpaid = await _context.CommissionLogs
                    .Where(cl => !cl.IsPaid)
                    .SumAsync(cl => cl.Amount);
                    
                // Get commissions grouped by enterprise
                var byEnterprise = await _context.CommissionLogs
                    .GroupBy(cl => cl.EntrepriseId)
                    .Select(g => new
                    {
                        EntrepriseId = g.Key,
                        EntrepriseName = g.FirstOrDefault().Entreprise.Name,
                        TotalCommission = g.Sum(cl => cl.Amount),
                        PaidCommission = g.Where(cl => cl.IsPaid).Sum(cl => cl.Amount),
                        UnpaidCommission = g.Where(cl => !cl.IsPaid).Sum(cl => cl.Amount),
                        CommissionCount = g.Count()
                    })
                    .OrderByDescending(g => g.TotalCommission)
                    .ToListAsync();
                
                return Ok(new
                {
                    TotalPaidCommission = totalPaid,
                    TotalUnpaidCommission = totalUnpaid,
                    TotalCommission = totalPaid + totalUnpaid,
                    EnterpriseStats = byEnterprise
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error retrieving commission statistics: {ex.Message}");
                return StatusCode(500, "An error occurred while retrieving commission statistics.");
            }
        }
    }
} 
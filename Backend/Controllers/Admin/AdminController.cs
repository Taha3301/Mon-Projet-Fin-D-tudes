using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Models;
using PfeNexusApi.Services;
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using BCrypt.Net;
using System.Collections.Generic;

namespace PfeNexusApi.Controllers.Admin

{
    [Route("api/admin")]
    [ApiController]
    [Authorize(Roles = "Admin")] // ✅ Only Admins can access this controller
    public class AdminController : ControllerBase
    {
        private readonly AppDbContext _dbContext;
        private readonly EmailService _emailService;

        public AdminController(AppDbContext dbContext, EmailService emailService)
        {
            _dbContext = dbContext;
            _emailService = emailService;
        }

        // ✅ List all users (Admin-only)
        [HttpGet("users")]
        public async Task<IActionResult> GetUsers()
        {
            var users = await _dbContext.Users
                .Select(user => new
                {
                    id = user.Id,
                    fullName = user.FullName,
                    email = user.Email,
                    role = user.Role,
                    entrepriseId = user.EntrepriseId,
                    isApproved = user.IsApproved,
                    isOwner = user.IsOwner
                })
                .ToListAsync();

            return Ok(users);
        }

        // ✅ Get a single user by ID (Admin-only)
        [HttpGet("users/{id}")]
        public async Task<IActionResult> GetUserById(Guid id)
        {
            var user = await _dbContext.Users
                .Where(u => u.Id == id)
                .Select(u => new
                {
                    id = u.Id,
                    fullName = u.FullName,
                    email = u.Email,
                    role = u.Role,
                    entrepriseId = u.EntrepriseId,
                    isApproved = u.IsApproved,
                    isOwner = u.IsOwner
                })
                .FirstOrDefaultAsync();

            if (user == null)
                return NotFound("User not found.");

            return Ok(user);
        }

        // ✅ Update a user (Admin-only)
        [HttpPut("users/{id}")]
        public async Task<IActionResult> UpdateUser(Guid id, [FromBody] UpdateUserDto dto)
        {
            if (id != dto.Id)
                return BadRequest("User ID in the URL does not match the ID in the request body.");

            var user = await _dbContext.Users.FindAsync(id);
            if (user == null)
                return NotFound("User not found.");

            // Email validation
            if (user.Email != dto.Email)
            {
                // Check if email already exists
                var emailExists = await _dbContext.Users
                    .AnyAsync(u => u.Email == dto.Email && u.Id != id);
                
                if (emailExists)
                    return BadRequest("Email is already in use.");
            }

            // Role validation - only allow Client to EntrepriseAdmin change
            if (user.Role != dto.Role)
            {
                bool isValidRoleChange = (user.Role == "Client" && dto.Role == "EntrepriseAdmin");
                
                if (!isValidRoleChange)
                    return BadRequest("Invalid role change. Only Client to EntrepriseAdmin is allowed.");
            }

            // Update user properties
            user.FullName = dto.FullName;
            user.Email = dto.Email;
            
            // Only update role if it's a valid change
            if (user.Role == "Client" && dto.Role == "EntrepriseAdmin")
            {
                user.Role = dto.Role;
            }
            
            // Status update restrictions
            // 1. Clients are always approved
            if (user.Role == "Client")
            {
                user.IsApproved = true;
            }
            // 2. Owners are always approved
            else if (user.Role == "EntrepriseAdmin" && user.IsOwner)
            {
                user.IsApproved = true;
            }
            // 3. Only EntrepriseAdmin (non-owner) status can be changed
            else if (user.Role == "EntrepriseAdmin" && !user.IsOwner)
            {
                user.IsApproved = dto.IsApproved;
            }

            try
            {
                await _dbContext.SaveChangesAsync();
                return Ok(new { message = "User updated successfully" });
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Internal server error: {ex.Message}");
            }
        }

        // ✅ Delete a user (Admin-only)
        [HttpDelete("users/{id}")]
        public async Task<IActionResult> DeleteUser(Guid id)
        {
            var user = await _dbContext.Users.FindAsync(id);
            
            if (user == null)
                return NotFound("User not found.");

            // Validate that only Client and EntrepriseAdmin (non-owner) users can be deleted
            if (user.Role == "Admin")
                return BadRequest("Admin users cannot be deleted.");
                
            if (user.Role == "EntrepriseAdmin" && user.IsOwner)
                return BadRequest("Owner users cannot be deleted.");

            try
            {
                // Remove user entity
                _dbContext.Users.Remove(user);
                await _dbContext.SaveChangesAsync();
                
                return Ok(new { message = "User deleted successfully" });
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Internal server error: {ex.Message}");
            }
        }

        // ✅ Update admin password
        [HttpPut("password")]
        public async Task<IActionResult> UpdatePassword([FromBody] PfeNexusApi.DTOs.UpdatePasswordDTO model)
        {
            if (!ModelState.IsValid) 
                return BadRequest(ModelState);

            // Get the current user ID from the claims
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Unauthorized("User is not authenticated.");

            var user = await _dbContext.Users.FindAsync(Guid.Parse(userId));
            if (user == null) 
                return NotFound("User not found.");

            // Verify the current password
            if (!BCrypt.Net.BCrypt.Verify(model.CurrentPassword, user.PasswordHash))
                return Unauthorized("Current password is incorrect.");

            // Hash the new password
            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.NewPassword);

            _dbContext.Users.Update(user);
            await _dbContext.SaveChangesAsync();

            return Ok(new { message = "Password updated successfully" });
        }

        // ✅ Get all enterprises with their commission rates
        [HttpGet("entreprises/commission")]
        public async Task<IActionResult> GetEntreprisesWithCommissionRates()
        {
            try 
            {
                var enterprises = await _dbContext.Entreprises
                    .Select(e => new
                    {
                        id = e.Id,
                        name = e.Name,
                        defaultCommissionRate = e.DefaultCommissionRate,
                        commissionRatePercent = e.DefaultCommissionRate * 100,
                        email = e.Email,
                        taxId = e.TaxId,
                        createdAt = e.CreatedAt
                    })
                    .ToListAsync();

                return Ok(enterprises);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Internal server error: {ex.Message}");
            }
        }

        // ✅ Update enterprise commission rate
        [HttpPut("entreprises/update-commission/{entrepriseId}")]
        public async Task<IActionResult> UpdateEntrepriseCommissionRate(Guid entrepriseId, [FromBody] UpdateCommissionRateDto dto)
        {
            try
            {
                var enterprise = await _dbContext.Entreprises
                    .Include(e => e.Products)
                    .FirstOrDefaultAsync(e => e.Id == entrepriseId);

                if (enterprise == null)
                    return NotFound($"Enterprise with ID {entrepriseId} not found.");

                if (dto.CommissionRate < 0 || dto.CommissionRate > 1)
                    return BadRequest("Commission rate must be between 0 and 1 (0% to 100%).");

                // Update the enterprise default commission rate
                enterprise.DefaultCommissionRate = dto.CommissionRate;

                // Always update all products to match the enterprise rate
                var allProducts = await _dbContext.Products
                    .Where(p => p.EntrepriseId == entrepriseId)
                    .ToListAsync();
                
                foreach (var product in allProducts)
                {
                    // Set explicit commission rate for all products
                    product.CommissionRate = dto.CommissionRate;
                    Console.WriteLine($"Product {product.Id} updated with commission rate of {dto.CommissionRate}");
                }

                await _dbContext.SaveChangesAsync();

                // Find the enterprise owner to send the notification
                var enterpriseOwner = await _dbContext.Users
                    .Where(u => u.EntrepriseId == entrepriseId && u.IsOwner)
                    .FirstOrDefaultAsync();

                if (enterpriseOwner != null)
                {
                    // Send email notification to enterprise owner
                    await _emailService.SendCommissionRateUpdateEmailAsync(
                        enterpriseOwner.Email,
                        enterpriseOwner.FullName,
                        enterprise.Name,
                        dto.CommissionRate
                    );
                }

                return Ok(new { 
                    message = $"Commission rate for {enterprise.Name} updated to {dto.CommissionRate * 100}%. All products updated.",
                    enterpriseName = enterprise.Name,
                    newRate = dto.CommissionRate,
                    newRatePercent = dto.CommissionRate * 100,
                    productsUpdated = allProducts.Count
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Internal server error: {ex.Message}");
            }
        }

        // ✅ Get a specific enterprise with commission rate
        [HttpGet("entreprises/commission/{entrepriseId}")]
        public async Task<IActionResult> GetEnterpriseWithCommissionRate(Guid entrepriseId)
        {
            try 
            {
                var enterprise = await _dbContext.Entreprises
                    .Where(e => e.Id == entrepriseId)
                    .Select(e => new
                    {
                        id = e.Id,
                        name = e.Name,
                        defaultCommissionRate = e.DefaultCommissionRate,
                        commissionRatePercent = e.DefaultCommissionRate * 100,
                        email = e.Email,
                        taxId = e.TaxId,
                        createdAt = e.CreatedAt
                    })
                    .FirstOrDefaultAsync();

                if (enterprise == null)
                    return NotFound($"Enterprise with ID {entrepriseId} not found.");

                return Ok(enterprise);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Internal server error: {ex.Message}");
            }
        }

        // ✅ Get all products for an enterprise with their commission rates
        [HttpGet("products/enterprise/{entrepriseId}")]
        public async Task<IActionResult> GetProductsForEnterprise(Guid entrepriseId)
        {
            try
            {
                var enterprise = await _dbContext.Entreprises
                    .FirstOrDefaultAsync(e => e.Id == entrepriseId);

                if (enterprise == null)
                    return NotFound($"Enterprise with ID {entrepriseId} not found.");

                var products = await _dbContext.Products
                    .Where(p => p.EntrepriseId == entrepriseId)
                    .Select(p => new
                    {
                        id = p.Id,
                        name = p.Name,
                        price = p.Price,
                        commissionRate = p.CommissionRate,
                        // Calculate effective commission if no specific rate
                        effectiveCommissionRate = p.CommissionRate ?? enterprise.DefaultCommissionRate,
                        sku = p.SKU,
                        createdAt = p.CreatedAt
                    })
                    .ToListAsync();

                return Ok(products);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Internal server error: {ex.Message}");
            }
        }

        // ✅ Update a product's commission rate
        [HttpPut("products/{productId}/commission")]
        public async Task<IActionResult> UpdateProductCommissionRate(Guid productId, [FromBody] UpdateProductCommissionRateDto dto)
        {
            try
            {
                var product = await _dbContext.Products
                    .Include(p => p.Entreprise)
                    .FirstOrDefaultAsync(p => p.Id == productId);

                if (product == null)
                    return NotFound($"Product with ID {productId} not found.");

                if (dto.CommissionRate < 0 || dto.CommissionRate > 1)
                    return BadRequest("Commission rate must be between 0 and 1 (0% to 100%).");

                // Update the product's commission rate
                product.CommissionRate = dto.CommissionRate;

                await _dbContext.SaveChangesAsync();

                // Find the enterprise owner to send the notification
                if (product.Entreprise != null)
                {
                    var enterpriseOwner = await _dbContext.Users
                        .Where(u => u.EntrepriseId == product.EntrepriseId && u.IsOwner)
                        .FirstOrDefaultAsync();

                    if (enterpriseOwner != null)
                    {
                        // Send email notification to enterprise owner
                        await _emailService.SendCommissionRateUpdateEmailAsync(
                            enterpriseOwner.Email,
                            enterpriseOwner.FullName,
                            product.Entreprise.Name,
                            dto.CommissionRate,
                            product.Name
                        );
                    }
                }

                return Ok(new
                {
                    message = $"Commission rate for {product.Name} updated to {dto.CommissionRate * 100}%",
                    productName = product.Name,
                    newRate = dto.CommissionRate,
                    newRatePercent = dto.CommissionRate * 100,
                    enterpriseName = product.Entreprise?.Name
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Internal server error: {ex.Message}");
            }
        }

        // ✅ Reset a product's commission rate to use enterprise default
        [HttpDelete("products/{productId}/commission")]
        public async Task<IActionResult> ResetProductCommissionRate(Guid productId)
        {
            try
            {
                var product = await _dbContext.Products
                    .Include(p => p.Entreprise)
                    .FirstOrDefaultAsync(p => p.Id == productId);

                if (product == null)
                    return NotFound($"Product with ID {productId} not found.");

                if (product.Entreprise == null)
                    return BadRequest("Product does not have an associated enterprise.");

                // Set commission rate to the enterprise default instead of null
                product.CommissionRate = product.Entreprise.DefaultCommissionRate;

                await _dbContext.SaveChangesAsync();

                // Find the enterprise owner to send the notification
                var enterpriseOwner = await _dbContext.Users
                    .Where(u => u.EntrepriseId == product.EntrepriseId && u.IsOwner)
                    .FirstOrDefaultAsync();

                if (enterpriseOwner != null)
                {
                    // Send email notification to enterprise owner about resetting to default rate
                    await _emailService.SendCommissionRateUpdateEmailAsync(
                        enterpriseOwner.Email,
                        enterpriseOwner.FullName,
                        product.Entreprise.Name,
                        product.Entreprise.DefaultCommissionRate,
                        product.Name
                    );
                }

                return Ok(new
                {
                    message = $"{product.Name} now uses the enterprise default commission rate of {product.Entreprise.DefaultCommissionRate * 100}%",
                    productName = product.Name,
                    enterpriseDefaultRate = product.Entreprise.DefaultCommissionRate,
                    enterpriseDefaultRatePercent = product.Entreprise.DefaultCommissionRate * 100,
                    enterpriseName = product.Entreprise?.Name
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Internal server error: {ex.Message}");
            }
        }
    }

    public class UpdateUserDto
    {
        public Guid Id { get; set; }
        public string FullName { get; set; }
        public string Email { get; set; }
        public string Role { get; set; }
        public bool IsApproved { get; set; }
    }

    public class UpdateCommissionRateDto
    {
        public decimal CommissionRate { get; set; }
    }

    public class UpdateProductCommissionRateDto
    {
        public decimal CommissionRate { get; set; }
    }
}

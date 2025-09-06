using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PfeNexusApi.Data;
using PfeNexusApi.DTOs;
using PfeNexusApi.Models;
using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace PfeNexusApi.Controllers.ClinetSettings
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Client")] // Restrict access to clients only
    public class SettingsController : ControllerBase
    {
        private readonly AppDbContext _context;

        public SettingsController(AppDbContext context)
        {
            _context = context;
        }

        // GET: api/Settings/{userId}
        [HttpGet("{userId:guid}")]
        public async Task<IActionResult> GetPersonalData(Guid userId)
        {
            var user = await _context.Users.FindAsync(userId);
            if (user == null) return NotFound();

            var settingsDto = new SettingsDTO
            {
                FullName = user.FullName,
                Email = user.Email,
                PhoneNumber = user.PhoneNumber,
                Address1 = user.Address1,
                Address2 = user.Address2,
                City = user.City,
                State = user.State,
                PostalCode = user.PostalCode,
                Country = user.Country,
                DateOfBirth = user.DateOfBirth,
                PromotionalNotifications = user.PromotionalNotifications,
                SmsNotifications = user.SmsNotifications,
                EmailNotifications = user.EmailNotifications
            };

            return Ok(settingsDto);
        }

        // PUT: api/Settings/{userId}
        [HttpPut("{userId:guid}")]
        public async Task<IActionResult> UpdatePersonalData(Guid userId, [FromBody] SettingsDTO updatedSettings)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var user = await _context.Users.FindAsync(userId);
            if (user == null) return NotFound();

            // Update fields
            user.FullName = updatedSettings.FullName;
            user.PhoneNumber = updatedSettings.PhoneNumber;
            user.Address1 = updatedSettings.Address1;
            user.Address2 = updatedSettings.Address2;
            user.City = updatedSettings.City;
            user.State = updatedSettings.State;
            user.PostalCode = updatedSettings.PostalCode;
            user.Country = updatedSettings.Country;
            user.DateOfBirth = updatedSettings.DateOfBirth;
            user.PromotionalNotifications = updatedSettings.PromotionalNotifications;
            user.SmsNotifications = updatedSettings.SmsNotifications;
            user.EmailNotifications = updatedSettings.EmailNotifications;

            _context.Users.Update(user);
            await _context.SaveChangesAsync();

            return NoContent();
        }
        // PUT: api/Settings/{userId}/password
        [HttpPut("{userId:guid}/password")]
        public async Task<IActionResult> UpdatePassword(Guid userId, [FromBody] UpdatePasswordDTO model)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var user = await _context.Users.FindAsync(userId);
            if (user == null) return NotFound();

            // Verify the current password
            if (!BCrypt.Net.BCrypt.Verify(model.CurrentPassword, user.PasswordHash))
                return Unauthorized("Current password is incorrect.");

            // Hash the new password
            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.NewPassword);

            _context.Users.Update(user);
            await _context.SaveChangesAsync();

            return NoContent();
        }
        // DELETE: api/Settings/{userId}
        [HttpDelete("{userId:guid}")]
        public async Task<IActionResult> DeleteAccount(Guid userId)
        {
            try
            {
                var user = await _context.Users
                    .Include(u => u.WishlistItems)
                    .Include(u => u.Orders)
                        .ThenInclude(o => o.OrderItems)
                    .Include(u => u.Orders)
                        .ThenInclude(o => o.SubOrders)
                            .ThenInclude(so => so.Facture)
                    .Include(u => u.Orders)
                        .ThenInclude(o => o.ShippingAddress)
                    .Include(u => u.Cart)
                        .ThenInclude(c => c.CartItems)
                    .FirstOrDefaultAsync(u => u.Id == userId);

                if (user == null) return NotFound();

                // Delete reviews associated with this user
                var reviews = await _context.Reviews.Where(r => r.UserId == userId).ToListAsync();
                _context.Reviews.RemoveRange(reviews);

                // Delete chat messages associated with this user
                var chatMessages = await _context.ChatMessages.Where(m => m.SenderId == userId || m.ReceiverId == userId).ToListAsync();
                _context.ChatMessages.RemoveRange(chatMessages);

                // The cart and wishlist items will be deleted via cascade delete due to the relationship configuration
                // Orders and related data will also be deleted via cascade delete

                // Now delete the user
                _context.Users.Remove(user);
                await _context.SaveChangesAsync();

                return NoContent();
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error deleting account", error = ex.Message });
            }
        }
    }
}

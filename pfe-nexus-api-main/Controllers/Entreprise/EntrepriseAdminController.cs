using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.DTOs;
using PfeNexusApi.Models;
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace PfeNexusApi.Controllers.Entreprise
{
    [Route("api/entreprise-admin")]
    [ApiController]
    [Authorize(Roles = "EntrepriseAdmin")] // ✅ Restricted to EntrepriseAdmins
    public class EntrepriseAdminController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly PfeNexusApi.Services.EmailService _emailService;
        private readonly IConfiguration _configuration;

        public EntrepriseAdminController(
            AppDbContext context, 
            PfeNexusApi.Services.EmailService emailService,
            IConfiguration configuration)
        {
            _context = context;
            _emailService = emailService;
            _configuration = configuration;
        }

        // ✅ Get admin profile information
        [HttpGet("profile")]
        public async Task<IActionResult> GetProfile()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId) || !Guid.TryParse(userId, out var parsedUserId))
                return Unauthorized("Invalid user identifier.");

            var admin = await _context.Users
                .Where(u => u.Id == parsedUserId)
                .Select(u => new
                {
                    id = u.Id,
                    fullName = u.FullName,
                    email = u.Email,
                    phoneNumber = u.PhoneNumber,
                    emailNotifications = u.EmailNotifications,
                    smsNotifications = u.SmsNotifications,
                    role = u.Role,
                    entrepriseId = u.EntrepriseId,
                    isOwner = u.IsOwner
                })
                .FirstOrDefaultAsync();

            if (admin == null)
                return NotFound("Admin profile not found.");

            return Ok(admin);
        }

        // ✅ Update admin profile
        [HttpPut("profile")]
        public async Task<IActionResult> UpdateProfile([FromBody] AdminProfileDto model)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId) || !Guid.TryParse(userId, out var parsedUserId))
                return Unauthorized("Invalid user identifier.");

            var admin = await _context.Users.FindAsync(parsedUserId);
            if (admin == null)
                return NotFound("Admin profile not found.");

            // Validate email uniqueness if changing email
            if (admin.Email != model.Email)
            {
                var emailExists = await _context.Users
                    .AnyAsync(u => u.Email == model.Email && u.Id != parsedUserId);
                
                if (emailExists)
                    return BadRequest("Email is already in use.");
            }

            // Update properties
            admin.FullName = model.FullName;
            admin.Email = model.Email;
            admin.PhoneNumber = model.PhoneNumber;
            admin.EmailNotifications = model.EmailNotifications;
            admin.SmsNotifications = model.SmsNotifications;

            await _context.SaveChangesAsync();
            return Ok(new { message = "Profile updated successfully" });
        }

        // ✅ Update password
        [HttpPut("password")]
        public async Task<IActionResult> UpdatePassword([FromBody] UpdatePasswordDTO model)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId) || !Guid.TryParse(userId, out var parsedUserId))
                return Unauthorized("Invalid user identifier.");

            var admin = await _context.Users.FindAsync(parsedUserId);
            if (admin == null)
                return NotFound("Admin not found.");

            // Verify current password
            if (!BCrypt.Net.BCrypt.Verify(model.CurrentPassword, admin.PasswordHash))
                return Unauthorized("Current password is incorrect.");

            // Update password
            admin.PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.NewPassword);
            await _context.SaveChangesAsync();

            return Ok(new { message = "Password updated successfully" });
        }

        // ✅ Fetch pending EntrepriseAdmins (For Owners)
        [HttpGet("pending-approvals")]
        public async Task<IActionResult> GetPendingApprovals()
        {
            var ownerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(ownerId) || !Guid.TryParse(ownerId, out var parsedOwnerId))
                return Unauthorized("Invalid user identifier.");

            var owner = await _context.Users
                .Where(u => u.Id == parsedOwnerId)
                .Select(u => new { u.Id, u.EntrepriseId, u.IsOwner, u.IsApproved })
                .FirstOrDefaultAsync();

            if (owner == null || !owner.IsOwner || !owner.IsApproved)
                return Forbid("Only approved enterprise owners can see pending approvals.");

            Console.WriteLine($"✅ Owner Verified: {owner.Id}, Entreprise: {owner.EntrepriseId}");

            var pendingAdmins = await _context.Users
                .Where(u => u.EntrepriseId == owner.EntrepriseId && !u.IsApproved)
                .Select(u => new
                {
                    id = u.Id,
                    fullName = u.FullName,
                    email = u.Email,
                    role = u.Role,
                    entrepriseId = u.EntrepriseId
                })
                .ToListAsync();

            Console.WriteLine($"✅ Found {pendingAdmins.Count} pending admins.");

            return Ok(pendingAdmins);
        }


        // ✅ Approve EntrepriseAdmin by Owner
        [HttpPost("approve-admin/{userId}")]
        public async Task<IActionResult> ApproveEntrepriseAdminByOwner(Guid userId)
        {
            var ownerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(ownerId) || !Guid.TryParse(ownerId, out var parsedOwnerId))
                return Unauthorized("Invalid user identifier.");

            var owner = await _context.Users.FirstOrDefaultAsync(u => u.Id == parsedOwnerId && u.IsOwner);

            if (owner == null || !owner.IsApproved)
                return Forbid("Only enterprise owners can approve admins.");

            var user = await _context.Users.FindAsync(userId);
            if (user == null || user.EntrepriseId != owner.EntrepriseId)
                return NotFound("User not found in this enterprise.");

            // Set user as approved
            user.IsApproved = true;

            // ✅ Ensure the user is also added to EntrepriseAdmins table
            var entrepriseAdmin = await _context.EntrepriseAdmins.FirstOrDefaultAsync(ea => ea.UserId == userId);
            if (entrepriseAdmin == null)
            {
                _context.EntrepriseAdmins.Add(new EntrepriseAdmin
                {
                    UserId = user.Id,
                    EntrepriseId = user.EntrepriseId ?? Guid.Empty,
                    IsApproved = true,
                    IsOwner = false,
                    CanManageProducts = false
                });
            }
            else
            {
                entrepriseAdmin.IsApproved = true;
            }

            await _context.SaveChangesAsync();

            // Get enterprise name for the email notification
            var enterprise = await _context.Entreprises
                .FirstOrDefaultAsync(e => e.Id == user.EntrepriseId);

            if (enterprise != null && user.Email != null)
            {
                try
                {
                    // Set up base URL for links
                    var baseUrl = _configuration["BaseUrl"] ?? "http://localhost:5173";
                    
                    // Create email body with professional styling
                    var emailBody = $@"
                    <html>
                    <head>
                        <style>
                            body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                            .container {{ max-width: 600px; margin: 0 auto; padding: 20px; }}
                            .header {{ background-color: #5b21b6; color: white; padding: 10px 20px; text-align: center; border-radius: 5px 5px 0 0; }}
                            .content {{ padding: 20px; border: 1px solid #ddd; background-color: #faf9ff; }}
                            .footer {{ text-align: center; margin-top: 20px; font-size: 12px; color: #777; }}
                            .note {{ background-color: #f3f4f6; padding: 15px; border-radius: 5px; border-left: 4px solid #5b21b6; margin: 20px 0; }}
                            .button {{ display: inline-block; background-color: #5b21b6; color: white !important; padding: 10px 20px; text-decoration: none; border-radius: 5px; margin-top: 15px; font-weight: bold; transition: all 0.2s ease; }}
                            .button:hover {{ background-color: #7c3aed; }}
                        </style>
                    </head>
                    <body>
                        <div class='container'>
                            <div class='header'>
                                <h2>Account Approved!</h2>
                            </div>
                            <div class='content'>
                                <p>Hello {user.FullName},</p>
                                <p>Great news! Your account has been approved as an Enterprise Admin for <strong>{enterprise.Name}</strong>.</p>
                                <p>You can now log in to your account and access the enterprise dashboard.</p>
                                
                                <div class='note'>
                                    <p><strong>Enterprise:</strong> {enterprise.Name}</p>
                                    <p><strong>Role:</strong> Enterprise Admin</p>
                                    <p><strong>Access:</strong> You now have access to the enterprise dashboard and can manage your company's presence on our platform.</p>
                                </div>
                                
                                <p style='text-align: center;'>
                                    <a href='{baseUrl}/login' class='button'>Log in to Your Account</a>
                                </p>
                            </div>
                            <div class='footer'>
                                <p>If you have any questions, please contact your enterprise owner or our support team.</p>
                            </div>
                        </div>
                    </body>
                    </html>";
                    
                    // Send the email notification
                    await _emailService.SendEmailAsync(
                        user.Email,
                        "Your Enterprise Admin Account Has Been Approved",
                        emailBody);
                }
                catch (Exception ex)
                {
                    // Log the error but don't fail the approval process
                    Console.WriteLine($"Error sending approval email: {ex.Message}");
                }
            }

            return Ok("EntrepriseAdmin approved successfully.");
        }


        // ✅ Reject/Delete a Pending EntrepriseAdmin Signup
        [HttpDelete("reject-admin/{userId}")]
        public async Task<IActionResult> RejectEntrepriseAdmin(Guid userId)
        {
            var ownerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(ownerId) || !Guid.TryParse(ownerId, out var parsedOwnerId))
                return Unauthorized("Invalid user identifier.");

            var owner = await _context.Users
                .FirstOrDefaultAsync(u => u.Id == parsedOwnerId && u.IsOwner);

            if (owner == null || !owner.IsApproved)
                return Forbid("Only enterprise owners can reject admins.");

            var user = await _context.Users.FindAsync(userId);
            if (user == null || user.EntrepriseId != owner.EntrepriseId)
                return NotFound("User not found in this enterprise.");

            _context.Users.Remove(user);
            await _context.SaveChangesAsync();

            return Ok("EntrepriseAdmin signup request rejected and deleted.");
        }
        [HttpGet("accepted-admins")]
        [Authorize(Roles = "EntrepriseAdmin")]
        public async Task<IActionResult> GetApprovedAdmins()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userId, out var parsedUserId))
                return Unauthorized("❌ Invalid user identifier.");

            var entrepriseAdmin = await _context.EntrepriseAdmins
                .FirstOrDefaultAsync(ea => ea.UserId == parsedUserId);

            if (entrepriseAdmin == null)
                return Unauthorized("❌ You are not associated with any entreprise.");

            if (!entrepriseAdmin.IsOwner)
                return Forbid("❌ You are not allowed to view this list.");

            var approvedAdmins = await _context.Users
                .Where(u =>
                    u.EntrepriseId == entrepriseAdmin.EntrepriseId &&
                    u.IsApproved &&
                    u.Id != parsedUserId) // ✅ Exclude the current owner
                .Join(_context.EntrepriseAdmins,
                    user => user.Id,
                    admin => admin.UserId,
                    (user, admin) => new
                    {
                        id = user.Id,
                        email = user.Email,
                        entrepriseId = user.EntrepriseId,
                        canManageProducts = admin.CanManageProducts
                    })
                .ToListAsync();

            return Ok(approvedAdmins);
        }


        [HttpPost("toggle-product-access/{userId}")]
        public async Task<IActionResult> ToggleProductAccess(Guid userId, [FromBody] ToggleAccessDto model)
        {
            var admin = await _context.EntrepriseAdmins.FirstOrDefaultAsync(ea => ea.UserId == userId);
            if (admin == null)
                return NotFound("❌ Admin not found");

            admin.CanManageProducts = model.CanManageProducts;
            await _context.SaveChangesAsync();

            return Ok(new { message = "✅ Admin access updated successfully!" });
        }




    }

    // DTO for admin profile updates
    public class AdminProfileDto
    {
        public string FullName { get; set; }
        public string Email { get; set; }
        public string PhoneNumber { get; set; }
        public bool EmailNotifications { get; set; } = true;
        public bool SmsNotifications { get; set; } = false;
    }

    // DTO for toggle access (already exists)
    public class ToggleAccessDto
    {
        public bool CanManageProducts { get; set; }
    }
}

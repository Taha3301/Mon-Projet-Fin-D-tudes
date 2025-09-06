using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.DTO;
using PfeNexusApi.Models;
using PfeNexusApi.Services;
using System.Security.Claims;
using BCrypt.Net;
using Microsoft.AspNetCore.Authorization;

namespace PfeNexusApi.Controllers.Auth

{
    [Route("api/auth")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly AppDbContext _dbContext;
        private readonly ApiKeyService _apiKeyService;
        private readonly IConfiguration _configuration;
        private static readonly string[] AllowedRoles = new[] { "Admin", "EntrepriseAdmin", "Client" };

        public AuthController(AppDbContext dbContext, ApiKeyService apiKeyService, IConfiguration configuration)
        {
            _dbContext = dbContext;
            _apiKeyService = apiKeyService;
            _configuration = configuration;
        }

        // ✅ Signup Endpoint (Registers Users)
        [HttpPost("signup")]
        public async Task<IActionResult> Signup([FromBody] UserSignupDto model)
        {
            if (_dbContext.Users.Any(u => u.Email == model.Email))
                return BadRequest("Email is already in use.");

            if (!AllowedRoles.Contains(model.Role))
                return BadRequest("Invalid role. Allowed roles: Admin, EntrepriseAdmin, Client.");

            var user = new User
            {
                Id = Guid.NewGuid(),
                FullName = model.FullName,
                Email = model.Email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.Password),
                Role = model.Role,
                ApiKey = _apiKeyService.GenerateApiKey(),
                ApiKeyExpirationDate = DateTime.UtcNow.AddHours(24),
                EntrepriseId = null,
                CreatedAt = DateTime.UtcNow,
                IsApproved = model.Role == "EntrepriseAdmin" ? false : true,
                IsOwner = false
            };

            if (model.Role == "EntrepriseAdmin")
            {
                Guid? entrepriseId = null;
                
                // First try to use the direct EntrepriseId if provided
                if (model.EntrepriseId.HasValue && model.EntrepriseId != Guid.Empty)
                {
                    // Check if the enterprise exists with this ID
                    var entrepriseById = await _dbContext.Entreprises
                        .FirstOrDefaultAsync(e => e.Id == model.EntrepriseId);
                        
                    if (entrepriseById != null)
                    {
                        entrepriseId = entrepriseById.Id;
                    }
                }
                
                // If no valid entrepriseId yet, try the TaxId method as fallback
                if (!entrepriseId.HasValue && !string.IsNullOrWhiteSpace(model.TaxId))
                {
                    var entrepriseByTax = await _dbContext.Entreprises
                        .FirstOrDefaultAsync(e => e.TaxId == model.TaxId);
                        
                    if (entrepriseByTax != null)
                    {
                        entrepriseId = entrepriseByTax.Id;
                    }
                }
                
                // If we still don't have a valid enterprise, return error
                if (!entrepriseId.HasValue)
                {
                    return BadRequest("No valid enterprise found. Please provide either a valid EntrepriseId or TaxId.");
                }
                
                user.EntrepriseId = entrepriseId;

                bool hasOwner = await _dbContext.EntrepriseAdmins
                    .AnyAsync(ea => ea.EntrepriseId == entrepriseId && ea.IsOwner);

                var newEntrepriseAdmin = new EntrepriseAdmin
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    EntrepriseId = entrepriseId.Value,
                    CreatedAt = DateTime.UtcNow,
                    IsOwner = !hasOwner
                };

                _dbContext.EntrepriseAdmins.Add(newEntrepriseAdmin);

                user.IsOwner = !hasOwner;
                user.IsApproved = !hasOwner;

                // Only try to notify the existing owner if this user is not becoming the owner
                if (hasOwner)
                {
                    // Ensure to include User data when querying the owner
                    var owner = await _dbContext.EntrepriseAdmins
                        .Where(ea => ea.EntrepriseId == entrepriseId.Value && ea.IsOwner)
                        .Include(ea => ea.User) // This includes the User object related to the EntrepriseAdmin
                        .FirstOrDefaultAsync();

                    if (owner != null && owner.User != null)
                    {
                        var emailService = HttpContext.RequestServices.GetService<EmailService>();
                        var subject = "New Entreprise Admin Pending Approval";
                        var body = $@"
                        <html>
                        <head>
                            <style>
                                body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                                .container {{ max-width: 600px; margin: 0 auto; padding: 20px; }}
                                .header {{ background-color: #5b21b6; color: white; padding: 10px 20px; text-align: center; border-radius: 5px 5px 0 0; }}
                                .content {{ padding: 20px; border: 1px solid #ddd; background-color: #faf9ff; }}
                                .footer {{ text-align: center; margin-top: 20px; font-size: 12px; color: #777; }}
                                .admin-details {{ margin: 20px 0; background-color: #f3f4f6; padding: 15px; border-radius: 5px; border-left: 4px solid #5b21b6; }}
                                .button {{ display: inline-block; background-color: #5b21b6; color: white !important; padding: 10px 20px; text-decoration: none; border-radius: 5px; margin-top: 15px; font-weight: bold; transition: all 0.2s ease; }}
                                .button:hover {{ background-color: #7c3aed; }}
                            </style>
                        </head>
                        <body>
                            <div class='container'>
                                <div class='header'>
                                    <h2>New Entreprise Admin Approval</h2>
                                </div>
                                <div class='content'>
                                    <p>Hello {owner.User.FullName},</p>
                                    <p>A new Entreprise Admin has signed up and is pending your approval.</p>
                                    
                                    <div class='admin-details'>
                                        <h3>Admin Details:</h3>
                                        <p><strong>Full Name:</strong> {user.FullName}</p>
                                        <p><strong>Email:</strong> {user.Email}</p>
                                    </div>
                                    
                                    <p>Please review and take appropriate action through your admin dashboard.</p>
                                    <p style='text-align: center;'>
                                        <a href='{_configuration["BaseUrl"] ?? "http://localhost:5173"}/admin/management' class='button'>Go to Admin Dashboard</a>
                                    </p>
                                </div>
                                <div class='footer'>
                                    <p>This is an automated message. Please do not reply directly to this email.</p>
                                </div>
                            </div>
                        </body>
                        </html>";

                        await emailService.SendEmailAsync(owner.User.Email, subject, body);
                    }
                    else
                    {
                        // This should not normally happen since we confirmed hasOwner is true
                        return BadRequest("Owner information could not be retrieved.");
                    }
                }
            }

            _dbContext.Users.Add(user);
            await _dbContext.SaveChangesAsync();

            return Ok(new
            {
                message = user.Role == "EntrepriseAdmin"
                          ? (user.IsApproved ? "User registered successfully. You are now an approved admin."
                                             : "User registered successfully. Waiting for admin approval.")
                          : "User registered successfully."
            });
        }




        // ✅ Login Endpoint
        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginDto model)
        {
            var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Email == model.Email);
            if (user == null || !BCrypt.Net.BCrypt.Verify(model.Password, user.PasswordHash))
                return Unauthorized("Invalid email or password.");

            if (user.Role == "EntrepriseAdmin" && !user.IsApproved)
                return Unauthorized("Your account is pending approval by an admin.");

            user.ApiKey = _apiKeyService.GenerateApiKey();
            user.ApiKeyExpirationDate = DateTime.UtcNow.AddHours(24);
            await _dbContext.SaveChangesAsync();

            return Ok(new { ApiKey = user.ApiKey, UserId = user.Id, Role = user.Role });
        }

        // ✅ Test Authentication (Debugging)
        [HttpGet("test-auth")]
        public IActionResult TestAuth()
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            var role = User.FindFirst(ClaimTypes.Role)?.Value;

            return Ok(new
            {
                Message = "Authentication successful",
                UserId = userId,
                Role = role,
                AllClaims = User.Claims.Select(c => new { Type = c.Type, Value = c.Value }).ToList()
            });
        }

        // ✅ Refresh API Key
        [HttpPost("refresh-key")]
        public async Task<IActionResult> RefreshApiKey()
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId) || !Guid.TryParse(userId, out var userGuid))
            {
                return Unauthorized("Invalid authentication");
            }

            try
            {
                var newApiKey = await _apiKeyService.CreateOrUpdateApiKeyForUserAsync(userGuid);
                return Ok(new { ApiKey = newApiKey });
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"An error occurred: {ex.Message}");
            }
        }
        [HttpGet("me")]
        [Authorize]
        public async Task<IActionResult> GetCurrentUser()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userId, out var parsedUserId))
                return Unauthorized();

            var user = await _dbContext.Users.FindAsync(parsedUserId);
            if (user == null)
                return NotFound();

            var entrepriseAdmin = await _dbContext.EntrepriseAdmins
                .FirstOrDefaultAsync(ea => ea.UserId == parsedUserId);

            return Ok(new
            {
                id = user.Id,
                email = user.Email,
                fullName = user.FullName,
                role = user.Role,
                entrepriseId = user.EntrepriseId, // ✅ Add this line
                isOwner = entrepriseAdmin?.IsOwner ?? false,
                isApproved = entrepriseAdmin?.IsApproved ?? false,
                canManageProducts = entrepriseAdmin?.CanManageProducts ?? false
            });

        }


        [HttpPost("send-verification-code")]
        public async Task<IActionResult> SendVerificationCode([FromBody] EmailDto request)
        {
            var emailService = HttpContext.RequestServices.GetService<EmailService>();

            if (string.IsNullOrWhiteSpace(request.Email))
                return BadRequest("Email is required.");

            // ✅ Check if email already exists in Users (prevent duplicate signups)
            if (_dbContext.Users.Any(u => u.Email == request.Email))
                return BadRequest("This email is already registered.");

            // ✅ Remove any existing verification codes for this email
            var existingCode = _dbContext.VerificationCodes.FirstOrDefault(c => c.Email == request.Email);
            if (existingCode != null) _dbContext.VerificationCodes.Remove(existingCode);

            // ✅ Generate a 6-digit verification code
            var verificationCode = new Random().Next(100000, 999999).ToString();

            var newCode = new VerificationCode
            {
                Email = request.Email,
                Code = verificationCode,
                Expiration = DateTime.UtcNow.AddMinutes(10) // Code expires in 10 min
            };

            _dbContext.VerificationCodes.Add(newCode);
            await _dbContext.SaveChangesAsync();

            // ✅ Send email with the verification code
            var emailSent = await emailService.SendVerificationEmail(request.Email, verificationCode);
            return emailSent ? Ok("Verification code sent.") : StatusCode(500, "Failed to send email.");
        }

        [HttpPost("verify-code")]
        public IActionResult VerifyCode([FromBody] VerifyCodeDto request)
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Code))
                return BadRequest("Email and verification code are required.");

            var codeEntry = _dbContext.VerificationCodes
                .FirstOrDefault(c => c.Email == request.Email && c.Code == request.Code);

            if (codeEntry == null || codeEntry.Expiration < DateTime.UtcNow)
                return BadRequest("Invalid or expired verification code.");

            // ✅ Remove the code from the database after successful verification
            _dbContext.VerificationCodes.Remove(codeEntry);
            _dbContext.SaveChanges();

            return Ok("Verification successful.");
        }

        // ✅ Create Admin (Only accessible by existing admins)
        [HttpPost("create-admin")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> CreateAdmin([FromBody] AdminCreateDto model)
        {
            // Check if email already exists
            if (_dbContext.Users.Any(u => u.Email == model.Email))
            {
                return BadRequest("Email is already in use.");
            }

            // Create new admin user
            var newAdmin = new User
            {
                Id = Guid.NewGuid(),
                FullName = model.FullName,
                Email = model.Email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.Password),
                Role = "Admin",
                ApiKey = _apiKeyService.GenerateApiKey(),
                ApiKeyExpirationDate = DateTime.UtcNow.AddHours(24),
                EntrepriseId = null,
                CreatedAt = DateTime.UtcNow,
                IsApproved = true,
                IsOwner = false
            };

            _dbContext.Users.Add(newAdmin);
            await _dbContext.SaveChangesAsync();

            return Ok(new { message = "Admin created successfully" });
        }

        [HttpPost("forgot-password")]
        public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordDto model)
        {
            if (string.IsNullOrWhiteSpace(model.Email))
                return BadRequest("Email is required.");

            // Find user by email
            var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Email == model.Email);
            if (user == null)
            {
                // For security reasons, don't reveal that the email doesn't exist
                // Instead, return success and don't send any email
                return Ok(new { message = "If your email is registered, you will receive a password reset link." });
            }

            // Remove any existing reset tokens for this user
            var existingTokens = await _dbContext.PasswordResetTokens
                .Where(t => t.Email == model.Email)
                .ToListAsync();

            foreach (var token in existingTokens)
            {
                _dbContext.PasswordResetTokens.Remove(token);
            }

            // Generate a new reset token
            var resetToken = Guid.NewGuid().ToString();

            // Store the token in the database
            var passwordResetToken = new PasswordResetToken
            {
                Id = Guid.NewGuid(),
                Email = model.Email,
                Token = resetToken,
                CreatedAt = DateTime.UtcNow,
                ExpiresAt = DateTime.UtcNow.AddHours(1), // Token expires in 1 hour
                IsUsed = false
            };

            _dbContext.PasswordResetTokens.Add(passwordResetToken);
            await _dbContext.SaveChangesAsync();

            // Send the reset email
            var emailService = HttpContext.RequestServices.GetService<EmailService>();
            if (emailService != null)
            {
                await emailService.SendPasswordResetEmailAsync(model.Email, resetToken, user.FullName);
            }

            return Ok(new { message = "If your email is registered, you will receive a password reset link." });
        }

        [HttpPost("reset-password")]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDto model)
        {
            if (string.IsNullOrWhiteSpace(model.Email) || string.IsNullOrWhiteSpace(model.Token) || string.IsNullOrWhiteSpace(model.NewPassword))
                return BadRequest("Email, token, and new password are required.");

            // Find the reset token
            var resetToken = await _dbContext.PasswordResetTokens
                .FirstOrDefaultAsync(t => t.Email == model.Email && t.Token == model.Token && !t.IsUsed);

            if (resetToken == null || resetToken.ExpiresAt < DateTime.UtcNow)
                return BadRequest("Invalid or expired reset token.");

            // Find the user
            var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Email == model.Email);
            if (user == null)
                return BadRequest("User not found.");

            // Update the password
            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(model.NewPassword);

            // Mark the token as used
            resetToken.IsUsed = true;

            await _dbContext.SaveChangesAsync();

            return Ok(new { message = "Password has been reset successfully." });
        }
    }
}

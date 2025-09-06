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
using EntrepriseModel = PfeNexusApi.Models.Entreprise;
using BCrypt.Net;

namespace PfeNexusApi.Controllers.Entreprise
{
    [Route("api/entreprises")]
    [ApiController]
    public class EntrepriseController : ControllerBase
    {
        private readonly AppDbContext _context;

        public EntrepriseController(AppDbContext context)
        {
            _context = context;
        }

        // ✅ GET: List all enterprises
        [HttpGet]
        public async Task<IActionResult> GetEntreprises()
        {
            // Get the current user ID from the API key if it exists
            Guid? currentUserId = null;
            string apiKey = HttpContext.Request.Headers["X-API-KEY"].FirstOrDefault();
            if (!string.IsNullOrEmpty(apiKey))
            {
                var user = await _context.Users.FirstOrDefaultAsync(u => 
                    u.ApiKey == apiKey && u.ApiKeyExpirationDate > DateTime.UtcNow);
                if (user != null)
                {
                    currentUserId = user.Id;
                }
            }

            var enterprises = await _context.Entreprises
                .AsNoTracking()
                .Include(e => e.EntrepriseAdmins)
                .ThenInclude(ea => ea.User)
                .Include(e => e.Products)
                .Include(e => e.Followers) // Include followers for counting
                .Select(e => new
                {
                    id = e.Id,
                    name = e.Name,
                    email = e.Email,
                    phone = e.Phone,
                    address = e.Address,
                    taxId = e.TaxId,
                    rib = e.Rib,
                    logoUrl = e.LogoUrl,
                    createdAt = e.CreatedAt,
                    followerCount = e.Followers.Count,
                    isFollowedByCurrentUser = currentUserId.HasValue ? e.Followers.Any(f => f.UserId == currentUserId.Value) : false,

                    entrepriseAdmins = e.EntrepriseAdmins.Select(a => new
                    {
                        id = a.Id,
                        userId = a.UserId,
                        createdAt = a.CreatedAt,
                        isOwner = a.IsOwner
                    }).ToList(),

                    products = e.Products.Select(p => new
                    {
                        id = p.Id,
                        name = p.Name,
                        description = p.Description,
                        price = p.Price,
                        stockQuantity = p.StockQuantity
                    }).ToList()
                })
                .ToListAsync();

            return Ok(enterprises);
        }

        // ✅ POST: Create a new enterprise (Only One Per User, Global Admins Don't Own)
        [Authorize(Roles = "Admin,EntrepriseAdmin")]
        [HttpPost]
        public async Task<IActionResult> CreateEntreprise([FromBody] EntrepriseCreateDto dto)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var userRole = User.FindFirstValue(ClaimTypes.Role);

            if (string.IsNullOrEmpty(userId) || !Guid.TryParse(userId, out var parsedUserId))
                return Unauthorized("Invalid user identifier.");

            // ❌ Prevent duplicate entreprise creation by the same user (If EntrepriseAdmin)
            if (userRole == "EntrepriseAdmin")
            {
                bool isAlreadyAdmin = await _context.EntrepriseAdmins.AnyAsync(ea => ea.UserId == parsedUserId);
                if (isAlreadyAdmin)
                    return BadRequest("You are already an admin of an existing entreprise.");
            }

            // ❌ Prevent duplicate entreprise with the same email or tax ID
            bool exists = await _context.Entreprises.AnyAsync(e => e.Email == dto.Email || e.TaxId == dto.TaxId);
            if (exists)
                return BadRequest("An enterprise with the same Email or Tax ID already exists.");

            var enterprise = new EntrepriseModel
            {
                Id = Guid.NewGuid(),
                Name = dto.Name,
                Email = dto.Email,
                Phone = dto.Phone,
                Address = dto.Address,
                TaxId = dto.TaxId,
                Rib = dto.Rib,
                CreatedAt = DateTime.UtcNow,
            };

            _context.Entreprises.Add(enterprise);
            await _context.SaveChangesAsync();

            // ✅ If created by EntrepriseAdmin, make them owner. If created by Admin, no owner.
            if (userRole == "EntrepriseAdmin")
            {
                _context.EntrepriseAdmins.Add(new EntrepriseAdmin
                {
                    Id = Guid.NewGuid(),
                    UserId = parsedUserId,
                    EntrepriseId = enterprise.Id,
                    IsOwner = true, // ✅ Only EntrepriseAdmin creating entreprise becomes owner
                    CreatedAt = DateTime.UtcNow
                });

                await _context.SaveChangesAsync();
            }

            return CreatedAtAction(nameof(GetEntreprises), new
            {
                id = enterprise.Id,
                name = enterprise.Name,
                email = enterprise.Email,
                phone = enterprise.Phone,
                address = enterprise.Address,
                taxId = enterprise.TaxId,
                rib = enterprise.Rib,
                createdAt = enterprise.CreatedAt,
            });
        }

        // ✅ PUT: Update an enterprise (Only Entreprise Owner or Admin)
        [Authorize(Roles = "Admin,EntrepriseAdmin")]
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateEntreprise(Guid id, [FromBody] EntrepriseCreateDto dto)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var userRole = User.FindFirstValue(ClaimTypes.Role);
            
            // Admin can update any enterprise
            if (userRole == "Admin")
            {
                var enterpriseToUpdate = await _context.Entreprises.FindAsync(id);
                if (enterpriseToUpdate == null)
                    return NotFound("Enterprise not found.");

                enterpriseToUpdate.Name = dto.Name;
                enterpriseToUpdate.Email = dto.Email;
                enterpriseToUpdate.Phone = dto.Phone;
                enterpriseToUpdate.Address = dto.Address;
                enterpriseToUpdate.TaxId = dto.TaxId;
                enterpriseToUpdate.Rib = dto.Rib;
                
                // Update logo URL if provided
                if (!string.IsNullOrEmpty(dto.LogoUrl))
                {
                    enterpriseToUpdate.LogoUrl = dto.LogoUrl;
                }

                await _context.SaveChangesAsync();
                return NoContent();
            }
            
            // For EntrepriseAdmin, check if they are the owner
            if (string.IsNullOrEmpty(userId) || !Guid.TryParse(userId, out var parsedUserId))
                return Unauthorized("Invalid user identifier.");

            var entrepriseAdmin = await _context.EntrepriseAdmins.FirstOrDefaultAsync(ea =>
                ea.UserId == parsedUserId && ea.EntrepriseId == id);

            if (entrepriseAdmin == null || !entrepriseAdmin.IsOwner)
                return Unauthorized("Only the entreprise owner can update the entreprise.");

            var enterprise = await _context.Entreprises.FindAsync(id);
            if (enterprise == null)
                return NotFound("Enterprise not found.");

            enterprise.Name = dto.Name;
            enterprise.Email = dto.Email;
            enterprise.Phone = dto.Phone;
            enterprise.Address = dto.Address;
            enterprise.TaxId = dto.TaxId;
            enterprise.Rib = dto.Rib;
            
            // Update logo URL if provided
            if (!string.IsNullOrEmpty(dto.LogoUrl))
            {
                enterprise.LogoUrl = dto.LogoUrl;
            }

            await _context.SaveChangesAsync();
            return NoContent();
        }

        // ✅ DELETE: Delete an enterprise (Only Entreprise Owner)
        [Authorize(Roles = "EntrepriseAdmin")]
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteEntreprise(Guid id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId) || !Guid.TryParse(userId, out var parsedUserId))
                return Unauthorized("Invalid user identifier.");

            var entrepriseAdmin = await _context.EntrepriseAdmins.FirstOrDefaultAsync(ea =>
                ea.UserId == parsedUserId && ea.EntrepriseId == id);

            if (entrepriseAdmin == null || !entrepriseAdmin.IsOwner)
                return Unauthorized("Only the entreprise owner can delete the entreprise.");

            var enterprise = await _context.Entreprises.FindAsync(id);
            if (enterprise == null)
                return NotFound("Enterprise not found.");

            _context.Entreprises.Remove(enterprise);
            await _context.SaveChangesAsync();
            return NoContent();
        }
        // ✅ ENTREPRISE OWNER: Approve another EntrepriseAdmin
        [Authorize(Roles = "EntrepriseAdmin")]
        [HttpPost("approve-admin/{userId}")]
        public async Task<IActionResult> ApproveEntrepriseAdminByOwner(Guid userId)
        {
            var ownerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(ownerId) || !Guid.TryParse(ownerId, out var parsedOwnerId))
                return Unauthorized("Invalid user identifier.");

            // ✅ Ensure the user is an ENTREPRISE OWNER (not just an EntrepriseAdmin)
            var owner = await _context.Users
                .FirstOrDefaultAsync(u => u.Id == parsedOwnerId && u.IsOwner);

            if (owner == null || !owner.IsApproved)
                return Forbid("Only enterprise owners can approve admins.");

            // ✅ Find the user to be approved
            var user = await _context.Users.FindAsync(userId);
            if (user == null || user.EntrepriseId != owner.EntrepriseId)
                return NotFound("User not found in this enterprise.");

            // ✅ Approve the user
            user.IsApproved = true;
            await _context.SaveChangesAsync();

            return Ok("EntrepriseAdmin approved successfully.");
        }

        // ✅ POST: Add an additional admin (Only Entreprise Owner)
        [Authorize(Roles = "Admin,EntrepriseAdmin")]
        [HttpPost("{entrepriseId}/add-admin")]
        public async Task<IActionResult> AddAdminToEntreprise(Guid entrepriseId, [FromBody] AddAdminRequest request)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId) || !Guid.TryParse(userId, out var parsedUserId))
                return Unauthorized("Invalid user identifier.");

            var requestingAdmin = await _context.EntrepriseAdmins.FirstOrDefaultAsync(ea =>
                ea.UserId == parsedUserId && ea.EntrepriseId == entrepriseId);

            if (requestingAdmin == null || !requestingAdmin.IsOwner)
                return Unauthorized("Only the entreprise owner can add admins.");

            // ❌ Prevent duplicate admin entries
            bool alreadyAdmin = await _context.EntrepriseAdmins.AnyAsync(ea =>
                ea.UserId == request.UserId && ea.EntrepriseId == entrepriseId);

            if (alreadyAdmin)
                return BadRequest("This user is already an admin of this entreprise.");

            _context.EntrepriseAdmins.Add(new EntrepriseAdmin
            {
                Id = Guid.NewGuid(),
                UserId = request.UserId,
                EntrepriseId = entrepriseId,
                CreatedAt = DateTime.UtcNow,
                IsOwner = false // New admins are not owners
            });

            await _context.SaveChangesAsync();
            return Ok("Admin added successfully.");
        }

        // ✅ Admin Only: Create an enterprise with owner account
        [HttpPost("with-owner")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> CreateEntrepriseWithOwner([FromBody] EnterpriseWithOwnerCreateDto dto)
        {
            // Ensure the request is from an Admin
            var userRole = User.FindFirstValue(ClaimTypes.Role);
            if (userRole != "Admin")
                return Forbid("Only administrators can create enterprises with owners.");

            // Prevent duplicate entreprise with the same email or tax ID
            bool enterpriseExists = await _context.Entreprises.AnyAsync(e => e.Email == dto.Email || e.TaxId == dto.TaxId);
            if (enterpriseExists)
                return BadRequest("An enterprise with the same Email or Tax ID already exists.");

            // Check if owner email is already in use
            bool ownerExists = await _context.Users.AnyAsync(u => u.Email == dto.OwnerEmail);
            if (ownerExists)
                return BadRequest("A user with this email already exists.");

            // Create the enterprise
            var enterprise = new EntrepriseModel
            {
                Id = Guid.NewGuid(),
                Name = dto.Name,
                Email = dto.Email,
                Phone = dto.Phone,
                Address = dto.Address,
                TaxId = dto.TaxId,
                Rib = dto.Rib,
                LogoUrl = !string.IsNullOrEmpty(dto.LogoUrl) ? dto.LogoUrl : "/default-enterprise-logo.png",
                CreatedAt = DateTime.UtcNow,
            };

            _context.Entreprises.Add(enterprise);
            await _context.SaveChangesAsync();

            // Generate password hash for the owner
            string passwordHash = BCrypt.Net.BCrypt.HashPassword(dto.OwnerPassword);

            // Create API key for the owner
            var apiKey = Guid.NewGuid().ToString();
            
            // Create the owner user account
            var ownerUser = new User
            {
                Id = Guid.NewGuid(),
                FullName = dto.OwnerFullName,
                Email = dto.OwnerEmail,
                PasswordHash = passwordHash,
                Role = "EntrepriseAdmin",
                EntrepriseId = enterprise.Id,
                ApiKey = apiKey,
                ApiKeyExpirationDate = DateTime.UtcNow.AddDays(30),
                CreatedAt = DateTime.UtcNow,
                IsApproved = true, // Automatically approve the owner
                IsOwner = true     // Mark as enterprise owner
            };

            _context.Users.Add(ownerUser);
            await _context.SaveChangesAsync();

            // Add the owner to EntrepriseAdmin table
            _context.EntrepriseAdmins.Add(new EntrepriseAdmin
            {
                Id = Guid.NewGuid(),
                UserId = ownerUser.Id,
                EntrepriseId = enterprise.Id,
                IsOwner = true,
                IsApproved = true,
                CreatedAt = DateTime.UtcNow,
                CanManageProducts = true // Owner can manage products by default
            });

            await _context.SaveChangesAsync();

            return CreatedAtAction(nameof(GetEntreprises), new
            {
                enterprise = new {
                    id = enterprise.Id,
                    name = enterprise.Name,
                    email = enterprise.Email,
                    phone = enterprise.Phone,
                    address = enterprise.Address,
                    taxId = enterprise.TaxId,
                    rib = enterprise.Rib,
                    logoUrl = enterprise.LogoUrl,
                    createdAt = enterprise.CreatedAt,
                },
                owner = new {
                    id = ownerUser.Id,
                    fullName = ownerUser.FullName,
                    email = ownerUser.Email
                }
            });
        }

        [HttpGet("{id}")]
        [AllowAnonymous] // Allow anonymous access to view enterprise details
        public async Task<IActionResult> GetEntrepriseById(Guid id)
        {
            // Get the current user ID from the API key if it exists
            Guid? currentUserId = null;
            string apiKey = HttpContext.Request.Headers["X-API-KEY"].FirstOrDefault();
            if (!string.IsNullOrEmpty(apiKey))
            {
                var user = await _context.Users.FirstOrDefaultAsync(u => 
                    u.ApiKey == apiKey && u.ApiKeyExpirationDate > DateTime.UtcNow);
                if (user != null)
                {
                    currentUserId = user.Id;
                }
            }

            var entreprise = await _context.Entreprises
                .Include(e => e.EntrepriseAdmins)
                    .ThenInclude(admin => admin.User)
                .Include(e => e.Followers) // Include followers for counting
                .FirstOrDefaultAsync(e => e.Id == id);

            if (entreprise == null)
                return NotFound("Entreprise not found.");

            // Identify the owner
            var owner = entreprise.EntrepriseAdmins
                .FirstOrDefault(a => a.IsOwner)?.User;

            var admins = entreprise.EntrepriseAdmins
                .Where(a => !a.IsOwner)
                .Select(a => new {
                    id = a.User.Id,
                    fullName = a.User.FullName,
                    email = a.User.Email
                }).ToList();

            // Get follower count
            int followerCount = entreprise.Followers?.Count ?? 0;

            // Check if current user is following this enterprise
            bool isFollowedByCurrentUser = false;
            if (currentUserId.HasValue)
            {
                isFollowedByCurrentUser = entreprise.Followers?.Any(f => f.UserId == currentUserId.Value) ?? false;
            }

            var result = new
            {
                id = entreprise.Id,
                name = entreprise.Name,
                email = entreprise.Email,
                phone = entreprise.Phone,
                address = entreprise.Address,
                taxId = entreprise.TaxId,
                rib = entreprise.Rib,
                logoUrl = entreprise.LogoUrl,
                createdAt = entreprise.CreatedAt,
                followerCount = followerCount,
                isFollowedByCurrentUser = isFollowedByCurrentUser,

                owner = owner == null ? null : new {
                    id = owner.Id,
                    fullName = owner.FullName,
                    email = owner.Email
                },

                admins = admins
            };

            return Ok(result);
        }
    }

    public class AddAdminRequest
    {
        public Guid UserId { get; set; }
    }
}
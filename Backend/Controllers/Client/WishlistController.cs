using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Models;
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace PfeNexusApi.Controllers.Client
{
    [Route("api/wishlist")]
    [ApiController]
    public class WishlistController : ControllerBase
    {
        private readonly AppDbContext _context;

        public WishlistController(AppDbContext context)
        {
            _context = context;
        }

        // ✅ Get Wishlist for Logged-in User
        [HttpGet]
        public async Task<IActionResult> GetWishlist()
        {
            var userIdStr = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (!Guid.TryParse(userIdStr, out Guid userId)) // ✅ Ensure UserId is GUID
                return Unauthorized("Invalid user.");

            var wishlistItems = await _context.Wishlist
                .Where(w => w.UserId == userId) // ✅ Ensure correct type
                .Include(w => w.Product)
                .ThenInclude(p => p.Entreprise)
                .Select(w => new
                {
                    id = w.Product.Id,
                    name = w.Product.Name,
                    description = w.Product.Description,
                    price = w.Product.Price,
                    imageUrls = w.Product.ImageUrls,
                    entreprise = new
                    {
                        id = w.Product.Entreprise.Id,
                        name = w.Product.Entreprise.Name
                    }
                })
                .ToListAsync(); // ✅ Ensure we return a **list**

            return Ok(wishlistItems); // ✅ Returns an array, NOT an object
        }



        [HttpPost("{productId}")]
        public async Task<IActionResult> AddToWishlist(Guid productId) // ✅ Ensure ProductId is GUID
        {
            var userIdStr = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (!Guid.TryParse(userIdStr, out Guid userId)) // ✅ Ensure UserId is GUID
                return Unauthorized("Invalid user.");

            var product = await _context.Products.FindAsync(productId);
            if (product == null) return NotFound("Product not found.");

            bool alreadyExists = await _context.Wishlist.AnyAsync(w => w.UserId == userId && w.ProductId == productId);
            if (alreadyExists) return BadRequest("Product already in wishlist.");

            var wishlistItem = new WishlistItem
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                ProductId = productId
            };

            _context.Wishlist.Add(wishlistItem);
            await _context.SaveChangesAsync();

            return Ok(new { message = "Added to wishlist" });
        }


        // ✅ Remove Product from Wishlist
        [HttpDelete("{productId}")]
        public async Task<IActionResult> RemoveFromWishlist(Guid productId)
        {
            var userIdStr = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdStr, out Guid userId))
                return Unauthorized("Invalid user.");

            var wishlistItem = await _context.Wishlist.FirstOrDefaultAsync(w => w.UserId == userId && w.ProductId == productId);
            if (wishlistItem == null) return NotFound("Product not in wishlist.");

            _context.Wishlist.Remove(wishlistItem);
            await _context.SaveChangesAsync();

            return Ok(new { message = "Removed from wishlist" });
        }
    }
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.DTO;
using PfeNexusApi.DTOs;
using PfeNexusApi.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PfeNexusApi.Controllers.Client
{
    [Authorize]
    [Route("api/[controller]")]
    [ApiController]
    public class CartController : ControllerBase
    {
        private readonly AppDbContext _context;

        public CartController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<CartUserDTO>>> GetCarts()
        {
            try
            {
                Console.WriteLine("Fetching all carts...");
                
                var carts = await _context.Carts
                    .AsNoTracking()
                    .Where(c => c.UserId != Guid.Empty) // Filter out carts with empty UserId
                    .Select(c => new CartUserDTO
                    {
                        UserId = c.UserId
                    })
                    .ToListAsync();

                Console.WriteLine($"Successfully retrieved {carts.Count} carts");
                return Ok(carts);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error fetching carts: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                
                if (ex.InnerException != null)
                {
                    Console.WriteLine($"Inner exception: {ex.InnerException.Message}");
                }
                
                return StatusCode(500, "An error occurred while fetching carts. Check server logs for details.");
            }
        }

        // GET: api/cart/{id}
        [HttpGet("{id}")]
        public async Task<ActionResult<CartUserDTO>> GetCart(Guid id)
        {
            var cart = await _context.Carts.FirstOrDefaultAsync(c => c.CartId == id);
            if (cart == null)
                return NotFound();

            return Ok(new CartUserDTO
            {
                UserId = cart.UserId
            });
        }

        // POST: api/cart
        // POST: api/cart
        [HttpPost]
        public async Task<ActionResult<CartDTO>> CreateCart(CartDTO cartDTO)
        {
            var existingCart = await _context.Carts.FirstOrDefaultAsync(c => c.UserId == cartDTO.UserId);
            if (existingCart != null)
                return Conflict("User already has a cart.");

            var cart = new Cart
            {
                CartId = Guid.NewGuid(),
                UserId = cartDTO.UserId,
                CreatedAt = DateTime.UtcNow
            };

            _context.Carts.Add(cart);
            await _context.SaveChangesAsync();

            return Ok(new { message = "Cart created successfully." });
        }

        // DELETE: api/cart/{id}
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteCart(Guid id)
        {
            var cart = await _context.Carts.FindAsync(id);
            if (cart == null)
            {
                return NotFound();
            }

            _context.Carts.Remove(cart);
            await _context.SaveChangesAsync();

            return NoContent();
        }

        // GET: api/cart/user/{userId}
        [HttpGet("user/{userId}")]
        public async Task<ActionResult<CartUserDTO>> GetCartByUserId(Guid userId)
        {
            try
            {
                Console.WriteLine($"Fetching cart for user {userId}");
                
                if (userId == Guid.Empty)
                {
                    Console.WriteLine("Invalid user ID: empty GUID");
                    return BadRequest("Invalid user ID");
                }
                
                var cart = await _context.Carts
                    .Include(c => c.CartItems)
                    .ThenInclude(ci => ci.Product)
                    .FirstOrDefaultAsync(c => c.UserId == userId);
                    
                if (cart == null)
                {
                    Console.WriteLine($"No cart found for user {userId}, creating a new one");
                    
                    // Create a new cart for the user
                    cart = new Cart
                    {
                        CartId = Guid.NewGuid(),
                        UserId = userId,
                        CreatedAt = DateTime.UtcNow
                    };
                    
                    _context.Carts.Add(cart);
                    await _context.SaveChangesAsync();
                    
                    Console.WriteLine($"New cart created for user {userId} with ID {cart.CartId}");
                }
                else
                {
                    Console.WriteLine($"Found cart with ID {cart.CartId} containing {cart.CartItems.Count} items");
                }

                var cartItems = cart.CartItems.Select(ci => new CartItemDTO
                {
                    CartItemId = ci.CartItemId,
                    ProductId = ci.ProductId,
                    ProductName = ci.Product?.Name ?? "Unknown Product",
                    ImageUrl = ci.Product?.ImageUrls != null && ci.Product.ImageUrls.Length > 0 
                        ? ci.Product.ImageUrls[0] 
                        : null,
                    UnitPrice = ci.UnitPrice,
                    Quantity = ci.Quantity
                }).ToList();

                decimal totalPrice = cartItems.Sum(ci => ci.UnitPrice * ci.Quantity);

                return Ok(new
                {
                    cartId = cart.CartId,
                    userId = cart.UserId,
                    items = cartItems,
                    itemCount = cartItems.Count,
                    totalPrice = totalPrice
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error fetching cart for user {userId}: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                
                if (ex.InnerException != null)
                {
                    Console.WriteLine($"Inner exception: {ex.InnerException.Message}");
                }
                
                return StatusCode(500, "An error occurred while fetching the cart. Check server logs for details.");
            }
        }
    }
}

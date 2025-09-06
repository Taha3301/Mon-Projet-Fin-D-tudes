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
    [Route("api/[controller]")]
    [ApiController]
    public class CartItemController : ControllerBase
    {
        private readonly AppDbContext _context;

        public CartItemController(AppDbContext context)
        {
            _context = context;
        }

        // GET: api/cartitem
        [HttpGet("by-cart/{cartId}")]
        public async Task<ActionResult<IEnumerable<CartItemDTO>>> GetItemsByCart(Guid cartId)
        {
            var items = await _context.CartItems
                .Include(ci => ci.Product)
                .Where(ci => ci.CartId == cartId)
                .Select(ci => new CartItemDTO
                {
                    CartItemId = ci.CartItemId,
                    CartId = ci.CartId,
                    ProductId = ci.ProductId,
                    ProductName = ci.Product.Name,
                    ImageUrl = ci.Product.ImageUrls.Length > 0 ? ci.Product.ImageUrls[0] : string.Empty,
                    Quantity = ci.Quantity,
                    UnitPrice = ci.UnitPrice
                })
                .ToListAsync();

            return Ok(items);
        }


        // GET: api/cartitem/{id}
        [HttpGet("{id}")]
        public async Task<ActionResult<CartItemDTO>> GetCartItem(Guid id)
        {
            var cartItem = await _context.CartItems
                .Include(ci => ci.Cart)
                .Include(ci => ci.Product)
                .Where(ci => ci.CartItemId == id)
                .FirstOrDefaultAsync();

            if (cartItem == null)
            {
                return NotFound();
            }

            return Ok(new CartItemDTO
            {
                CartItemId = cartItem.CartItemId,
                CartId = cartItem.CartId,
                ProductId = cartItem.ProductId,
                Quantity = cartItem.Quantity,
                UnitPrice = cartItem.UnitPrice
            });
        }

        // POST: api/cartitem
        [HttpPost]
        [Route("")]  // Explicitly define empty route to match the controller route
        public async Task<ActionResult<CartItemResponseDTO>> CreateCartItem([FromBody] CartItemCreateDTO dto)
        {
            try
            {
                Console.WriteLine("**************** CREATE CART ITEM START ******************");
                Console.WriteLine($"Received POST request to api/CartItem with data: ProductId={dto.ProductId}, Quantity={dto.Quantity}");
                Console.WriteLine($"Full Request Path: {Request.Path}, Method: {Request.Method}");
                Console.WriteLine($"Controller: {ControllerContext.ActionDescriptor.ControllerName}, Action: {ControllerContext.ActionDescriptor.ActionName}");
                
                if (!Request.Headers.TryGetValue("X-API-KEY", out var apiKeyHeader))
                {
                    Console.WriteLine("Request missing API key");
                    return Unauthorized("Missing API key.");
                }

                var apiKey = apiKeyHeader.ToString();
                Console.WriteLine($"API Key: {apiKey.Substring(0, Math.Min(apiKey.Length, 5))}...");

                var user = await _context.Users.FirstOrDefaultAsync(u => u.ApiKey == apiKey);
                if (user == null)
                {
                    Console.WriteLine("User not found for API key");
                    return Unauthorized("Invalid API key.");
                }
                
                if (user.ApiKeyExpirationDate < DateTime.UtcNow)
                {
                    Console.WriteLine($"API key expired at {user.ApiKeyExpirationDate}");
                    return Unauthorized("Expired API key.");
                }

                Console.WriteLine($"User authenticated: {user.Id} ({user.FullName})");
                var userId = user.Id;

                var cart = await _context.Carts.FirstOrDefaultAsync(c => c.UserId == userId);
                if (cart == null)
                {
                    Console.WriteLine($"No cart found for user {userId}, creating new cart");
                    // Create a cart if one doesn't exist
                    cart = new Cart
                    {
                        CartId = Guid.NewGuid(),
                        UserId = userId,
                        CreatedAt = DateTime.UtcNow
                    };
                    _context.Carts.Add(cart);
                    await _context.SaveChangesAsync();
                    Console.WriteLine($"Created new cart with ID {cart.CartId}");
                }
                else
                {
                    Console.WriteLine($"Found existing cart with ID {cart.CartId}");
                }

                var product = await _context.Products.FindAsync(dto.ProductId);
                if (product == null)
                {
                    Console.WriteLine($"Product not found with ID {dto.ProductId}");
                    return BadRequest("Invalid product");
                }

                Console.WriteLine($"Found product: {product.Name}, Price: {product.Price}");

                // Check if item already exists in cart
                var existingItem = await _context.CartItems
                    .FirstOrDefaultAsync(ci => ci.CartId == cart.CartId && ci.ProductId == dto.ProductId);

                if (existingItem != null)
                {
                    Console.WriteLine($"Product already in cart, REPLACING quantity from {existingItem.Quantity} to {dto.Quantity}");
                    // Update existing item with the new quantity instead of adding to it
                    existingItem.Quantity = dto.Quantity;
                    _context.Entry(existingItem).State = EntityState.Modified;
                    await _context.SaveChangesAsync();

                    return Ok(new CartItemResponseDTO
                    {
                        CartItemId = existingItem.CartItemId,
                        ProductId = existingItem.ProductId,
                        Quantity = existingItem.Quantity,
                        UnitPrice = existingItem.UnitPrice,
                        ProductName = product.Name
                    });
                }
                
                // Create new cart item
                var cartItem = new CartItem
                {
                    CartItemId = Guid.NewGuid(),
                    CartId = cart.CartId,
                    ProductId = dto.ProductId,
                    Quantity = dto.Quantity,
                    UnitPrice = product.Discount.HasValue && product.Discount > 0 
                        ? product.Price * (1 - (product.Discount.Value / 100)) 
                        : product.Price
                };

                Console.WriteLine($"Creating new cart item with ID {cartItem.CartItemId}");
                if (product.Discount.HasValue && product.Discount > 0)
                {
                    Console.WriteLine($"Applied discount of {product.Discount}%: Original price: {product.Price}, Discounted price: {cartItem.UnitPrice}");
                }
                _context.CartItems.Add(cartItem);
                await _context.SaveChangesAsync();
                Console.WriteLine("Cart item saved successfully");

                return Ok(new CartItemResponseDTO
                {
                    CartItemId = cartItem.CartItemId,
                    ProductId = cartItem.ProductId,
                    Quantity = cartItem.Quantity,
                    UnitPrice = cartItem.UnitPrice,
                    ProductName = product.Name
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine("**************** CREATE CART ITEM ERROR ******************");
                Console.WriteLine($"Error in CreateCartItem: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                
                if (ex.InnerException != null)
                {
                    Console.WriteLine($"Inner exception: {ex.InnerException.Message}");
                }
                
                return StatusCode(500, "An error occurred while adding item to cart");
            }
            finally
            {
                Console.WriteLine("**************** CREATE CART ITEM END ******************");
            }
        }



        // PUT: api/cartitem/{id}
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateCartItem(Guid id, CartItemDTO cartItemDTO)
        {
            var cartItem = await _context.CartItems
                .Include(ci => ci.Product)
                .FirstOrDefaultAsync(ci => ci.CartItemId == id);
                
            if (cartItem == null)
            {
                return NotFound();
            }

            // Update quantity
            cartItem.Quantity = cartItemDTO.Quantity;
            
            // If unitPrice is provided in the DTO, use it, otherwise recalculate based on product price and discount
            if (cartItemDTO.UnitPrice > 0)
            {
                cartItem.UnitPrice = cartItemDTO.UnitPrice;
            }
            else if (cartItem.Product != null)
            {
                // Apply discount if available
                cartItem.UnitPrice = cartItem.Product.Discount.HasValue && cartItem.Product.Discount > 0
                    ? cartItem.Product.Price * (1 - (cartItem.Product.Discount.Value / 100))
                    : cartItem.Product.Price;
                    
                if (cartItem.Product.Discount.HasValue && cartItem.Product.Discount > 0)
                {
                    Console.WriteLine($"Applied discount of {cartItem.Product.Discount}%: Original price: {cartItem.Product.Price}, Discounted price: {cartItem.UnitPrice}");
                }
            }

            _context.Entry(cartItem).State = EntityState.Modified;
            await _context.SaveChangesAsync();

            return NoContent();
        }

        // DELETE: api/cartitem/{id}
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteCartItem(Guid id)
        {
            var cartItem = await _context.CartItems.FindAsync(id);
            if (cartItem == null)
            {
                return NotFound();
            }

            _context.CartItems.Remove(cartItem);
            await _context.SaveChangesAsync();

            return NoContent();
        }
        // DELETE: api/cartitem/by-cart/{cartId}
        [HttpDelete("by-cart/{cartId}")]
        public async Task<IActionResult> DeleteCartItemsByCartId(Guid cartId)
        {
            var items = await _context.CartItems
                .Where(ci => ci.CartId == cartId)
                .ToListAsync();

            if (!items.Any())
                return NotFound("No cart items found for this cart.");

            _context.CartItems.RemoveRange(items);
            await _context.SaveChangesAsync();

            return Ok("All cart items deleted successfully.");
        }

    }
}

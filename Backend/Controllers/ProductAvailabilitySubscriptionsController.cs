using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Models;
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace PfeNexusApi.Controllers
{
    // Simple DTO for subscription requests
    public class SubscriptionRequestDto
    {
        public Guid ProductId { get; set; }
        public Guid UserId { get; set; }
    }

    [ApiController]
    [Route("api/[controller]")]
    public class ProductAvailabilitySubscriptionsController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ILogger<ProductAvailabilitySubscriptionsController> _logger;

        public ProductAvailabilitySubscriptionsController(AppDbContext context, ILogger<ProductAvailabilitySubscriptionsController> logger)
        {
            _context = context;
            _logger = logger;
        }

        // GET: api/ProductAvailabilitySubscriptions/check
        [HttpGet("check")]
        [Authorize]
        public async Task<IActionResult> CheckSubscription([FromQuery] Guid productId, [FromQuery] Guid userId)
        {
            // Validate input
            if (productId == Guid.Empty || userId == Guid.Empty)
            {
                return BadRequest(new { message = "ProductId and UserId are required" });
            }

            // Check if an active subscription exists (not notified)
            var subscription = await _context.ProductAvailabilitySubscriptions
                .FirstOrDefaultAsync(s => s.ProductId == productId && s.UserId == userId && !s.IsNotified);

            return Ok(new { isSubscribed = subscription != null });
        }

        // POST: api/ProductAvailabilitySubscriptions
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> Subscribe([FromBody] SubscriptionRequestDto request)
        {
            // Validate input and log details
            if (request == null)
            {
                Console.WriteLine("Error: Request object is null");
                return BadRequest(new { message = "Subscription data is required" });
            }
            
            Console.WriteLine($"Received subscription request - ProductId: {request.ProductId}, UserId: {request.UserId}");
            
            if (request.ProductId == Guid.Empty)
            {
                Console.WriteLine("Error: ProductId is empty");
                return BadRequest(new { message = "ProductId is required" });
            }
            
            if (request.UserId == Guid.Empty)
            {
                Console.WriteLine("Error: UserId is empty");
                return BadRequest(new { message = "UserId is required" });
            }

            try
            {
                // Check if product exists
                var product = await _context.Products.FindAsync(request.ProductId);
                if (product == null)
                {
                    Console.WriteLine($"Error: Product with ID {request.ProductId} not found");
                    return NotFound(new { message = "Product not found" });
                }
                Console.WriteLine($"Product found: {product.Name} (ID: {product.Id})");

                // Check if product is actually out of stock
                if (product.StockQuantity > 0)
                {
                    return BadRequest(new { message = "Product is currently in stock" });
                }

                // Check if user exists
                var user = await _context.Users.FindAsync(request.UserId);
                if (user == null)
                {
                    Console.WriteLine($"Error: User with ID {request.UserId} not found");
                    return NotFound(new { message = "User not found" });
                }
                Console.WriteLine($"User found: {user.FullName} (ID: {user.Id})");

                // Check if subscription already exists
                var existingSubscription = await _context.ProductAvailabilitySubscriptions
                    .FirstOrDefaultAsync(s => s.ProductId == request.ProductId && s.UserId == request.UserId);
                
                if (existingSubscription != null)
                {
                    // If subscription exists but was already notified, reset it
                    if (existingSubscription.IsNotified)
                    {
                        existingSubscription.IsNotified = false;
                        existingSubscription.CreatedAt = DateTime.UtcNow;
                        await _context.SaveChangesAsync();
                        return Ok(new { message = "Subscription renewed" });
                    }
                    
                    Console.WriteLine($"Subscription already exists for User {request.UserId} and Product {request.ProductId}");
                    return Conflict(new { message = "Subscription already exists" });
                }

                // Create new subscription
                var newSubscription = new ProductAvailabilitySubscription
                {
                    ProductId = request.ProductId,
                    UserId = request.UserId,
                    IsNotified = false,
                    CreatedAt = DateTime.UtcNow
                };

                _context.ProductAvailabilitySubscriptions.Add(newSubscription);
                await _context.SaveChangesAsync();
                Console.WriteLine($"New subscription created with ID: {newSubscription.Id}");

                return CreatedAtAction(nameof(CheckSubscription), 
                    new { productId = newSubscription.ProductId, userId = newSubscription.UserId }, 
                    newSubscription);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in Subscribe: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                return StatusCode(500, new { message = "An error occurred while processing the subscription" });
            }
        }

        // DELETE: api/ProductAvailabilitySubscriptions?productId=XXX&userId=YYY
        [HttpDelete]
        [Authorize]
        public async Task<IActionResult> Unsubscribe([FromQuery] Guid productId, [FromQuery] Guid userId)
        {
            // Validate input
            if (productId == Guid.Empty || userId == Guid.Empty)
            {
                return BadRequest(new { message = "ProductId and UserId are required" });
            }

            // Find subscription
            var subscription = await _context.ProductAvailabilitySubscriptions
                .FirstOrDefaultAsync(s => s.ProductId == productId && s.UserId == userId);

            if (subscription == null)
            {
                return NotFound(new { message = "Subscription not found" });
            }

            // Remove subscription
            _context.ProductAvailabilitySubscriptions.Remove(subscription);
            await _context.SaveChangesAsync();

            return Ok(new { message = "Subscription removed successfully" });
        }
        
        // PUT: api/ProductAvailabilitySubscriptions/reset-for-product/{productId}
        [HttpPut("reset-for-product/{productId}")]
        [Authorize(Roles = "EntrepriseAdmin")]
        public async Task<IActionResult> ResetNotificationsForProduct(Guid productId)
        {
            try
            {
                // Check if product exists
                var product = await _context.Products.FindAsync(productId);
                if (product == null)
                {
                    return NotFound(new { message = "Product not found" });
                }
                
                // Reset all notifications for this product
                var subscriptions = await _context.ProductAvailabilitySubscriptions
                    .Where(s => s.ProductId == productId && s.IsNotified)
                    .ToListAsync();
                
                _logger.LogInformation($"Resetting {subscriptions.Count} notifications for product {productId}");
                
                foreach (var subscription in subscriptions)
                {
                    subscription.IsNotified = false;
                }
                
                await _context.SaveChangesAsync();
                
                return Ok(new { message = $"Reset {subscriptions.Count} notifications for product {productId}" });
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error resetting notifications: {ex.Message}");
                return StatusCode(500, new { message = "An error occurred while resetting notifications" });
            }
        }
    }
} 
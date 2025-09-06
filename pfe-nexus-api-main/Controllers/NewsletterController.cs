using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.DTO;
using PfeNexusApi.Models;
using PfeNexusApi.Services;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace PfeNexusApi.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class NewsletterController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly EmailService _emailService;
        private readonly ILogger<NewsletterController> _logger;

        public NewsletterController(AppDbContext context, EmailService emailService, ILogger<NewsletterController> logger)
        {
            _context = context;
            _emailService = emailService;
            _logger = logger;
        }

        [HttpPost("subscribe")]
        public async Task<IActionResult> Subscribe([FromBody] NewsletterSubscriptionDto dto)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return BadRequest(ModelState);
                }

                // Check if email is already subscribed
                var existingSubscription = await _context.Newsletters.FirstOrDefaultAsync(n => n.Email == dto.Email);
                if (existingSubscription != null)
                {
                    // If already subscribed but inactive, reactivate it
                    if (!existingSubscription.IsActive)
                    {
                        existingSubscription.IsActive = true;
                        await _context.SaveChangesAsync();
                    }
                    
                    // Get products for welcome email
                    var newProducts = await GetLatestProducts(3);
                    var discountedProducts = await GetTopDiscountedProducts(2);
                    
                    // Send welcome email
                    await _emailService.SendNewsletterWelcomeEmailAsync(dto.Email, newProducts, discountedProducts);
                    
                    return Ok(new { message = "You're now subscribed to our newsletter!" });
                }

                // Create new subscription
                var subscription = new Newsletter
                {
                    Email = dto.Email
                };

                _context.Newsletters.Add(subscription);
                await _context.SaveChangesAsync();

                // Get products for welcome email
                var latestProducts = await GetLatestProducts(3);
                var hotPromotions = await GetTopDiscountedProducts(2);
                
                // Send welcome email
                await _emailService.SendNewsletterWelcomeEmailAsync(dto.Email, latestProducts, hotPromotions);

                return Ok(new { message = "You're now subscribed to our newsletter!" });
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error subscribing to newsletter: {ex.Message}");
                return StatusCode(500, new { message = "An error occurred while processing your request." });
            }
        }

        [HttpPost("unsubscribe")]
        public async Task<IActionResult> UnsubscribeByEmail([FromQuery] string email)
        {
            try
            {
                if (string.IsNullOrEmpty(email))
                {
                    return BadRequest(new { message = "Email is required." });
                }

                var subscription = await _context.Newsletters.FirstOrDefaultAsync(n => n.Email == email);
                if (subscription == null)
                {
                    return NotFound(new { message = "Email not found in our subscribers list." });
                }

                // If already inactive, just return success
                if (!subscription.IsActive)
                {
                    return Ok(new { message = "You're already unsubscribed from our newsletter." });
                }

                // Set as inactive
                subscription.IsActive = false;
                await _context.SaveChangesAsync();
                
                // Send unsubscribe confirmation email
                await _emailService.SendUnsubscribeConfirmationEmailAsync(email);

                return Ok(new { message = "You've been unsubscribed from our newsletter." });
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error unsubscribing from newsletter: {ex.Message}");
                return StatusCode(500, new { message = "An error occurred while processing your request." });
            }
        }

        // Original token-based unsubscribe method
        [HttpPost("unsubscribe/{token}")]
        public async Task<IActionResult> Unsubscribe(string token)
        {
            try
            {
                var subscription = await _context.Newsletters.FirstOrDefaultAsync(n => n.UnsubscribeToken == token);
                if (subscription == null)
                {
                    return NotFound(new { message = "Subscription not found." });
                }

                subscription.IsActive = false;
                await _context.SaveChangesAsync();
                
                // Send unsubscribe confirmation email
                await _emailService.SendUnsubscribeConfirmationEmailAsync(subscription.Email);

                return Ok(new { message = "You've been unsubscribed from our newsletter." });
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error unsubscribing from newsletter: {ex.Message}");
                return StatusCode(500, new { message = "An error occurred while processing your request." });
            }
        }

        // Helper method to get latest products
        private async Task<List<Product>> GetLatestProducts(int count)
        {
            return await _context.Products
                .OrderByDescending(p => p.CreatedAt)
                .Take(count)
                .ToListAsync();
        }

        // Helper method to get top discounted products
        private async Task<List<Product>> GetTopDiscountedProducts(int count)
        {
            return await _context.Products
                .Where(p => p.Discount.HasValue && p.Discount.Value > 0)
                .OrderByDescending(p => p.Discount)
                .Take(count)
                .ToListAsync();
        }
    }
} 
using Microsoft.AspNetCore.Mvc;
using PfeNexusApi.DTO;
using PfeNexusApi.Services;
using System.Threading.Tasks;

namespace PfeNexusApi.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ContactController : ControllerBase
    {
        private readonly EmailService _emailService;
        private readonly ILogger<ContactController> _logger;

        public ContactController(EmailService emailService, ILogger<ContactController> logger)
        {
            _emailService = emailService;
            _logger = logger;
        }

        [HttpPost("submit")]
        public async Task<IActionResult> SubmitContactForm([FromForm] ContactFormDto contactForm)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            try
            {
                _logger.LogInformation($"Received contact form submission from {contactForm.Email}");
                
                bool emailSent = await _emailService.SendContactMessage(contactForm);
                
                if (emailSent)
                {
                    return Ok(new { success = true, message = "Your message has been sent successfully. We'll get back to you soon." });
                }
                else
                {
                    _logger.LogWarning($"Failed to send contact email for {contactForm.Email}");
                    return StatusCode(500, new { success = false, message = "We couldn't send your message. Please try again later." });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error in contact form submission: {ex.Message}");
                return StatusCode(500, new { success = false, message = "An error occurred while processing your request." });
            }
        }
    }
}

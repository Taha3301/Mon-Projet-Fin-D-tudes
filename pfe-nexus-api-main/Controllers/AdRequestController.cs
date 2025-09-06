using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.DTO;
using PfeNexusApi.Models;
using PfeNexusApi.Services;
using System;
using System.Text.Json;
using System.Threading.Tasks;

namespace PfeNexusApi.Controllers
{
    [Route("api/ad-request")]
    [ApiController]
    public class AdRequestController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ILogger<AdRequestController> _logger;
        private readonly EmailService _emailService;
        private readonly IConfiguration _configuration;

        public AdRequestController(AppDbContext context, ILogger<AdRequestController> logger, EmailService emailService, IConfiguration configuration)
        {
            _context = context;
            _logger = logger;
            _emailService = emailService;
            _configuration = configuration;
        }

        // POST: api/ad-request/submit
        [HttpPost("submit")]
        public async Task<ActionResult> SubmitAdRequest([FromBody] AdRequestSubmitDto adRequestDto)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return BadRequest(ModelState);
                }

                // Create new ad request
                var adRequest = new AdRequest
                {
                    Name = adRequestDto.Name,
                    Email = adRequestDto.Email,
                    Title = adRequestDto.Title,
                    Description = adRequestDto.Description,
                    LinkUrl = adRequestDto.LinkUrl,
                    StartDate = adRequestDto.StartDate,
                    EndDate = adRequestDto.EndDate,
                    Notes = adRequestDto.Notes,
                    Status = "Pending",
                    CreatedAt = DateTime.UtcNow,
                    ImageUrls = JsonSerializer.Serialize(adRequestDto.ImageUrls)
                };

                _context.AdRequests.Add(adRequest);
                await _context.SaveChangesAsync();

                _logger.LogInformation($"New ad request submitted by {adRequestDto.Name} ({adRequestDto.Email})");

                // Send email notification to administrators
                await SendAdRequestNotificationEmail(adRequest);

                return Ok(new { message = "Ad request submitted successfully", requestId = adRequest.Id });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error submitting ad request");
                return StatusCode(500, new { message = "An error occurred while submitting the ad request" });
            }
        }

        // Send email notification to administrators about new ad request
        private async Task<bool> SendAdRequestNotificationEmail(AdRequest adRequest)
        {
            try
            {
                var recipients = _configuration["ContactSupport:Recipient"];
                if (string.IsNullOrEmpty(recipients))
                {
                    _logger.LogError("No recipients configured for ad request notifications");
                    return false;
                }

                var baseUrl = _configuration["BaseUrl"] ?? "http://localhost:5173";
                string adminUrl = $"{baseUrl}/admin/ad-requests-management";

                // Create email subject and body
                string subject = $"New Advertisement Request: {adRequest.Title}";
                
                // Create a preview of the description (truncate if too long)
                string descriptionPreview = string.IsNullOrEmpty(adRequest.Description) 
                    ? "No description provided" 
                    : (adRequest.Description.Length > 100 
                        ? adRequest.Description.Substring(0, 100) + "..." 
                        : adRequest.Description);

                string body = $@"
                <html>
                <head>
                    <style>
                        body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                        .container {{ max-width: 600px; margin: 0 auto; padding: 20px; }}
                        .header {{ background-color: #4f46e5; color: white; padding: 10px 20px; text-align: center; border-radius: 5px 5px 0 0; }}
                        .content {{ padding: 20px; border: 1px solid #ddd; background-color: #faf9ff; }}
                        .info {{ margin-bottom: 20px; background-color: #f3f4f6; padding: 15px; border-radius: 5px; border-left: 4px solid #4f46e5; }}
                        .button {{ display: inline-block; background-color: #4f46e5; color: white !important; padding: 10px 20px; text-decoration: none; border-radius: 5px; margin-top: 15px; font-weight: bold; transition: all 0.2s ease; }}
                        .button:hover {{ background-color: #4338ca; }}
                        .footer {{ text-align: center; margin-top: 20px; font-size: 12px; color: #777; }}
                    </style>
                </head>
                <body>
                    <div class='container'>
                        <div class='header'>
                            <h2>New Advertisement Request</h2>
                        </div>
                        <div class='content'>
                            <p>A new advertisement request has been submitted and requires your review.</p>
                            
                            <div class='info'>
                                <p><strong>Request ID:</strong> {adRequest.Id}</p>
                                <p><strong>Title:</strong> {adRequest.Title}</p>
                                <p><strong>From:</strong> {adRequest.Name} ({adRequest.Email})</p>
                                <p><strong>Submitted:</strong> {adRequest.CreatedAt.ToString("yyyy-MM-dd HH:mm")}</p>
                                <p><strong>Description Preview:</strong> {descriptionPreview}</p>
                            </div>
                            
                            <p>Please review this request in the admin dashboard.</p>
                            <p style='text-align: center;'>
                                <a href='{adminUrl}' class='button'>View Ad Requests</a>
                            </p>
                        </div>
                        <div class='footer'>
                            <p>This is an automated notification from your website's ad request system.</p>
                        </div>
                    </div>
                </body>
                </html>";

                // Send email to all configured recipients
                foreach (var recipient in recipients.Split(','))
                {
                    if (!string.IsNullOrWhiteSpace(recipient))
                    {
                        await _emailService.SendEmailAsync(recipient.Trim(), subject, body);
                    }
                }

                _logger.LogInformation($"Ad request notification email sent to {recipients}");
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send ad request notification email");
                return false;
            }
        }

        // GET: api/ad-request/admin/list
        // This endpoint would be protected by admin authorization in a real implementation
        [HttpGet("admin/list")]
        public async Task<ActionResult> GetAdRequests()
        {
            try
            {
                var adRequests = await _context.AdRequests
                    .OrderByDescending(ar => ar.CreatedAt)
                    .ToListAsync();

                // Convert JSON string to List<string> for client consumption
                var result = adRequests.Select(ar => new
                {
                    ar.Id,
                    ar.Name,
                    ar.Email,
                    ar.Title,
                    ar.Description,
                    ar.LinkUrl,
                    ImageUrls = ar.GetImageUrlsList(),
                    ar.StartDate,
                    ar.EndDate,
                    ar.Notes,
                    ar.CreatedAt,
                    ar.Status,
                    RejectionReason = ar.RejectionReason ?? string.Empty
                }).ToList();

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving ad requests");
                return StatusCode(500, new { message = "An error occurred while retrieving ad requests" });
            }
        }

        // GET: api/ad-request/admin/{id}
        // This endpoint would be protected by admin authorization in a real implementation
        [HttpGet("admin/{id}")]
        public async Task<ActionResult> GetAdRequestById(int id)
        {
            try
            {
                var adRequest = await _context.AdRequests.FindAsync(id);
                
                if (adRequest == null)
                {
                    return NotFound(new { message = "Ad request not found" });
                }

                // Convert JSON string to List<string> for client consumption
                var result = new
                {
                    adRequest.Id,
                    adRequest.Name,
                    adRequest.Email,
                    adRequest.Title,
                    adRequest.Description,
                    adRequest.LinkUrl,
                    ImageUrls = adRequest.GetImageUrlsList(),
                    adRequest.StartDate,
                    adRequest.EndDate,
                    adRequest.Notes,
                    adRequest.CreatedAt,
                    adRequest.Status,
                    RejectionReason = adRequest.RejectionReason ?? string.Empty
                };

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error retrieving ad request with ID {id}");
                return StatusCode(500, new { message = "An error occurred while retrieving the ad request" });
            }
        }

        // PUT: api/ad-request/admin/update-status/{id}
        // This endpoint would be protected by admin authorization in a real implementation
        [HttpPut("admin/update-status/{id}")]
        public async Task<ActionResult> UpdateAdRequestStatus(int id, [FromBody] UpdateAdRequestStatusDto statusDto)
        {
            try
            {
                var adRequest = await _context.AdRequests.FindAsync(id);
                if (adRequest == null)
                {
                    return NotFound(new { message = "Ad request not found" });
                }

                adRequest.Status = statusDto.Status;
                await _context.SaveChangesAsync();

                return Ok(new { message = "Ad request status updated successfully" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error updating ad request status for ID {id}");
                return StatusCode(500, new { message = "An error occurred while updating the ad request status" });
            }
        }

        // PUT: api/ad-request/admin/approve/{id}
        // This endpoint specifically approves an ad request
        [HttpPut("admin/approve/{id}")]
        public async Task<ActionResult> ApproveAdRequest(int id)
        {
            try
            {
                var adRequest = await _context.AdRequests.FindAsync(id);
                if (adRequest == null)
                {
                    return NotFound(new { message = "Ad request not found" });
                }

                // Check if we've already created an advertisement for this request
                var existingAd = await _context.Advertisements
                    .FirstOrDefaultAsync(a => a.Title.Contains($"Request #{adRequest.Id}") || 
                                         a.Description.Contains($"Created from request #{adRequest.Id}"));
                
                if (existingAd == null)
                {
                    // Create a new advertisement from the ad request
                    var imageUrls = adRequest.GetImageUrlsList();
                    var imageUrl = imageUrls.Count > 0 ? imageUrls[0] : "/default-ad.jpg";
                    
                    var advertisement = new Advertisement
                    {
                        Title = adRequest.Title,
                        Description = $"{adRequest.Description}\n\nCreated from request #{adRequest.Id}",
                        ImageUrl = imageUrl,
                        ButtonText = "Learn More",
                        LinkUrl = adRequest.LinkUrl,
                        BackgroundColor = "#FFFFFF",
                        ButtonColorHex = "#ec4899",
                        Active = false, // Start as inactive so admin can review
                        StartDate = adRequest.StartDate,
                        EndDate = adRequest.EndDate,
                        CreatedAt = DateTime.UtcNow
                    };
                    
                    _context.Advertisements.Add(advertisement);
                    _logger.LogInformation($"Created new advertisement from ad request ID {adRequest.Id}");
                }

                adRequest.Status = "Approved";
                await _context.SaveChangesAsync();

                // Send approval notification email to the requester
                await SendApprovalNotificationEmail(adRequest);

                _logger.LogInformation($"Ad request with ID {id} has been approved");
                return Ok(new { message = "Ad request approved successfully" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error approving ad request with ID {id}");
                return StatusCode(500, new { message = "An error occurred while approving the ad request" });
            }
        }

        // PUT: api/ad-request/admin/reject/{id}
        // This endpoint specifically rejects an ad request with a reason
        [HttpPut("admin/reject/{id}")]
        public async Task<ActionResult> RejectAdRequest(int id, [FromBody] RejectAdRequestDto rejectDto)
        {
            try
            {
                var adRequest = await _context.AdRequests.FindAsync(id);
                if (adRequest == null)
                {
                    return NotFound(new { message = "Ad request not found" });
                }

                // Update status and rejection reason
                adRequest.Status = "Rejected";
                adRequest.RejectionReason = rejectDto.Reason;
                await _context.SaveChangesAsync();

                // Send rejection notification email to the requester
                await SendRejectionNotificationEmail(adRequest);

                _logger.LogInformation($"Ad request with ID {id} has been rejected. Reason: {rejectDto.Reason}");
                return Ok(new { message = "Ad request rejected successfully" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error rejecting ad request with ID {id}");
                return StatusCode(500, new { message = "An error occurred while rejecting the ad request" });
            }
        }

        // Send approval notification email to the requester
        private async Task<bool> SendApprovalNotificationEmail(AdRequest adRequest)
        {
            try
            {
                if (string.IsNullOrEmpty(adRequest.Email))
                {
                    _logger.LogError($"Cannot send approval notification: no email address for ad request ID {adRequest.Id}");
                    return false;
                }

                var baseUrl = _configuration["BaseUrl"] ?? "http://localhost:5173";

                string subject = "Your Advertisement Request Has Been Approved";
                string body = $@"
                <html>
                <head>
                    <style>
                        body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                        .container {{ max-width: 600px; margin: 0 auto; padding: 20px; }}
                        .header {{ background-color: #10b981; color: white; padding: 10px 20px; text-align: center; border-radius: 5px 5px 0 0; }}
                        .content {{ padding: 20px; border: 1px solid #ddd; background-color: #f8fffe; }}
                        .info {{ margin-bottom: 20px; background-color: #ecfdf5; padding: 15px; border-radius: 5px; border-left: 4px solid #10b981; }}
                        .button {{ display: inline-block; background-color: #10b981; color: white !important; padding: 10px 20px; text-decoration: none; border-radius: 5px; margin-top: 15px; font-weight: bold; transition: all 0.2s ease; }}
                        .button:hover {{ background-color: #059669; }}
                        .footer {{ text-align: center; margin-top: 20px; font-size: 12px; color: #777; }}
                    </style>
                </head>
                <body>
                    <div class='container'>
                        <div class='header'>
                            <h2>Advertisement Request Approved</h2>
                        </div>
                        <div class='content'>
                            <p>Dear {adRequest.Name},</p>
                            <p>We're pleased to inform you that your advertisement request has been approved!</p>
                            
                            <div class='info'>
                                <p><strong>Title:</strong> {adRequest.Title}</p>
                                <p><strong>Submitted:</strong> {adRequest.CreatedAt.ToString("yyyy-MM-dd HH:mm")}</p>
                            </div>
                            
                            <p>Your advertisement is now being processed and will be published on our platform soon.</p>
                            <p>If you have any questions or need to make changes, please contact our support team.</p>
                        </div>
                        <div class='footer'>
                            <p>Thank you for choosing our platform for your advertising needs.</p>
                        </div>
                    </div>
                </body>
                </html>";

                await _emailService.SendEmailAsync(adRequest.Email, subject, body);
                _logger.LogInformation($"Approval notification email sent to {adRequest.Email} for ad request ID {adRequest.Id}");
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Failed to send approval notification email for ad request ID {adRequest.Id}");
                return false;
            }
        }

        // Send rejection notification email to the requester
        private async Task<bool> SendRejectionNotificationEmail(AdRequest adRequest)
        {
            try
            {
                if (string.IsNullOrEmpty(adRequest.Email))
                {
                    _logger.LogError($"Cannot send rejection notification: no email address for ad request ID {adRequest.Id}");
                    return false;
                }

                string reason = !string.IsNullOrEmpty(adRequest.RejectionReason) 
                    ? adRequest.RejectionReason 
                    : "No specific reason provided.";

                string subject = "Update on Your Advertisement Request";
                string body = $@"
                <html>
                <head>
                    <style>
                        body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                        .container {{ max-width: 600px; margin: 0 auto; padding: 20px; }}
                        .header {{ background-color: #6b7280; color: white; padding: 10px 20px; text-align: center; border-radius: 5px 5px 0 0; }}
                        .content {{ padding: 20px; border: 1px solid #ddd; background-color: #fafafa; }}
                        .info {{ margin-bottom: 20px; background-color: #f3f4f6; padding: 15px; border-radius: 5px; border-left: 4px solid #6b7280; }}
                        .reason {{ background-color: #f3f4f6; padding: 15px; margin-top: 20px; border-radius: 5px; }}
                        .footer {{ text-align: center; margin-top: 20px; font-size: 12px; color: #777; }}
                    </style>
                </head>
                <body>
                    <div class='container'>
                        <div class='header'>
                            <h2>Advertisement Request Update</h2>
                        </div>
                        <div class='content'>
                            <p>Dear {adRequest.Name},</p>
                            <p>Thank you for submitting your advertisement request. After careful review, we regret to inform you that we are unable to approve your request at this time.</p>
                            
                            <div class='info'>
                                <p><strong>Title:</strong> {adRequest.Title}</p>
                                <p><strong>Submitted:</strong> {adRequest.CreatedAt.ToString("yyyy-MM-dd HH:mm")}</p>
                            </div>
                            
                            <div class='reason'>
                                <p><strong>Reason for rejection:</strong></p>
                                <p>{reason}</p>
                            </div>
                            
                            <p>You are welcome to submit a new request addressing the feedback provided. If you have any questions or need clarification, please don't hesitate to contact our support team.</p>
                        </div>
                        <div class='footer'>
                            <p>Thank you for your understanding.</p>
                        </div>
                    </div>
                </body>
                </html>";

                await _emailService.SendEmailAsync(adRequest.Email, subject, body);
                _logger.LogInformation($"Rejection notification email sent to {adRequest.Email} for ad request ID {adRequest.Id}");
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Failed to send rejection notification email for ad request ID {adRequest.Id}");
                return false;
            }
        }
    }

    public class UpdateAdRequestStatusDto
    {
        public string Status { get; set; }
    }

    public class RejectAdRequestDto
    {
        public string Reason { get; set; }
    }
} 
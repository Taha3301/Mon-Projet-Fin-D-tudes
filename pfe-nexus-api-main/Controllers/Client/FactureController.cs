using Microsoft.EntityFrameworkCore;
using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using PfeNexusApi.Data;
using Microsoft.AspNetCore.Authorization;
using PfeNexusApi.DTO;
using PfeNexusApi.Models;
using PfeNexusApi.Services;
using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Linq;
using System.Collections.Generic;

namespace PfeNexusApi.Controllers.Client
{
    [Route("api/[controller]")]
    [ApiController]
    public class FactureController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IInvoiceGeneratorService _invoiceGeneratorService;

        public FactureController(AppDbContext context, IInvoiceGeneratorService invoiceGeneratorService)
        {
            _context = context;
            _invoiceGeneratorService = invoiceGeneratorService;
        }

        // Helper method to get display name from enum
        private static string GetEnumDisplayName(Enum value)
        {
            try
            {
                var field = value.GetType().GetField(value.ToString());
                if (field == null) return value.ToString();

                var attribute = field.GetCustomAttribute<DisplayAttribute>();
                return attribute?.Name ?? value.ToString();
            }
            catch
            {
                return value.ToString();
            }
        }

        private async Task<User?> GetUserFromApiKeyAsync()
        {
            if (!Request.Headers.TryGetValue("X-API-KEY", out var apiKeyHeader))
                return null;

            var apiKey = apiKeyHeader.ToString(); 

            var user = await _context.Users.FirstOrDefaultAsync(u => u.ApiKey == apiKey);

            return user?.ApiKeyExpirationDate > DateTime.UtcNow ? user : null;
        }

        // ✅ GET: api/facture/{factureId} - Get a single invoice by ID
        [HttpGet("{factureId}")]
        [Authorize]
        public async Task<ActionResult<FactureDTO>> GetFacture(Guid factureId)
        {
            try
            {
                var user = await GetUserFromApiKeyAsync();
                if (user == null)
                    return Unauthorized("Invalid or expired API key.");

                Console.WriteLine($"Getting facture details for ID: {factureId}");
                
                var facture = await _context.Factures
                    .Include(f => f.SubOrder)
                        .ThenInclude(so => so.GlobalOrder)
                    .Include(f => f.SubOrder.Entreprise)
                    .FirstOrDefaultAsync(f => f.FactureId == factureId);

                if (facture == null)
                {
                    Console.WriteLine($"Facture not found with ID: {factureId}");
                    return NotFound("Invoice not found");
                }
                
                // Check if user has access to this invoice
                bool hasAccess = false;
                
                // Client who made the purchase
                if (facture.SubOrder.GlobalOrder.UserId == user.Id)
                    hasAccess = true;
                    
                // EntrepriseAdmin who sold the products
                if (user.Role == "EntrepriseAdmin" && user.EntrepriseId.HasValue && 
                    facture.SubOrder.EntrepriseId == user.EntrepriseId.Value)
                    hasAccess = true;
                    
                // System admin can access all
                if (user.Role == "Admin")
                    hasAccess = true;
                
                // Check if user is an Owner of the enterprise
                if (user.IsOwner && !hasAccess)
                {
                    // Check owner status directly through user object and entreprise relationship
                    if (user.EntrepriseId.HasValue && user.EntrepriseId.Value == facture.SubOrder.EntrepriseId)
                        hasAccess = true;
                }
                    
                if (!hasAccess)
                {
                    Console.WriteLine($"User {user.Id} does not have access to facture {factureId}");
                    return Forbid("You don't have permission to access this invoice");
                }

                // Map to DTO
                var factureDto = new FactureDTO
                {
                    FactureId = facture.FactureId,
                    FactureCode = facture.FactureCode,
                    GeneratedAt = facture.GeneratedAt,
                    PdfPath = facture.PdfPath,
                    SubOrderId = facture.SubOrderId,
                    EntrepriseName = facture.SubOrder.Entreprise.Name,
                    EntrepriseRib = facture.SubOrder.Entreprise.Rib,
                    TotalAmount = facture.TotalAmount > 0 ? facture.TotalAmount : facture.SubOrder.TotalAmount,
                    IsPaid = facture.IsPaid,
                    PaymentStatus = facture.PaymentStatus,
                    PaymentStatusDisplay = GetEnumDisplayName(facture.PaymentStatus),
                    FulfillmentStatus = facture.FulfillmentStatus,
                    FulfillmentStatusDisplay = GetEnumDisplayName(facture.FulfillmentStatus),
                    PaidAt = facture.PaidAt,
                    PaymentMethod = facture.PaymentMethod,
                    DevisId = facture.DevisId
                };
                
                Console.WriteLine($"Successfully retrieved facture {factureId}, IsPaid: {factureDto.IsPaid}");
                return Ok(factureDto);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error getting facture: {ex.Message}");
                return StatusCode(500, "An error occurred while retrieving the invoice");
            }
        }

        // ✅ GET: /api/facture/download/{factureId}
        [HttpGet("download/{factureId}")]
        [Authorize]
        public async Task<IActionResult> DownloadFacture(Guid factureId)
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            var userId = user.Id;

            // Get the facture with all related data
            var facture = await _context.Factures
                .Include(f => f.SubOrder)
                    .ThenInclude(so => so.GlobalOrder)
                .Include(f => f.SubOrder.Entreprise)
                .FirstOrDefaultAsync(f => f.FactureId == factureId);

            if (facture == null) return NotFound("Invoice not found");

            // ✅ Improved access control: Allow client (buyer) or EntrepriseAdmin (seller) or Owner
            bool hasAccess = false;
            
            // Client who made the purchase
            if (facture.SubOrder.GlobalOrder.UserId == userId)
                hasAccess = true;
                
            // EntrepriseAdmin who sold the products
            if (user.Role == "EntrepriseAdmin" && user.EntrepriseId.HasValue && 
                facture.SubOrder.EntrepriseId == user.EntrepriseId.Value)
                hasAccess = true;
                
            // System admin can access all
            if (user.Role == "Admin")
                hasAccess = true;

            // Check if user is an Owner of the enterprise
            if (user.IsOwner && !hasAccess)
            {
                // Check owner status directly through user object and entreprise relationship
                if (user.EntrepriseId.HasValue && user.EntrepriseId.Value == facture.SubOrder.EntrepriseId)
                    hasAccess = true;
            }
                
            if (!hasAccess)
            {
                Console.WriteLine($"Access denied for user {userId} to download invoice {factureId}");
                return Forbid("You don't have permission to download this invoice");
            }

            // Log download for audit trail
            Console.WriteLine($"User {userId} is attempting to download invoice {factureId} at {DateTime.UtcNow}");
            
            // Check if PdfPath is empty - this indicates the PDF wasn't successfully generated
            if (string.IsNullOrEmpty(facture.PdfPath))
            {
                Console.WriteLine($"Invoice {factureId} has no PdfPath. Attempting to generate it now.");
                try
                {
                    // Make sure we have all the related data loaded
                    if (facture.SubOrder?.GlobalOrder?.ShippingAddress == null)
                    {
                        // Reload facture with shipping address data
                        _context.Entry(facture)
                            .Reference(f => f.SubOrder)
                            .Load();
                            
                        _context.Entry(facture.SubOrder)
                            .Reference(so => so.GlobalOrder)
                            .Load();
                            
                        _context.Entry(facture.SubOrder.GlobalOrder)
                            .Reference(o => o.ShippingAddress)
                            .Load();
                            
                        Console.WriteLine("Loaded shipping address data for invoice regeneration");
                    }
                
                    // Try to generate the PDF again
                    var pdfPath = await _invoiceGeneratorService.GenerateInvoicePdfAsync(factureId);
                    if (string.IsNullOrEmpty(pdfPath))
                    {
                        return StatusCode(500, "Failed to generate invoice PDF. Please contact support.");
                    }
                    
                    // Update the facture with the new PDF path
                    facture.PdfPath = pdfPath;
                    await _context.SaveChangesAsync();
                    
                    Console.WriteLine($"Successfully regenerated PDF for invoice {factureId} at path {pdfPath}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Failed to generate PDF for invoice {factureId}: {ex.Message}");
                    return StatusCode(500, "Failed to generate the invoice PDF. Please try again later or contact support.");
                }
            }
            
            // Check if file exists and handle gracefully
            // PdfPath is stored relative to wwwroot (e.g., "invoices/XYZ.pdf")
            var filePath = Path.Combine("wwwroot", facture.PdfPath);
            if (!System.IO.File.Exists(filePath))
            {
                Console.WriteLine($"PDF file not found at {filePath} for invoice {factureId}");
                return NotFound("Invoice PDF file not found. It may have been moved or deleted.");
            }
            
            try
            {
                // Read the file and return it with the ORIGINAL FactureCode as the filename
                var fileBytes = await System.IO.File.ReadAllBytesAsync(filePath);
                var fileName = $"{facture.FactureCode}.pdf";
                
                Console.WriteLine($"Successfully delivering PDF file for invoice {factureId} as {fileName}");
                return File(fileBytes, "application/pdf", fileName);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error reading PDF file for invoice {factureId}: {ex.Message}");
                return StatusCode(500, "Error reading the invoice file. Please try again later.");
            }
        }

        [HttpGet("client")]
        [Authorize(Roles = "Client")]
        public async Task<ActionResult<IEnumerable<FactureDTO>>> GetClientFactures()
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            var userId = user.Id;

            var factures = await _context.Factures
                .Include(f => f.SubOrder)
                    .ThenInclude(so => so.GlobalOrder)
                .Include(f => f.SubOrder)
                    .ThenInclude(so => so.Entreprise)
                .Where(f => f.SubOrder.GlobalOrder.UserId == userId)
                .Select(f => new FactureDTO
                {
                    FactureId = f.FactureId,
                    FactureCode = f.FactureCode,
                    GeneratedAt = f.GeneratedAt,
                    PdfPath = f.PdfPath,
                    SubOrderId = f.SubOrderId,
                    EntrepriseName = f.SubOrder.Entreprise.Name,
                    EntrepriseRib = f.SubOrder.Entreprise.Rib,
                    TotalAmount = f.TotalAmount > 0 ? f.TotalAmount : f.SubOrder.TotalAmount,
                    IsPaid = f.IsPaid,
                    PaymentStatus = f.PaymentStatus,
                    PaymentStatusDisplay = GetEnumDisplayName(f.PaymentStatus),
                    FulfillmentStatus = f.FulfillmentStatus,
                    FulfillmentStatusDisplay = GetEnumDisplayName(f.FulfillmentStatus),
                    PaidAt = f.PaidAt,
                    PaymentMethod = f.PaymentMethod,
                    DevisId = f.DevisId
                })
                .OrderByDescending(f => f.GeneratedAt)
                .ToListAsync();

            return Ok(factures);
        }
        
        // ✅ NEW: EntrepriseAdmin endpoint to get their enterprise's invoices
        [HttpGet("entreprise")]
        [Authorize(Roles = "EntrepriseAdmin")]
        public async Task<ActionResult<IEnumerable<FactureDTO>>> GetEntrepriseFactures()
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            if (!user.EntrepriseId.HasValue)
                return BadRequest("User is not associated with an enterprise.");

            var entrepriseId = user.EntrepriseId.Value;

            var factures = await _context.Factures
                .Include(f => f.SubOrder)
                .ThenInclude(so => so.GlobalOrder)
                .ThenInclude(o => o.User)
                .Include(f => f.SubOrder.Entreprise)
                .Where(f => f.SubOrder.EntrepriseId == entrepriseId)
                .Select(f => new FactureDTO
                {
                    FactureId = f.FactureId,
                    FactureCode = f.FactureCode,
                    GeneratedAt = f.GeneratedAt,
                    PdfPath = f.PdfPath,
                    SubOrderId = f.SubOrderId,
                    ClientName = f.SubOrder.GlobalOrder.User.FullName, // Include client info
                    EntrepriseName = f.SubOrder.Entreprise.Name,
                    EntrepriseRib = f.SubOrder.Entreprise.Rib,
                    TotalAmount = f.TotalAmount > 0 ? f.TotalAmount : f.SubOrder.TotalAmount,
                    IsPaid = f.IsPaid,
                    PaymentStatus = f.PaymentStatus,
                    PaymentStatusDisplay = GetEnumDisplayName(f.PaymentStatus),
                    FulfillmentStatus = f.FulfillmentStatus,
                    FulfillmentStatusDisplay = GetEnumDisplayName(f.FulfillmentStatus),
                    PaidAt = f.PaidAt,
                    PaymentMethod = f.PaymentMethod,
                    DevisId = f.DevisId
                })
                .OrderByDescending(f => f.GeneratedAt)
                .ToListAsync();

            return Ok(factures);
        }
        
        // ✅ NEW: Update fulfillment status endpoint for EntrepriseAdmin
        [HttpPatch("{factureId}/fulfillment-status")]
        [Authorize(Roles = "EntrepriseAdmin")]
        public async Task<IActionResult> UpdateFulfillmentStatus(Guid factureId, [FromBody] UpdateFulfillmentStatusDTO request)
        {
            try
            {
                var user = await GetUserFromApiKeyAsync();
                if (user == null)
                    return Unauthorized("Invalid or expired API key.");
                
                if (user.Role != "EntrepriseAdmin")
                    return Forbid("Only enterprise administrators can update fulfillment status.");
                
                if (!user.EntrepriseId.HasValue)
                    return BadRequest("User is not associated with an enterprise.");
                
                var entrepriseId = user.EntrepriseId.Value;
                
                // Find the invoice and ensure it belongs to the admin's enterprise
                var facture = await _context.Factures
                    .Include(f => f.SubOrder)
                    .FirstOrDefaultAsync(f => f.FactureId == factureId && f.SubOrder.EntrepriseId == entrepriseId);
                
                if (facture == null)
                    return NotFound("Invoice not found or you don't have permission to update it.");
                
                Console.WriteLine($"Updating fulfillment status for invoice {factureId} from {facture.FulfillmentStatus} to {request.FulfillmentStatus}");
                
                // Update the fulfillment status
                facture.FulfillmentStatus = request.FulfillmentStatus;
                
                // If status is updated to Delivered, and it's paid, we may want to trigger some business logic here
                
                await _context.SaveChangesAsync();
                
                // Get the display name for the new status
                var statusDisplay = GetEnumDisplayName(request.FulfillmentStatus);
                
                return Ok(new { 
                    message = $"Fulfillment status updated to {statusDisplay}", 
                    factureId = facture.FactureId,
                    fulfillmentStatus = facture.FulfillmentStatus,
                    fulfillmentStatusDisplay = statusDisplay
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error updating fulfillment status: {ex.Message}");
                return StatusCode(500, "An error occurred while updating the fulfillment status.");
            }
        }
        
        // ✅ NEW: Admin endpoint to get all invoices with filtering
        [HttpGet("all")]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<IEnumerable<FactureDTO>>> GetAllFactures(
            [FromQuery] DateTime? startDate,
            [FromQuery] DateTime? endDate,
            [FromQuery] Guid? entrepriseId)
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            // Base query
            var query = _context.Factures
                .Include(f => f.SubOrder)
                .Include(f => f.SubOrder.Entreprise)
                .Include(f => f.SubOrder.GlobalOrder)
                    .ThenInclude(o => o.User)
                .AsQueryable();

            // Apply filters
            if (startDate.HasValue)
                query = query.Where(f => f.GeneratedAt >= startDate.Value);

            if (endDate.HasValue)
                query = query.Where(f => f.GeneratedAt <= endDate.Value);

            if (entrepriseId.HasValue)
                query = query.Where(f => f.SubOrder.EntrepriseId == entrepriseId.Value);

            var factures = await query
                .Select(f => new FactureDTO
                {
                    FactureId = f.FactureId,
                    FactureCode = f.FactureCode,
                    GeneratedAt = f.GeneratedAt,
                    PdfPath = f.PdfPath,
                    SubOrderId = f.SubOrderId,
                    ClientName = f.SubOrder.GlobalOrder.User.FullName,
                    EntrepriseName = f.SubOrder.Entreprise.Name,
                    EntrepriseRib = f.SubOrder.Entreprise.Rib,
                    TotalAmount = f.TotalAmount > 0 ? f.TotalAmount : f.SubOrder.TotalAmount,
                    IsPaid = f.IsPaid,
                    PaymentStatus = f.PaymentStatus,
                    PaymentStatusDisplay = GetEnumDisplayName(f.PaymentStatus),
                    FulfillmentStatus = f.FulfillmentStatus,
                    FulfillmentStatusDisplay = GetEnumDisplayName(f.FulfillmentStatus),
                    PaidAt = f.PaidAt,
                    PaymentMethod = f.PaymentMethod,
                    DevisId = f.DevisId
                })
                .OrderByDescending(f => f.GeneratedAt)
                .ToListAsync();

            return Ok(factures);
        }
        
        // ✅ NEW: Owner endpoint to get all invoices for their enterprise
        [HttpGet("owner")]
        [Authorize]
        public async Task<ActionResult<IEnumerable<FactureDTO>>> GetOwnerFactures(
            [FromQuery] DateTime? startDate,
            [FromQuery] DateTime? endDate)
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");
                
            // Check if the user is an owner
            if (!user.IsOwner)
                return Forbid("Only enterprise owners can access this endpoint");

            // Check if user has an enterprise associated
            if (!user.EntrepriseId.HasValue)
                return BadRequest("You don't have an enterprise associated with your account");

            var entrepriseId = user.EntrepriseId.Value;
            
            // Base query for owner's enterprise
            var query = _context.Factures
                .Include(f => f.SubOrder)
                .Include(f => f.SubOrder.Entreprise)
                .Include(f => f.SubOrder.GlobalOrder)
                    .ThenInclude(o => o.User)
                .Where(f => f.SubOrder.EntrepriseId == entrepriseId)
                .AsQueryable();

            // Apply filters
            if (startDate.HasValue)
                query = query.Where(f => f.GeneratedAt >= startDate.Value);

            if (endDate.HasValue)
                query = query.Where(f => f.GeneratedAt <= endDate.Value);

            var factures = await query
                .Select(f => new FactureDTO
                {
                    FactureId = f.FactureId,
                    FactureCode = f.FactureCode,
                    GeneratedAt = f.GeneratedAt,
                    PdfPath = f.PdfPath,
                    SubOrderId = f.SubOrderId,
                    ClientName = f.SubOrder.GlobalOrder.User.FullName,
                    EntrepriseName = f.SubOrder.Entreprise.Name,
                    EntrepriseRib = f.SubOrder.Entreprise.Rib,
                    TotalAmount = f.TotalAmount > 0 ? f.TotalAmount : f.SubOrder.TotalAmount,
                    IsPaid = f.IsPaid,
                    PaymentStatus = f.PaymentStatus,
                    PaymentStatusDisplay = GetEnumDisplayName(f.PaymentStatus),
                    FulfillmentStatus = f.FulfillmentStatus,
                    FulfillmentStatusDisplay = GetEnumDisplayName(f.FulfillmentStatus),
                    PaidAt = f.PaidAt,
                    PaymentMethod = f.PaymentMethod,
                    DevisId = f.DevisId
                })
                .OrderByDescending(f => f.GeneratedAt)
                .ToListAsync();

            Console.WriteLine($"Owner with ID {user.Id} retrieved {factures.Count} invoices for enterprise {entrepriseId}");
            return Ok(factures);
        }
        
        // ✅ NEW: Get invoices by order ID
        [HttpGet("by-order/{orderId}")]
        [Authorize]
        public async Task<ActionResult<IEnumerable<FactureDTO>>> GetFacturesByOrder(Guid orderId)
        {
            try
            {
                var user = await GetUserFromApiKeyAsync();
                if (user == null)
                    return Unauthorized("Invalid or expired API key.");

                var userId = user.Id;

                // Get the order
                var order = await _context.Orders.FindAsync(orderId);
                if (order == null) 
                    return NotFound("Order not found");

                // Security check - only the order owner, admin, or the enterprise admin can see the invoices
                bool hasAccess = order.UserId == userId || user.Role == "Admin";
                
                // If EntrepriseAdmin, check if any SubOrder belongs to their enterprise
                if (!hasAccess && user.Role == "EntrepriseAdmin" && user.EntrepriseId.HasValue)
                {
                    var hasEnterpriseSubOrder = await _context.SubOrders
                        .AnyAsync(so => so.GlobalOrderId == orderId && so.EntrepriseId == user.EntrepriseId.Value);
                        
                    hasAccess = hasEnterpriseSubOrder;
                }
                
                // If Owner, check if any SubOrder belongs to their enterprises
                if (!hasAccess && user.IsOwner && user.EntrepriseId.HasValue)
                {
                    var hasOwnedEnterpriseSubOrder = await _context.SubOrders
                        .AnyAsync(so => so.GlobalOrderId == orderId && so.EntrepriseId == user.EntrepriseId.Value);
                            
                    hasAccess = hasOwnedEnterpriseSubOrder;
                }
                
                if (!hasAccess)
                    return Forbid("You don't have permission to access this order's invoices");

                // Get the factures for this order and materialize the results to avoid reference handling issues
                var factures = await _context.Factures
                    .Include(f => f.SubOrder)
                        .ThenInclude(so => so.Entreprise)
                    .Where(f => f.SubOrder.GlobalOrderId == orderId)
                    .Select(f => new FactureDTO
                    {
                        FactureId = f.FactureId,
                        FactureCode = f.FactureCode,
                        GeneratedAt = f.GeneratedAt,
                        PdfPath = f.PdfPath,
                        SubOrderId = f.SubOrderId,
                        EntrepriseName = f.SubOrder.Entreprise.Name,
                        EntrepriseRib = f.SubOrder.Entreprise.Rib,
                        TotalAmount = f.TotalAmount > 0 ? f.TotalAmount : f.SubOrder.TotalAmount,
                        IsPaid = f.IsPaid,
                        PaymentStatus = f.PaymentStatus,
                        PaymentStatusDisplay = GetEnumDisplayName(f.PaymentStatus),
                        FulfillmentStatus = f.FulfillmentStatus,
                        FulfillmentStatusDisplay = GetEnumDisplayName(f.FulfillmentStatus),
                        PaidAt = f.PaidAt,
                        DevisId = f.DevisId
                    })
                    .ToListAsync();

                // Log the response for debugging
                Console.WriteLine($"Returning {factures.Count} invoices for order {orderId}");
                
                return Ok(factures);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in GetFacturesByOrder: {ex.Message}");
                return StatusCode(500, "An error occurred while retrieving invoices");
            }
        }

        // ✅ DELETE: Remove any test invoices with INV- prefix
        [HttpDelete("remove-test-invoices")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> RemoveTestInvoices()
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            if (user.Role != "Admin")
                return Forbid("Only administrators can perform this operation.");

            try
            {
                // Find all invoices with INV- prefix
                var testInvoices = await _context.Factures
                    .Where(f => f.FactureCode.StartsWith("INV-"))
                    .ToListAsync();

                int count = testInvoices.Count;
                
                if (count == 0)
                {
                    return Ok("No test invoices with INV- prefix found in the database.");
                }

                // Remove them
                _context.Factures.RemoveRange(testInvoices);
                await _context.SaveChangesAsync();

                return Ok($"Successfully removed {count} test invoices with INV- prefix.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error removing test invoices: {ex.Message}");
                return StatusCode(500, "An error occurred while removing test invoices");
            }
        }

        // ✅ DELETE: Clean up empty invoice PDFs
        [HttpDelete("clean-empty-pdfs")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> CleanEmptyPdfs()
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            if (user.Role != "Admin")
                return Forbid("Only administrators can perform this operation.");

            try
            {
                var invoicesDir = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "invoices");
                if (!Directory.Exists(invoicesDir))
                {
                    return NotFound("Invoices directory not found.");
                }

                var files = Directory.GetFiles(invoicesDir);
                int emptyFilesCount = 0;
                int deletedFilesCount = 0;

                foreach (var file in files)
                {
                    var fileInfo = new FileInfo(file);
                    if (fileInfo.Length == 0)
                    {
                        emptyFilesCount++;
                        try
                        {
                            System.IO.File.Delete(file);
                            deletedFilesCount++;
                            Console.WriteLine($"Deleted empty PDF: {fileInfo.Name}");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Failed to delete {fileInfo.Name}: {ex.Message}");
                        }
                    }
                }

                // Also update the database to mark these invoices with empty PDFs
                var invoices = await _context.Factures.ToListAsync();
                int invalidInvoicesCount = 0;

                foreach (var invoice in invoices)
                {
                    var pdfPath = Path.Combine("wwwroot", invoice.PdfPath);
                    if (!System.IO.File.Exists(pdfPath) || new FileInfo(pdfPath).Length == 0)
                    {
                        invalidInvoicesCount++;
                        // Mark the invoice as invalid in some way if needed
                        // For now, we just count them
                    }
                }

                return Ok(new {
                    message = "Cleanup completed",
                    emptyFilesFound = emptyFilesCount,
                    filesDeleted = deletedFilesCount,
                    invalidInvoices = invalidInvoicesCount
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error cleaning up empty PDFs: {ex.Message}");
                return StatusCode(500, "An error occurred while cleaning up empty PDFs");
            }
        }

        // ✅ PATCH: Mark an invoice as paid
        [HttpPatch("{factureId}/pay")]
        [Authorize(Roles = "Client")]
        public async Task<IActionResult> MarkInvoiceAsPaid(Guid factureId, [FromBody] PaymentRequestDTO payment)
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            Console.WriteLine($"Payment request received for invoice {factureId} using method {payment?.PaymentMethod}");

            try
            {
                // Find the invoice
                var facture = await _context.Factures
                    .Include(f => f.SubOrder)
                        .ThenInclude(so => so.GlobalOrder)
                    .FirstOrDefaultAsync(f => f.FactureId == factureId);

                if (facture == null)
                {
                    Console.WriteLine($"Invoice {factureId} not found");
                    return NotFound("Invoice not found");
                }

                // Check if client can access this invoice
                if (facture.SubOrder.GlobalOrder.UserId != user.Id)
                {
                    Console.WriteLine($"Unauthorized access. Invoice belongs to {facture.SubOrder.GlobalOrder.UserId}, but user is {user.Id}");
                    return Forbid("You do not have permission to access this invoice");
                }

                // Check if already paid
                if (facture.IsPaid)
                {
                    Console.WriteLine($"Invoice {factureId} is already paid");
                    return Ok(new { message = "Invoice is already paid", invoice = facture });
                }

                // Update facture information
                facture.IsPaid = true;
                facture.PaymentStatus = PaymentStatus.Paid;
                facture.PaidAt = DateTime.UtcNow;
                facture.PaymentMethod = payment?.PaymentMethod ?? "Unknown";
                
                // Track commission for this invoice if not already tracked
                var alreadyLogged = await _context.CommissionLogs
                    .AnyAsync(c => c.FactureId == facture.FactureId);

                if (!alreadyLogged)
                {
                    // Load necessary related data for commission calculation
                    await _context.Entry(facture)
                        .Reference(f => f.SubOrder)
                        .LoadAsync();
                        
                    await _context.Entry(facture.SubOrder)
                        .Collection(so => so.OrderItems)
                        .LoadAsync();
                        
                    foreach (var item in facture.SubOrder.OrderItems)
                    {
                        await _context.Entry(item)
                            .Reference(oi => oi.Product)
                            .LoadAsync();
                            
                        if (item.Product != null)
                        {
                            await _context.Entry(item.Product)
                                .Reference(p => p.Entreprise)
                                .LoadAsync();
                        }
                    }
                    
                    var commission = 0m;

                    foreach (var item in facture.SubOrder.OrderItems)
                    {
                        if (item.Product == null) continue;
                        
                        // Calculate commission amount correctly based on product base price
                        // CommissionAmount = BasePrice × CommissionRate
                        // Example: 55 DT × 0.20 = 11 DT (enterprise owes platform 11 DT)
                        decimal basePrice = item.UnitPrice;
                        // Use product-specific commission rate if available, otherwise fall back to enterprise default
                        decimal commissionRate = item.Product.CommissionRate ?? item.Product.Entreprise?.DefaultCommissionRate ?? 0;
                        decimal itemCommission = basePrice * commissionRate;
                        decimal totalItemCommission = itemCommission * item.Quantity;
                        commission += totalItemCommission;
                        Console.WriteLine($"Product: {item.Product.Name}, Base Price: {basePrice}, Qty: {item.Quantity}, Rate: {commissionRate}, Commission per item: {itemCommission:C}, Total: {totalItemCommission:C}");
                    }

                    var log = new CommissionLog
                    {
                        FactureId = facture.FactureId,
                        EntrepriseId = facture.SubOrder.EntrepriseId,
                        Amount = commission,
                        // Commission should NOT be paid until admin approves it
                        IsPaid = false
                    };

                    _context.CommissionLogs.Add(log);
                    Console.WriteLine($"Created commission log for invoice {facture.FactureId}: {commission:C} (Payment confirmed, awaiting admin approval)");
                }
                
                // Also update the related Order payment status
                var globalOrder = await _context.SubOrders
                    .Where(so => so.SubOrderId == facture.SubOrderId)
                    .Select(so => so.GlobalOrder)
                    .FirstOrDefaultAsync();
                    
                if (globalOrder != null)
                {
                    // Set payment properties on the order
                    globalOrder.IsPaid = true;
                    globalOrder.PaidAt = DateTime.UtcNow;
                    globalOrder.PaymentMethod = payment?.PaymentMethod ?? "Unknown";
                    Console.WriteLine($"Updated order {globalOrder.OrderId} payment status to Paid");
                }
                
                // Store the client ID for reference
                facture.ClientId = user.Id;

                await _context.SaveChangesAsync();

                // Generate PDF invoice now that it's paid
                var pdfPath = await _invoiceGeneratorService.GenerateInvoicePdfAsync(facture.FactureId);
                
                if (string.IsNullOrEmpty(pdfPath))
                {
                    Console.WriteLine($"Failed to generate PDF for invoice {factureId}");
                    return StatusCode(500, "Failed to generate invoice PDF");
                }

                facture.PdfPath = pdfPath;
                await _context.SaveChangesAsync();

                // Find related commission log (but don't mark as paid, let admin do this)
                var commissionLog = await _context.CommissionLogs
                    .FirstOrDefaultAsync(c => c.FactureId == facture.FactureId && !c.IsPaid);
                    
                if (commissionLog != null)
                {
                    // Don't automatically set to paid - let admin mark as paid in the admin panel
                    // commissionLog.IsPaid = true;
                    // await _context.SaveChangesAsync();
                    Console.WriteLine($"Found commission log {commissionLog.Id} for invoice {factureId} - requires admin approval");
                }

                Console.WriteLine($"Invoice {factureId} marked as paid and PDF generated at {pdfPath}");
                return Ok(new { message = "Invoice marked as paid", invoice = facture });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error marking invoice as paid: {ex.Message}");
                return StatusCode(500, "An error occurred while processing the payment");
            }
        }

        [HttpGet("{factureId}/pdf")]
        [Authorize(Roles = "Client")]
        public async Task<IActionResult> GetFacturePdf(Guid factureId)
        {
            try
            {
                Console.WriteLine($"Attempting to retrieve PDF for invoice {factureId}");
                
                var facture = await _context.Factures.FindAsync(factureId);
                if (facture == null)
                {
                    Console.WriteLine($"Invoice {factureId} not found");
                    return NotFound("Invoice not found");
                }

                // Check if the user has access to this invoice
                var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (userId == null || !await _context.Factures
                    .Include(f => f.SubOrder)
                        .ThenInclude(so => so.GlobalOrder)
                    .AnyAsync(f => f.FactureId == factureId && f.SubOrder.GlobalOrder.UserId.ToString() == userId))
                {
                    Console.WriteLine($"User {userId} attempted to access unauthorized invoice {factureId}");
                    return Forbid();
                }

                if (string.IsNullOrEmpty(facture.PdfPath))
                {
                    Console.WriteLine($"Invoice {factureId} has no PdfPath. Attempting to generate it now.");
                    try
                    {
                        // Try to generate the PDF
                        var pdfPath = await _invoiceGeneratorService.GenerateInvoicePdfAsync(factureId);
                        if (string.IsNullOrEmpty(pdfPath))
                        {
                            return StatusCode(500, "Failed to generate invoice PDF. Please try again later.");
                        }
                        
                        // Update the facture with the new PDF path
                        facture.PdfPath = pdfPath;
                        await _context.SaveChangesAsync();
                        
                        Console.WriteLine($"Successfully generated PDF for invoice {factureId} at path {pdfPath}");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Failed to generate PDF for invoice {factureId}: {ex.Message}");
                        return StatusCode(500, "Failed to generate the invoice PDF. Please try again later.");
                    }
                }

                if (string.IsNullOrEmpty(facture.PdfPath))
                {
                    return StatusCode(500, "Failed to generate or locate the invoice PDF.");
                }
                
                // Construct the full file path
                var wwwrootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                var filePath = Path.Combine(wwwrootPath, facture.PdfPath);
                
                // Check if file exists
                if (!System.IO.File.Exists(filePath))
                {
                    Console.WriteLine($"PDF file not found at {filePath} for invoice {factureId}");
                    
                    // Try to regenerate the PDF if the file is missing
                    try
                    {
                        var pdfPath = await _invoiceGeneratorService.GenerateInvoicePdfAsync(factureId);
                        if (string.IsNullOrEmpty(pdfPath))
                        {
                            return StatusCode(500, "Failed to regenerate missing invoice PDF.");
                        }
                        
                        facture.PdfPath = pdfPath;
                        await _context.SaveChangesAsync();
                        
                        // Update the file path with the new location
                        filePath = Path.Combine(wwwrootPath, pdfPath);
                        
                        if (!System.IO.File.Exists(filePath))
                        {
                            return StatusCode(500, "Failed to locate the regenerated invoice PDF.");
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Failed to regenerate missing PDF for invoice {factureId}: {ex.Message}");
                        return StatusCode(500, "Failed to regenerate the missing invoice PDF.");
                    }
                }
                
                try
                {
                    // Read the file and return it with the proper filename
                    var fileBytes = await System.IO.File.ReadAllBytesAsync(filePath);
                    var fileName = $"{facture.FactureCode}.pdf";
                    
                    Console.WriteLine($"Successfully delivering PDF file for invoice {factureId} as {fileName}");
                    return File(fileBytes, "application/pdf", fileName);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error reading PDF file for invoice {factureId}: {ex.Message}");
                    return StatusCode(500, "Error reading the invoice file. Please try again later.");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Unexpected error processing invoice {factureId}: {ex.Message}");
                return StatusCode(500, "An unexpected error occurred. Please try again later.");
            }
        }
     
    // ✅ POST: /api/facture/create-from-devis/{devisId}
[HttpPost("create-from-devis/{devisId}")]
[Authorize(Roles = "Client")]
public async Task<IActionResult> CreateFactureFromDevis(Guid devisId)
{
    try
    {
        var user = await GetUserFromApiKeyAsync();
        if (user == null)
            return Unauthorized("Invalid or expired API key.");

        var devis = await _context.Devis
            .Include(d => d.DevisItems)
                .ThenInclude(di => di.Product)
            .FirstOrDefaultAsync(d => d.DevisId == devisId);

        if (devis == null)
            return NotFound("Devis not found");

        if (devis.ClientId != user.Id)
            return Forbid("You don't have permission to convert this devis");

        if (devis.Status != DevisStatus.Accepted.ToString())
            return BadRequest("Only accepted devis can be converted to facture");

        // Check if an invoice already exists for this devis
        var existingFacture = await _context.Factures
            .FirstOrDefaultAsync(f => f.DevisId == devisId);
            
        if (existingFacture != null)
            return BadRequest("An invoice has already been created for this quote");

        // Calculate the subtotal directly from devis items without recalculating discounts
        decimal subtotal = devis.DevisItems.Sum(item => item.UnitPrice * item.Quantity);
        
        var orderItems = new List<OrderItem>();
        
        // The devis total already includes VAT and shipping
        decimal finalTotal = devis.TotalAmount;
        
        // Calculate VAT and shipping from the devis items to store in the facture
        decimal vatAmount = 0;
        decimal shippingCost = 0;
        
        // Calculate values from devis items using the exact same values as in the devis
        foreach (var item in devis.DevisItems)
        {
            // Use the exact same unit price as stored in the devis item
            decimal unitPrice = item.UnitPrice;
            decimal itemTotal = unitPrice * item.Quantity;
            
            // Calculate VAT for this item
            decimal vatRate = item.Product?.VatRate ?? 19; // Default VAT rate of 19%
            vatAmount += itemTotal * (vatRate / 100m);
            
            // Calculate shipping
            if (item.Product != null && !item.Product.FreeShipping)
            {
                shippingCost += item.Product.ShippingCost;
            }
        }
        
        Console.WriteLine($"Converting Quote ID: {devisId} to invoice. Subtotal: {subtotal}, VAT: {vatAmount}, Shipping: {shippingCost}, Final Total: {finalTotal}");

        // ✅ Create a new GlobalOrder with the correct subtotal
        var globalOrder = new Order
        {
            OrderId = Guid.NewGuid(),
            UserId = user.Id,
            CreatedAt = DateTime.UtcNow,
            IsPaid = false,
            TotalAmount = subtotal // Store just the product total without VAT/shipping
        };

        _context.Orders.Add(globalOrder);
        await _context.SaveChangesAsync();

        // ✅ Create a SubOrder with the correct subtotal
        var subOrder = new SubOrder
        {
            SubOrderId = Guid.NewGuid(),
            GlobalOrderId = globalOrder.OrderId,
            EntrepriseId = devis.EntrepriseId,
            TotalAmount = subtotal  // This is already using discounted prices
        };

        _context.SubOrders.Add(subOrder);
        await _context.SaveChangesAsync();

        // ✅ Generate unique facture code using FactureSequence
        var today = DateTime.UtcNow.Date;

        var sequence = await _context.FactureSequences
            .FirstOrDefaultAsync(s => s.EntrepriseId == devis.EntrepriseId && s.Date == today);

        if (sequence == null)
        {
            sequence = new FactureSequence
            {
                Id = Guid.NewGuid(),
                EntrepriseId = devis.EntrepriseId,
                Date = today,
                LastSequence = 1
            };
            _context.FactureSequences.Add(sequence);
        }
        else
        {
            sequence.LastSequence += 1;
        }

        await _context.SaveChangesAsync();

        var entreprise = await _context.Entreprises.FindAsync(devis.EntrepriseId);
        var entCode = entreprise?.TaxId?.Split('-').FirstOrDefault() ?? "ENT";

        var formattedCode = $"FACT-{entCode}-{today:yyyyMMdd}-{sequence.LastSequence:D4}";

        // ✅ Create the facture with the final total from the devis
        var facture = new Facture
        {
            FactureId = Guid.NewGuid(),
            FactureCode = formattedCode,
            GeneratedAt = DateTime.UtcNow,
            SubOrderId = subOrder.SubOrderId,
            IsPaid = false,
            ClientId = user.Id,
            DevisId = devisId, // Link the facture to the devis
            TotalAmount = finalTotal, // Use the final total from the devis (includes VAT and shipping)
            // Store the exact values from the devis calculation
            VatAmount = vatAmount,
            ShippingCost = shippingCost
        };

        _context.Factures.Add(facture);
        await _context.SaveChangesAsync();

        // Create OrderItems from DevisItems with correct prices
        foreach (var item in devis.DevisItems)
        {
            // Get the original price and discount directly from the product
            var product = item.Product;
            
            // Log all available information about the product and discount
            Console.WriteLine($"DEBUG: Product={product?.Name}, Price={product?.Price}, Discount={product?.Discount}%, DevisItem.UnitPrice={item.UnitPrice}");
            
            // The original price is the product's price before any discount
            decimal originalPrice = product?.Price ?? item.UnitPrice;
            
            // The discount percentage from the product
            decimal? discount = product?.Discount;
            
            // Important: Store the original price as UnitPrice, not the discounted price
            // This allows the invoice generator to apply the discount itself
            decimal unitPrice = originalPrice;
            
            // Debug log to understand the values
            Console.WriteLine($"DevisItem: ProductId={item.ProductId}, Product.Price={originalPrice}, Discount={discount}%, Storing UnitPrice={unitPrice}");
            
            // Create the OrderItem with reference to the original product
            var orderItem = new OrderItem
            {
                OrderItemId = Guid.NewGuid(),
                SubOrderId = subOrder.SubOrderId,
                OrderId = globalOrder.OrderId,
                ProductId = item.ProductId,
                Quantity = item.Quantity,
                UnitPrice = unitPrice,      // Original price (not discounted)
                OriginalPrice = originalPrice, // Same as unit price in this case
                Discount = discount         // Discount percentage to be applied
            };
            
            // Additional logging to verify the values
            Console.WriteLine($"Created OrderItem: ID={orderItem.OrderItemId}, UnitPrice={orderItem.UnitPrice}, OriginalPrice={orderItem.OriginalPrice}, Discount={orderItem.Discount}%");
            
            orderItems.Add(orderItem);
        }

        _context.OrderItems.AddRange(orderItems);
        await _context.SaveChangesAsync();

        // ✅ Generate PDF
        var pdfPath = await _invoiceGeneratorService.GenerateInvoicePdfAsync(facture.FactureId);
        facture.PdfPath = pdfPath;
        await _context.SaveChangesAsync();

        return Ok(new
        {
            facture.FactureId,
            facture.FactureCode,
            TotalAmount = facture.TotalAmount,
            facture.PdfPath
        });
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error creating facture from devis: {ex.Message}");
        return StatusCode(500, "An error occurred while creating the facture");
    }
}

    // POST: /api/facture/regenerate-pdf/{factureId}
[HttpPost("regenerate-pdf/{factureId}")]
[Authorize]
public async Task<IActionResult> RegenerateInvoicePdf(Guid factureId)
{
    try
    {
        var user = await GetUserFromApiKeyAsync();
        if (user == null)
            return Unauthorized("Invalid or expired API key.");

        Console.WriteLine($"Attempting to regenerate PDF for invoice {factureId}");
        
        var facture = await _context.Factures
            .Include(f => f.SubOrder)
                .ThenInclude(so => so.GlobalOrder)
            .Include(f => f.SubOrder.Entreprise)
            .FirstOrDefaultAsync(f => f.FactureId == factureId);

        if (facture == null)
        {
            Console.WriteLine($"Invoice {factureId} not found");
            return NotFound("Invoice not found");
        }

        // Check if user has access to this invoice
        bool hasAccess = false;
        
        // Client who made the purchase
        if (facture.SubOrder.GlobalOrder.UserId == user.Id)
            hasAccess = true;
            
        // EntrepriseAdmin who sold the products
        if (user.Role == "EntrepriseAdmin" && user.EntrepriseId.HasValue && 
            facture.SubOrder.EntrepriseId == user.EntrepriseId.Value)
            hasAccess = true;
            
        // System admin can access all
        if (user.Role == "Admin")
            hasAccess = true;
        
        // Check if user is an Owner of the enterprise
        if (user.IsOwner && !hasAccess)
        {
            // Check owner status directly through user object and entreprise relationship
            if (user.EntrepriseId.HasValue && user.EntrepriseId.Value == facture.SubOrder.EntrepriseId)
                hasAccess = true;
        }
            
        if (!hasAccess)
        {
            Console.WriteLine($"User {user.Id} does not have access to regenerate facture {factureId}");
            return Forbid("You don't have permission to regenerate this invoice PDF");
        }

        // Delete the existing PDF if it exists
        if (!string.IsNullOrEmpty(facture.PdfPath))
        {
            var wwwrootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
            var existingFilePath = Path.Combine(wwwrootPath, facture.PdfPath);
            
            if (System.IO.File.Exists(existingFilePath))
            {
                try
                {
                    System.IO.File.Delete(existingFilePath);
                    Console.WriteLine($"Deleted existing PDF at {existingFilePath}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Failed to delete existing PDF: {ex.Message}");
                    // Continue even if we can't delete the existing file
                }
            }
        }

        // Generate a new PDF with the current payment status
        try
        {
            var pdfPath = await _invoiceGeneratorService.GenerateInvoicePdfAsync(factureId);
            if (string.IsNullOrEmpty(pdfPath))
            {
                return StatusCode(500, "Failed to regenerate invoice PDF. Please try again later.");
            }
            
            // Update the facture with the new PDF path
            facture.PdfPath = pdfPath;
            await _context.SaveChangesAsync();
            
            Console.WriteLine($"Successfully regenerated PDF for invoice {factureId} at path {pdfPath}");
            
            return Ok(new { success = true, message = "Invoice PDF regenerated successfully", pdfPath });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to regenerate PDF for invoice {factureId}: {ex.Message}");
            return StatusCode(500, "Failed to regenerate the invoice PDF. Please try again later.");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Unexpected error regenerating PDF for invoice {factureId}: {ex.Message}");
        return StatusCode(500, "An unexpected error occurred. Please try again later.");
    }
}

        // ✅ NEW: Endpoint for EntrepriseAdmin to mark "Pay on Delivery" invoices as paid
        [HttpPost("{factureId}/mark-as-paid")]
        [Authorize(Roles = "EntrepriseAdmin")]
        public async Task<IActionResult> EntrepriseMarkFactureAsPaid(Guid factureId)
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            if (!user.EntrepriseId.HasValue)
                return BadRequest("User is not associated with an enterprise.");

            try
            {
                // Find the facture with related data
                var facture = await _context.Factures
                    .Include(f => f.SubOrder)
                    .ThenInclude(so => so.GlobalOrder)
                    .FirstOrDefaultAsync(f => f.FactureId == factureId);

                if (facture == null)
                    return NotFound($"Facture with ID {factureId} not found.");

                // Verify the facture belongs to this admin's enterprise
                if (facture.SubOrder.EntrepriseId != user.EntrepriseId.Value)
                    return Forbid("You don't have permission to mark this facture as paid.");

                // Verify facture is not already paid
                if (facture.IsPaid)
                    return BadRequest("This facture is already marked as paid.");

                // Verify it's a "Pay Later" or "COD" facture
                if (facture.PaymentMethod != "cod" && facture.PaymentMethod != "cash_on_delivery" && 
                    facture.PaymentMethod != "pay_later")
                    return BadRequest("Only Pay Later / Cash on Delivery invoices can be marked as paid by the enterprise.");

                // Mark the facture as paid
                facture.IsPaid = true;
                facture.PaidAt = DateTime.UtcNow;
                facture.PaymentStatus = PaymentStatus.Paid;

                // Track commission for this invoice if not already tracked
                var alreadyLogged = await _context.CommissionLogs
                    .AnyAsync(c => c.FactureId == facture.FactureId);

                if (!alreadyLogged)
                {
                    // Load necessary related data for commission calculation
                    await _context.Entry(facture.SubOrder)
                        .Collection(so => so.OrderItems)
                        .LoadAsync();
                        
                    foreach (var item in facture.SubOrder.OrderItems)
                    {
                        await _context.Entry(item)
                            .Reference(oi => oi.Product)
                            .LoadAsync();
                            
                        if (item.Product != null)
                        {
                            await _context.Entry(item.Product)
                                .Reference(p => p.Entreprise)
                                .LoadAsync();
                        }
                    }
                    
                    var commission = 0m;

                    foreach (var item in facture.SubOrder.OrderItems)
                    {
                        if (item.Product == null) continue;
                        
                        // Calculate commission amount correctly based on product base price
                        // CommissionAmount = BasePrice × CommissionRate
                        // Example: 55 DT × 0.20 = 11 DT (enterprise owes platform 11 DT)
                        decimal basePrice = item.UnitPrice;
                        // Use product-specific commission rate if available, otherwise fall back to enterprise default
                        decimal commissionRate = item.Product.CommissionRate ?? item.Product.Entreprise?.DefaultCommissionRate ?? 0;
                        decimal itemCommission = basePrice * commissionRate;
                        decimal totalItemCommission = itemCommission * item.Quantity;
                        commission += totalItemCommission;
                        Console.WriteLine($"Product: {item.Product.Name}, Base Price: {basePrice}, Qty: {item.Quantity}, Rate: {commissionRate}, Commission per item: {itemCommission:C}, Total: {totalItemCommission:C}");
                    }

                    var log = new CommissionLog
                    {
                        FactureId = facture.FactureId,
                        EntrepriseId = facture.SubOrder.EntrepriseId,
                        Amount = commission,
                        // Commission should NOT be paid until admin approves it
                        IsPaid = false
                    };

                    _context.CommissionLogs.Add(log);
                    Console.WriteLine($"Created commission log for invoice {facture.FactureId}: {commission:C} (Payment confirmed, awaiting admin approval)");
                }

                // Also update the related Order payment status
                var globalOrder = facture.SubOrder.GlobalOrder;
                if (globalOrder != null)
                {
                    globalOrder.IsPaid = true;
                    globalOrder.PaidAt = DateTime.UtcNow;
                    Console.WriteLine($"Updated order {globalOrder.OrderId} payment status to Paid");
                }

                await _context.SaveChangesAsync();

                // Regenerate PDF invoice now that it's paid
                var pdfPath = await _invoiceGeneratorService.GenerateInvoicePdfAsync(facture.FactureId);
                if (!string.IsNullOrEmpty(pdfPath))
                {
                    facture.PdfPath = pdfPath;
                    await _context.SaveChangesAsync();
                }

                return Ok(new { 
                    message = "Facture marked as paid successfully", 
                    factureId = facture.FactureId, 
                    isPaid = true, 
                    paidAt = facture.PaidAt
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in EntrepriseMarkFactureAsPaid: {ex.Message}");
                return StatusCode(500, "An error occurred while marking the facture as paid.");
            }
        }
    }
}

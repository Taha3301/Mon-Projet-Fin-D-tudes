using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Models;
using PfeNexusApi.Services;
using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using System.IO;
using System.Linq;

namespace PfeNexusApi.Controllers.Client
{
    [ApiController]
    [Route("api/[controller]")]
    public class PaymentController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IInvoiceGeneratorService _invoiceGeneratorService;
        private readonly ILogger<PaymentController> _logger;
        private readonly EmailService _emailService;

        public PaymentController(AppDbContext context, IInvoiceGeneratorService invoiceGeneratorService, ILogger<PaymentController> logger, EmailService emailService)
        {
            _context = context;
            _invoiceGeneratorService = invoiceGeneratorService;
            _logger = logger;
            _emailService = emailService;
        }

        private async Task<User?> GetUserFromApiKeyAsync()
        {
            if (!Request.Headers.TryGetValue("X-API-KEY", out var apiKeyHeader))
                return null;

            var apiKey = apiKeyHeader.ToString(); 

            var user = await _context.Users.FirstOrDefaultAsync(u => u.ApiKey == apiKey);

            return user?.ApiKeyExpirationDate > DateTime.UtcNow ? user : null;
        }

        [HttpPut("mark-paid/{factureId}")]
        [Authorize]
        public async Task<IActionResult> MarkFactureAsPaid(Guid factureId, [FromBody] PaymentInfoDto paymentInfo)
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            // Validate payment method - ONLY accept 'cod' or 'bank'
            if (paymentInfo.PaymentMethod != "cod" && paymentInfo.PaymentMethod != "bank")
                return BadRequest("Only cash on delivery (cod) and bank transfer (bank) payment methods are supported.");
        
            var facture = await _context.Factures
                .Include(f => f.SubOrder)
                    .ThenInclude(so => so.GlobalOrder)
                .Include(f => f.SubOrder)
                    .ThenInclude(so => so.Entreprise)
                .FirstOrDefaultAsync(f => f.FactureId == factureId);

            if (facture == null)
                return NotFound($"Facture with ID {factureId} not found.");

            // Verify that the user owns this facture
            if (facture.SubOrder.GlobalOrder.UserId != user.Id)
                return Forbid("You do not have permission to access this facture.");

            if (facture.IsPaid)
                return BadRequest("This facture has already been paid.");

            try
            {
                // Update facture as paid
                facture.IsPaid = true;
                facture.PaidAt = DateTime.UtcNow;
                facture.PaymentMethod = paymentInfo.PaymentMethod;

                // Also update the related Order status and payment properties
                var globalOrder = facture.SubOrder.GlobalOrder;
                if (globalOrder != null)
                {
                    // Set the Order's IsPaid property instead of changing status
                    globalOrder.IsPaid = true;
                    globalOrder.PaidAt = DateTime.UtcNow;
                    globalOrder.PaymentMethod = paymentInfo.PaymentMethod;
                    
                    _logger.LogInformation("Order {OrderId} marked as paid", globalOrder.OrderId);
                }

                // Always regenerate the PDF to reflect the new payment status
                try
                {
                    // Delete existing PDF if it exists
                    if (!string.IsNullOrEmpty(facture.PdfPath))
                    {
                        var wwwrootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                        var existingFilePath = Path.Combine(wwwrootPath, facture.PdfPath);
                        
                        if (System.IO.File.Exists(existingFilePath))
                        {
                            try
                            {
                                System.IO.File.Delete(existingFilePath);
                                _logger.LogInformation("Deleted existing PDF at {Path} to regenerate with new payment status", existingFilePath);
                            }
                            catch (Exception deleteEx)
                            {
                                _logger.LogWarning(deleteEx, "Failed to delete existing PDF at {Path}", existingFilePath);
                                // Continue even if deletion fails
                            }
                        }
                    }
                    
                    // Generate new PDF with updated payment status
                    var pdfPath = await _invoiceGeneratorService.GenerateInvoicePdfAsync(factureId);
                    facture.PdfPath = pdfPath;
                    _logger.LogInformation("Successfully regenerated invoice PDF for {FactureId} with PAID status", factureId);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to regenerate PDF for facture {FactureId} after marking as paid", factureId);
                    // Continue with marking as paid even if PDF generation fails
                }

                await _context.SaveChangesAsync();
                
                _logger.LogInformation("Facture {FactureId} marked as paid using {PaymentMethod}", 
                    factureId, paymentInfo.PaymentMethod);

                // Send payment confirmation email
                try
                {
                    // Get shipping address first, then fall back to user email
                    var shippingAddress = await _context.ShippingAddresses
                        .FirstOrDefaultAsync(sa => sa.OrderId == globalOrder.OrderId);
                        
                    string customerEmail = shippingAddress?.Email ?? user.Email ?? "";
                    
                    if (!string.IsNullOrEmpty(customerEmail))
                    {
                        // Ensure we have a valid PDF to attach to the email
                        if (string.IsNullOrEmpty(facture.PdfPath))
                        {
                            _logger.LogInformation("No PDF path found for facture {FactureId}, generating now...", factureId);
                            try
                            {
                                // Generate a new PDF
                                var pdfPath = await _invoiceGeneratorService.GenerateInvoicePdfAsync(factureId);
                                if (!string.IsNullOrEmpty(pdfPath))
                                {
                                    facture.PdfPath = pdfPath;
                                    await _context.SaveChangesAsync();
                                    _logger.LogInformation("Successfully generated PDF at {Path}", pdfPath);
                                }
                            }
                            catch (Exception pdfEx)
                            {
                                _logger.LogError(pdfEx, "Failed to generate PDF for facture {FactureId}", factureId);
                                // Continue even if PDF generation fails
                            }
                        }
                        else
                        {
                            // Verify the file exists
                            string fullPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", facture.PdfPath);
                            if (!System.IO.File.Exists(fullPath))
                            {
                                _logger.LogWarning("PDF file not found at {Path}, regenerating...", fullPath);
                                try
                                {
                                    // Try to regenerate the PDF
                                    var pdfPath = await _invoiceGeneratorService.GenerateInvoicePdfAsync(factureId);
                                    if (!string.IsNullOrEmpty(pdfPath))
                                    {
                                        facture.PdfPath = pdfPath;
                                        await _context.SaveChangesAsync();
                                        _logger.LogInformation("Successfully regenerated PDF at {Path}", pdfPath);
                                    }
                                }
                                catch (Exception pdfEx)
                                {
                                    _logger.LogError(pdfEx, "Failed to regenerate PDF for facture {FactureId}", factureId);
                                }
                            }
                        }
                        
                        _logger.LogInformation("Sending payment confirmation email to {Email}", customerEmail);
                        await _emailService.SendPaymentConfirmationEmailAsync(
                            facture,
                            customerEmail,
                            shippingAddress?.FullName ?? user.FullName ?? "Customer"
                        );
                    }
                }
                catch (Exception emailEx)
                {
                    _logger.LogError(emailEx, "Failed to send payment confirmation email for facture {FactureId}", factureId);
                    // Continue with the response even if email fails
                }

                return Ok(new { message = "Payment successful", factureId = facture.FactureId });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking facture {FactureId} as paid", factureId);
                return StatusCode(500, "An error occurred while processing the payment.");
            }
        }

        [HttpPut("mark-pending/{factureId}")]
        [Authorize]
        public async Task<IActionResult> MarkFactureAsPending(Guid factureId, [FromBody] BankTransferDto transferInfo)
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            // Validate payment method - ONLY accept 'cod' or 'bank'
            if (transferInfo.PaymentMethod != "cod" && transferInfo.PaymentMethod != "bank")
                return BadRequest("Only cash on delivery (cod) and bank transfer (bank) payment methods are supported.");

            try
            {
                // First check if this is a devis ID
                var devis = await _context.Devis
                    .Include(d => d.DevisItems)
                    .Include(d => d.Entreprise)
                    .FirstOrDefaultAsync(d => d.DevisId == factureId);

                if (devis != null)
                {
                    _logger.LogInformation("Creating facture from devis {DevisId} for bank transfer", factureId);
                    
                    // Create a new facture from the devis directly
                    var factureCode = "FACT-" + devis.DevisCode.Substring(6); // Convert DEVIS-xxx to FACT-xxx
                    
                    // Use a transaction to ensure all operations succeed or fail together
                    using var transaction = await _context.Database.BeginTransactionAsync();
                    try
                    {
                        // Create order structure
                        var order = new Order
                        {
                            OrderId = Guid.NewGuid(),
                            UserId = user.Id,
                            Status = OrderStatus.Processing,
                            CreatedAt = DateTime.UtcNow,
                            TotalAmount = devis.TotalAmount,
                            PaymentMethod = transferInfo.PaymentMethod
                        };
                        
                        var subOrder = new SubOrder
                        {
                            SubOrderId = Guid.NewGuid(),
                            GlobalOrderId = order.OrderId,
                            GlobalOrder = order,
                            EntrepriseId = devis.EntrepriseId
                        };
                        
                        var newFacture = new Facture
                        {
                            FactureId = Guid.NewGuid(),
                            SubOrderId = subOrder.SubOrderId,
                            SubOrder = subOrder,
                            FactureCode = factureCode,
                            GeneratedAt = DateTime.UtcNow,
                            IsPaid = false,
                            PaymentStatus = PaymentStatus.Pending,
                            PaymentMethod = transferInfo.PaymentMethod,
                            TotalAmount = devis.TotalAmount,
                            ClientId = user.Id
                        };
                        
                        // Add items from devis to the order
                        var orderItems = devis.DevisItems.Select(item => new OrderItem
                        {
                            OrderItemId = Guid.NewGuid(),
                            SubOrderId = subOrder.SubOrderId,
                            OrderId = order.OrderId, // Add the OrderId reference
                            ProductId = item.ProductId,
                            Quantity = item.Quantity,
                            UnitPrice = item.UnitPrice
                        }).ToList();
                        
                        // Calculate the total amount from the order items
                        decimal totalAmount = orderItems.Sum(item => item.Quantity * item.UnitPrice);
                        
                        // Ensure the total amount is correctly set in all related entities
                        order.TotalAmount = totalAmount;
                        subOrder.TotalAmount = totalAmount;
                        newFacture.TotalAmount = totalAmount;
                        
                        // Save all entities
                        _context.Orders.Add(order);
                        _context.SubOrders.Add(subOrder);
                        _context.Factures.Add(newFacture);
                        _context.OrderItems.AddRange(orderItems);
                        
                        // Update devis status
                        devis.Status = "Accepted";
                        
                        await _context.SaveChangesAsync();
                        
                        // Generate the invoice PDF
                        try {
                            var pdfPath = await _invoiceGeneratorService.GenerateInvoicePdfAsync(newFacture.FactureId);
                            newFacture.PdfPath = pdfPath;
                            await _context.SaveChangesAsync();
                        }
                        catch (Exception pdfEx) {
                            _logger.LogError(pdfEx, "Failed to generate PDF for new facture {FactureId} from devis {DevisId}", 
                                newFacture.FactureId, devis.DevisId);
                            // Continue even if PDF generation fails
                        }
                        
                        // Commit the transaction
                        await transaction.CommitAsync();
                        
                        // Continue processing with the new facture ID
                        return await ProcessBankTransferAsync(newFacture.FactureId, transferInfo, user);
                    }
                    catch (Exception ex)
                    {
                        // Log the error and rollback the transaction
                        _logger.LogError(ex, "Failed to create facture from devis {DevisId}", devis.DevisId);
                        await transaction.RollbackAsync();
                        throw; // Re-throw to return appropriate error response
                    }
                }

                // Original facture processing logic
                var facture = await _context.Factures
                    .Include(f => f.SubOrder)
                    .ThenInclude(so => so.GlobalOrder)
                    .Include(f => f.SubOrder)
                        .ThenInclude(so => so.Entreprise)
                    .FirstOrDefaultAsync(f => f.FactureId == factureId);

                if (facture == null)
                    return NotFound($"Facture with ID {factureId} not found.");

                return await ProcessBankTransferAsync(factureId, transferInfo, user);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing devis or facture with ID {Id}", factureId);
                return StatusCode(500, "An error occurred while processing the payment.");
            }
        }

        // Helper method to process bank transfers and COD payments
        private async Task<IActionResult> ProcessBankTransferAsync(Guid factureId, BankTransferDto transferInfo, User user)
        {
            try
            {
                var facture = await _context.Factures
                    .Include(f => f.SubOrder)
                    .ThenInclude(so => so.GlobalOrder)
                    .Include(f => f.SubOrder)
                        .ThenInclude(so => so.Entreprise)
                    .FirstOrDefaultAsync(f => f.FactureId == factureId);

                if (facture == null)
                    return NotFound($"Facture with ID {factureId} not found.");

                // Verify the user owns this facture
                if (facture.SubOrder.GlobalOrder.UserId != user.Id)
                    return Forbid("You do not have permission to access this facture.");

                if (facture.IsPaid)
                    return BadRequest("This invoice has already been paid.");

                // Handle based on payment method
                if (transferInfo.PaymentMethod == "bank")
                {
                    // Instead of creating transfers for all enterprises in the order,
                    // we'll only create a transfer for the specific facture being paid
                    _logger.LogInformation("Processing bank transfer for facture {FactureId} only", factureId);
                    
                    // Create a single bank transfer record for this facture
                    var bankTransfer = new BankTransfer
                    {
                        Id = Guid.NewGuid(),
                        FactureId = facture.FactureId,
                        FactureCode = facture.FactureCode,
                        ClientId = user.Id,
                        ClientName = transferInfo.ClientName ?? user.FullName,
                        ClientEmail = transferInfo.ClientEmail ?? user.Email,
                        Amount = facture.TotalAmount,
                        Reference = transferInfo.Reference ?? facture.FactureCode,
                        Date = DateTime.UtcNow,
                        Status = "pending",
                        EntrepriseId = facture.SubOrder.EntrepriseId,
                        EntrepriseName = facture.SubOrder.Entreprise?.Name ?? "Unknown Enterprise"
                    };
                    
                    _context.BankTransfers.Add(bankTransfer);
                    _logger.LogInformation("Created bank transfer for enterprise {EntrepriseName} ({EntrepriseId}) with facture {FactureCode}", 
                        bankTransfer.EntrepriseName, bankTransfer.EntrepriseId, bankTransfer.FactureCode);

                    // Set HasBankTransferData flag to true
                    facture.HasBankTransferData = true;
                    _logger.LogInformation("Setting HasBankTransferData flag to true for facture {FactureId}", facture.FactureId);
                }

                // Update facture payment status
                facture.PaymentStatus = PaymentStatus.Pending;
                facture.IsPaid = false;
                facture.PaymentMethod = transferInfo.PaymentMethod;

                // Update order status
                var order = facture.SubOrder.GlobalOrder;
                if (order != null)
                {
                    order.Status = OrderStatus.Processing;
                    order.PaymentMethod = transferInfo.PaymentMethod;
                }

                // Regenerate PDF with pending status if requested
                if (transferInfo.RegeneratePdf)
                {
                    try
                    {
                        // Delete existing PDF if it exists
                        if (!string.IsNullOrEmpty(facture.PdfPath))
                        {
                            var wwwrootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                            var existingFilePath = Path.Combine(wwwrootPath, facture.PdfPath);
                            
                            if (System.IO.File.Exists(existingFilePath))
                            {
                                try
                                {
                                    System.IO.File.Delete(existingFilePath);
                                    _logger.LogInformation("Deleted existing PDF at {Path} to regenerate with pending status", existingFilePath);
                                }
                                catch (Exception deleteEx)
                                {
                                    _logger.LogWarning(deleteEx, "Failed to delete existing PDF at {Path}", existingFilePath);
                                    // Continue even if deletion fails
                                }
                            }
                        }
                        
                        // Generate new PDF with updated payment status
                        var pdfPath = await _invoiceGeneratorService.GenerateInvoicePdfAsync(factureId);
                        facture.PdfPath = pdfPath;
                        _logger.LogInformation("Successfully regenerated invoice PDF for {FactureId} with PENDING status", factureId);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to regenerate PDF for facture {FactureId} after marking as pending", factureId);
                        // Continue with marking as pending even if PDF generation fails
                    }
                }
                
                await _context.SaveChangesAsync();
                
                _logger.LogInformation("Facture {FactureId} marked as pending using {PaymentMethod}", 
                    factureId, transferInfo.PaymentMethod);

                string paymentMethodMessage = transferInfo.PaymentMethod == "bank" 
                    ? "Payment pending verification" 
                    : "Cash on delivery payment confirmed";

                return Ok(new { 
                    message = paymentMethodMessage, 
                    factureId = facture.FactureId,
                    factureCode = facture.FactureCode,
                    entrepriseId = facture.SubOrder.EntrepriseId,
                    entrepriseName = facture.SubOrder.Entreprise?.Name ?? "Unknown Enterprise",
                    amount = facture.TotalAmount,
                    singleInvoicePayment = true  // Flag indicating this is a single invoice payment
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking facture {FactureId} as pending", factureId);
                return StatusCode(500, "An error occurred while processing the payment.");
            }
        }

        [HttpGet("bank-transfers")]
        [Authorize]
        public async Task<IActionResult> GetBankTransfers()
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            // Check if user is Admin or EntrepriseAdmin
            if (user.Role != "Admin" && user.Role != "EntrepriseAdmin" && !user.IsOwner)
                return Forbid("Only admins can access bank transfer information.");

            try
            {
                List<BankTransfer> transfers;

                if (user.Role == "Admin")
                {
                    // Admin can see all transfers
                    transfers = await _context.BankTransfers
                        .OrderByDescending(t => t.Date)
                        .ToListAsync();
                }
                else
                {
                    // EntrepriseAdmin/Owner can only see transfers for their enterprise
                    // First, get the EntrepriseId for this admin
                    var entrepriseAdmin = await _context.EntrepriseAdmins
                        .FirstOrDefaultAsync(ea => ea.UserId == user.Id);

                    if (entrepriseAdmin == null && !user.IsOwner)
                        return NotFound("No associated enterprise found for this admin.");

                    var entrepriseId = entrepriseAdmin?.EntrepriseId ?? user.OwnedEntrepriseId;

                    if (entrepriseId == null || entrepriseId == Guid.Empty)
                        return NotFound("No enterprise associated with this user.");

                    transfers = await _context.BankTransfers
                        .Where(t => t.EntrepriseId == entrepriseId)
                        .OrderByDescending(t => t.Date)
                        .ToListAsync();
                }

                return Ok(transfers);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving bank transfers");
                return StatusCode(500, "An error occurred while retrieving bank transfers.");
            }
        }

        [HttpPut("approve-transfer/{transferId}")]
        [Authorize]
        public async Task<IActionResult> ApproveTransfer(Guid transferId)
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            // Check if user is Admin or EntrepriseAdmin
            if (user.Role != "Admin" && user.Role != "EntrepriseAdmin" && !user.IsOwner)
                return Forbid("Only admins can approve bank transfers.");

            try
            {
                var transfer = await _context.BankTransfers
                    .Include(t => t.Facture)
                        .ThenInclude(f => f.SubOrder)
                            .ThenInclude(so => so.GlobalOrder)
                    .Include(t => t.Facture)
                        .ThenInclude(f => f.SubOrder)
                            .ThenInclude(so => so.Entreprise)
                    .FirstOrDefaultAsync(t => t.Id == transferId);

                if (transfer == null)
                    return NotFound($"Transfer with ID {transferId} not found.");

                // Check if user has permission to approve this transfer
                if (user.Role == "EntrepriseAdmin" || user.IsOwner)
                {
                    var entrepriseAdmin = await _context.EntrepriseAdmins
                        .FirstOrDefaultAsync(ea => ea.UserId == user.Id);

                    var entrepriseId = entrepriseAdmin?.EntrepriseId ?? user.OwnedEntrepriseId;

                    if (entrepriseId == null || entrepriseId == Guid.Empty || entrepriseId != transfer.EntrepriseId)
                        return Forbid("You don't have permission to approve this transfer.");
                }

                // Check if transfer is already processed
                if (transfer.Status != "pending")
                    return BadRequest("This transfer has already been processed.");

                // Get the global order ID and facture ID
                var globalOrderId = transfer.Facture.SubOrder.GlobalOrderId;
                var factureId = transfer.FactureId;
                
                // MODIFIED: Only approve this specific transfer, not all transfers for the order
                transfer.Status = "approved";
                _logger.LogInformation("Marking bank transfer {TransferId} as approved for enterprise {EnterpriseId}", 
                    transfer.Id, transfer.EntrepriseId);
                
                // Get the specific facture related to this transfer
                var facture = await _context.Factures
                    .FirstOrDefaultAsync(f => f.FactureId == factureId);
                
                if (facture != null)
                {
                    // Mark this specific facture as paid
                    facture.IsPaid = true;
                    facture.PaidAt = DateTime.UtcNow;
                    facture.PaymentStatus = PaymentStatus.Paid;
                    _logger.LogInformation("Marking facture {FactureId} as paid", facture.FactureId);
                }
                
                // Check if all transfers for this global order are now approved
                var allTransfersForOrder = await _context.BankTransfers
                    .Include(t => t.Facture)
                        .ThenInclude(f => f.SubOrder)
                    .Where(t => t.Facture.SubOrder.GlobalOrderId == globalOrderId)
                    .ToListAsync();
                
                bool allApproved = allTransfersForOrder.All(t => t.Status == "approved");
                
                // Only update the global order status if ALL transfers are approved
                if (allApproved)
                {
                    _logger.LogInformation("All transfers for order {OrderId} are now approved, updating order status", globalOrderId);
                    
                    // Update the global order status
                    var order = await _context.Orders.FindAsync(globalOrderId);
                    if (order != null)
                    {
                        order.Status = OrderStatus.Processing;
                        order.IsPaid = true;
                        order.PaidAt = DateTime.UtcNow;
                        _logger.LogInformation("Updated global order {OrderId} status to Processing and IsPaid=true", order.OrderId);
                    }
                }
                else
                {
                    _logger.LogInformation("Not all transfers for order {OrderId} are approved yet. Waiting for all enterprises to approve.", globalOrderId);
                }

                await _context.SaveChangesAsync();
                
                // Regenerate PDF for the approved facture to reflect paid status
                if (facture != null)
                {
                    try
                    {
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
                                    _logger.LogInformation("Deleted existing PDF at {Path} to regenerate with PAID status", existingFilePath);
                                }
                                catch (Exception deleteEx)
                                {
                                    _logger.LogWarning(deleteEx, "Failed to delete existing PDF at {Path}", existingFilePath);
                                    // Continue even if deletion fails
                                }
                            }
                        }
                        
                        // Generate new PDF with updated payment status
                        var newPdfPath = await _invoiceGeneratorService.GenerateInvoicePdfAsync(facture.FactureId);
                        
                        // Update the facture record with the new PDF path
                        facture.PdfPath = newPdfPath;
                        _logger.LogInformation("Successfully regenerated invoice PDF for {FactureId} with PAID status", facture.FactureId);
                    }
                    catch (Exception pdfEx)
                    {
                        _logger.LogError(pdfEx, "Failed to regenerate PDF for facture {FactureId} after approving transfer", facture.FactureId);
                        // Continue with processing even if PDF generation fails
                    }
                    
                    await _context.SaveChangesAsync();
                }

                // Send payment confirmation email to the client
                try
                {
                    // Send confirmation email for the original facture
                    await _emailService.SendPaymentConfirmationEmailAsync(
                        transfer.Facture,
                        transfer.ClientEmail,
                        transfer.ClientName
                    );
                    
                    _logger.LogInformation("Sent payment confirmation email to {Email} for facture {FactureId}", 
                        transfer.ClientEmail, transfer.FactureId);
                }
                catch (Exception emailEx)
                {
                    _logger.LogError(emailEx, "Failed to send payment confirmation email for facture {FactureId}", transfer.FactureId);
                    // Continue with the response even if email fails
                }

                return Ok(new { 
                    message = "Transfer approved successfully",
                    transfersAffected = 1,
                    allTransfersApproved = allApproved,
                    factureId = factureId
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error approving transfer {TransferId}", transferId);
                return StatusCode(500, "An error occurred while approving the transfer.");
            }
        }

        [HttpPut("reject-transfer/{transferId}")]
        [Authorize]
        public async Task<IActionResult> RejectTransfer(Guid transferId)
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            // Check if user is Admin or EntrepriseAdmin
            if (user.Role != "Admin" && user.Role != "EntrepriseAdmin" && !user.IsOwner)
                return Forbid("Only admins can reject bank transfers.");

            try
            {
                var transfer = await _context.BankTransfers
                    .Include(t => t.Facture)
                        .ThenInclude(f => f.SubOrder)
                            .ThenInclude(so => so.GlobalOrder)
                    .Include(t => t.Facture)
                        .ThenInclude(f => f.SubOrder)
                            .ThenInclude(so => so.Entreprise)
                    .FirstOrDefaultAsync(t => t.Id == transferId);

                if (transfer == null)
                    return NotFound($"Transfer with ID {transferId} not found.");

                // Check if user has permission to reject this transfer
                if (user.Role == "EntrepriseAdmin" || user.IsOwner)
                {
                    var entrepriseAdmin = await _context.EntrepriseAdmins
                        .FirstOrDefaultAsync(ea => ea.UserId == user.Id);

                    var entrepriseId = entrepriseAdmin?.EntrepriseId ?? user.OwnedEntrepriseId;

                    if (entrepriseId == null || entrepriseId == Guid.Empty || entrepriseId != transfer.EntrepriseId)
                        return Forbid("You don't have permission to reject this transfer.");
                }

                // Check if transfer is already processed
                if (transfer.Status != "pending")
                    return BadRequest("This transfer has already been processed.");

                // Get the global order ID and facture ID
                var globalOrderId = transfer.Facture.SubOrder.GlobalOrderId;
                var factureId = transfer.FactureId;
                var clientId = transfer.ClientId; // Save for notification
                
                // MODIFIED: Only reject this specific transfer, not all transfers for the order
                transfer.Status = "rejected";
                _logger.LogInformation("Marking bank transfer {TransferId} as rejected for enterprise {EnterpriseId}", 
                    transfer.Id, transfer.EntrepriseId);
                
                // Mark facture as rejected but don't update the global order yet
                var facture = await _context.Factures
                    .FirstOrDefaultAsync(f => f.FactureId == factureId);
                
                if (facture != null)
                {
                    facture.PaymentStatus = PaymentStatus.Rejected;
                    _logger.LogInformation("Marking facture {FactureId} as rejected", facture.FactureId);
                }
                
                // Check if this is the only pending transfer or if all other transfers are already rejected
                var allTransfersForOrder = await _context.BankTransfers
                    .Include(t => t.Facture)
                        .ThenInclude(f => f.SubOrder)
                    .Where(t => t.Facture.SubOrder.GlobalOrderId == globalOrderId)
                    .ToListAsync();
                
                // If all transfers are either rejected or this was the last pending one
                bool allRejectedOrApproved = allTransfersForOrder.All(t => 
                    t.Status == "rejected" || 
                    t.Status == "approved" || 
                    t.Id == transferId); // This one is getting rejected
                
                bool anyApproved = allTransfersForOrder.Any(t => t.Status == "approved");
                
                // Only cancel the order if ALL transfers are rejected and NONE are approved
                if (allRejectedOrApproved && !anyApproved)
                {
                    _logger.LogInformation("All transfers for order {OrderId} are now rejected, updating order status to Canceled", globalOrderId);
                    
                    // Update order status to Canceled
                    var order = await _context.Orders.FindAsync(globalOrderId);
                    if (order != null)
                    {
                        order.Status = OrderStatus.Canceled;
                        _logger.LogInformation("Updated global order {OrderId} status to Canceled", order.OrderId);
                    }
                }
                else
                {
                    _logger.LogInformation("Not all transfers for order {OrderId} are rejected, or some are approved. Order remains active.", globalOrderId);
                }

                await _context.SaveChangesAsync();

                // Return the data needed by the frontend
                var result = new { 
                    message = "Transfer rejected successfully",
                    factureId = transfer.FactureId,
                    clientId = clientId,
                    status = "rejected",
                    transferId = transferId,
                    orderCanceled = allRejectedOrApproved && !anyApproved
                };
                
                // Send notification to the client about the rejection
                try
                {
                    // Define a base URL for the application
                    string baseUrl = "http://localhost:5173"; // Default fallback URL
                    
                    await _emailService.SendEmailAsync(
                        transfer.ClientEmail,
                        "Payment Rejected - Your Bank Transfer",
                        $@"
                        <html>
                        <head>
                            <style>
                                body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                                .container {{ max-width: 600px; margin: 0 auto; padding: 20px; }}
                                .header {{ background-color: #e11d48; color: white; padding: 10px 20px; text-align: center; border-radius: 5px 5px 0 0; }}
                                .content {{ padding: 20px; border: 1px solid #ddd; background-color: #faf9ff; }}
                                .details {{ margin: 20px 0; background-color: #f3f4f6; padding: 15px; border-radius: 5px; border-left: 4px solid #e11d48; }}
                                .button {{ display: inline-block; background-color: #4f46e5; color: white !important; padding: 10px 20px; text-decoration: none; border-radius: 5px; margin-top: 15px; font-weight: bold; }}
                            </style>
                        </head>
                        <body>
                            <div class='container'>
                                <div class='header'>
                                    <h2>Bank Transfer Rejected</h2>
                                </div>
                                <div class='content'>
                                    <p>Hello {transfer.ClientName},</p>
                                    <p>We regret to inform you that your bank transfer payment for {transfer.EntrepriseName} has been rejected.</p>
                                    
                                    <div class='details'>
                                        <p><strong>Invoice Number:</strong> {transfer.FactureCode}</p>
                                        <p><strong>Amount:</strong> {transfer.Amount.ToString("C")}</p>
                                        <p><strong>Reference:</strong> {transfer.Reference}</p>
                                        <p><strong>Enterprise:</strong> {transfer.EntrepriseName}</p>
                                    </div>
                                    
                                    <p>Please contact our customer service team if you have any questions or would like to arrange an alternative payment method.</p>
                                    
                                    <p style='text-align: center;'>
                                        <a href='{baseUrl}/factures?paymentMethod=bank&status=rejected&factureId={transfer.FactureId}' class='button'>View Invoice Details</a>
                                    </p>
                                </div>
                            </div>
                        </body>
                        </html>"
                    );
                    _logger.LogInformation("Rejection email sent to user {Email} about rejected bank transfer", transfer.ClientEmail);
                }
                catch (Exception notifyEx)
                {
                    _logger.LogError(notifyEx, "Failed to send rejection email to user {Email}", transfer.ClientEmail);
                }

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error rejecting transfer {TransferId}", transferId);
                return StatusCode(500, "An error occurred while rejecting the transfer.");
            }
        }

        [HttpGet("client-transfers")]
        [Authorize]
        public async Task<IActionResult> GetClientTransfers()
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            try
            {
                // Get bank transfers for this client with related facture data
                var transfers = await _context.BankTransfers
                    .Where(t => t.ClientId == user.Id)
                    .Include(t => t.Facture) // Include the facture data
                    .OrderByDescending(t => t.Date)
                    .Select(t => new {
                        Id = t.Id,
                        FactureId = t.FactureId,
                        FactureCode = t.FactureCode,
                        ClientId = t.ClientId,
                        ClientName = t.ClientName,
                        ClientEmail = t.ClientEmail,
                        Amount = t.Amount,
                        Reference = t.Reference,
                        Date = t.Date,
                        Status = t.Status,
                        EntrepriseId = t.EntrepriseId,
                        EntrepriseName = t.EntrepriseName,
                        Notes = t.Notes,
                        HasBankTransferData = t.Facture.HasBankTransferData,
                        IsPaid = t.Facture.IsPaid
                    })
                    .ToListAsync();

                _logger.LogInformation("Retrieved {Count} bank transfers for client {ClientId}", 
                    transfers.Count, user.Id);
                    
                // Also get invoices with bank payment method that don't have a transfer yet
                var bankInvoicesWithoutTransfer = await _context.Factures
                    .Where(f => f.ClientId == user.Id 
                        && f.PaymentMethod == "bank" 
                        && f.IsPaid == false
                        && !_context.BankTransfers.Any(t => t.FactureId == f.FactureId))
                    .Include(f => f.SubOrder)
                        .ThenInclude(so => so.Entreprise)
                    .Select(f => new {
                        Id = Guid.Empty,
                        FactureId = f.FactureId,
                        FactureCode = f.FactureCode,
                        ClientId = user.Id,
                        ClientName = user.FullName,
                        ClientEmail = user.Email,
                        Amount = f.TotalAmount,
                        Reference = f.FactureCode,
                        Date = f.GeneratedAt,
                        Status = "none", // No transfer exists yet
                        EntrepriseId = f.SubOrder.EntrepriseId,
                        EntrepriseName = f.SubOrder.Entreprise != null ? f.SubOrder.Entreprise.Name : "Unknown Enterprise",
                        Notes = (string)null,
                        HasBankTransferData = f.HasBankTransferData,
                        IsPaid = f.IsPaid
                    })
                    .ToListAsync();
                
                // Combine both lists
                var allTransfers = transfers.Concat(bankInvoicesWithoutTransfer).ToList();

                return Ok(allTransfers);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving client bank transfers for user {UserId}", user.Id);
                return StatusCode(500, "An error occurred while retrieving bank transfers.");
            }
        }

        [HttpGet("transfer-status/{factureId}")]
        [Authorize]
        public async Task<IActionResult> GetTransferStatus(Guid factureId)
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            try
            {
                // First get the facture to check for HasBankTransferData
                var facture = await _context.Factures
                    .FirstOrDefaultAsync(f => f.FactureId == factureId);

                if (facture == null)
                    return NotFound($"Facture with ID {factureId} not found");

                // Get bank transfer for this facture
                var transfer = await _context.BankTransfers
                    .FirstOrDefaultAsync(t => t.FactureId == factureId);

                if (transfer == null)
                {
                    // Even if there's no transfer record, we want to return the HasBankTransferData flag
                    return Ok(new 
                    { 
                        status = "none", // Indicate no transfer exists
                        factureId = factureId,
                        amount = facture.TotalAmount,
                        hasBankTransferData = facture.HasBankTransferData,
                        isPaid = facture.IsPaid
                    });
                }

                // Check if this client owns the transfer
                if (transfer.ClientId != user.Id)
                    return Forbid("You do not have permission to access this transfer.");

                return Ok(new 
                { 
                    status = transfer.Status,
                    date = transfer.Date,
                    factureId = transfer.FactureId,
                    amount = transfer.Amount,
                    hasBankTransferData = facture.HasBankTransferData,
                    isPaid = facture.IsPaid
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving transfer status for facture {FactureId}", factureId);
                return StatusCode(500, "An error occurred while retrieving transfer status.");
            }
        }
    }

    public class PaymentInfoDto
    {
        public string PaymentMethod { get; set; }
    }

    public class BankTransferDto : PaymentInfoDto
    {
        public string? ClientName { get; set; }
        public string? ClientEmail { get; set; }
        public Guid? ClientId { get; set; }
        public string? Reference { get; set; }
        public decimal? Amount { get; set; }
        public Guid? EntrepriseId { get; set; }
        public string? EntrepriseName { get; set; }
        public bool RegeneratePdf { get; set; }
    }
} 
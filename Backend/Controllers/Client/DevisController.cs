using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.DTO;
using PfeNexusApi.Models;
using PfeNexusApi.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using System.Transactions;

namespace PfeNexusApi.Controllers.Client
{
    [Route("api/[controller]")]
    [ApiController]
    public class DevisController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IDevisService _devisService;
        private readonly IDevisPdfGeneratorService _devisPdfGeneratorService;

        public DevisController(
            AppDbContext context, 
            IDevisService devisService,
            IDevisPdfGeneratorService devisPdfGeneratorService)
        {
            _context = context;
            _devisService = devisService;
            _devisPdfGeneratorService = devisPdfGeneratorService;
        }

        private async Task<User?> GetUserFromApiKeyAsync()
        {
            if (!Request.Headers.TryGetValue("X-API-KEY", out var apiKeyHeader))
                return null;

            var apiKey = apiKeyHeader.ToString();

            var user = await _context.Users.FirstOrDefaultAsync(u => u.ApiKey == apiKey);

            return user?.ApiKeyExpirationDate > DateTime.UtcNow ? user : null;
        }

        // GET: api/devis/clients
        [HttpGet("clients")]
        [Authorize(Roles = "EntrepriseAdmin")]
        public async Task<ActionResult<IEnumerable<object>>> GetClientsForEntreprise()
        {
            try
            {
                var user = await GetUserFromApiKeyAsync();
                if (user == null)
                    return Unauthorized("Invalid or expired API key.");

                if (user.Role != "EntrepriseAdmin" || !user.EntrepriseId.HasValue)
                    return Forbid("You don't have permission to access client data");

                var entrepriseId = user.EntrepriseId.Value;

                // Get all clients for this enterprise
                var clients = await _context.Users
                    .Where(u => u.Role == "Client" && 
                           (u.EntrepriseId == entrepriseId || 
                            _context.Devis.Any(d => d.ClientId == u.Id && d.EntrepriseId == entrepriseId)))
                    .Select(u => new {
                        id = u.Id,
                        fullName = u.FullName,
                        email = u.Email,
                        phone = u.PhoneNumber,
                        role = u.Role
                    })
                    .ToListAsync();

                return Ok(clients);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error fetching clients: {ex.Message}");
                return StatusCode(500, "An error occurred while retrieving client data");
            }
        }

        // GET: api/devis/clients/search
       // GET: api/devis/clients/search?email=...
[HttpGet("clients/search")]
[Authorize(Roles = "EntrepriseAdmin")]
public async Task<ActionResult<IEnumerable<object>>> SearchClientsByEmail([FromQuery] string email)
{
    if (string.IsNullOrWhiteSpace(email))
        return BadRequest("Email is required");

    // Case-insensitive search using ILike (PostgreSQL)
    var clients = await _context.Users
        .Where(u => u.Role == "Client" &&
                    EF.Functions.ILike(u.Email, $"%{email}%"))
        .Select(u => new {
            id = u.Id,
            fullName = u.FullName,
            email = u.Email,
            phone = u.PhoneNumber
        })
        .ToListAsync();

    return Ok(clients);
}


        // GET: api/devis
        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<IEnumerable<DevisDTO>>> GetAllDevis()
        {
            try
            {
                var user = await GetUserFromApiKeyAsync();
                if (user == null)
                    return Unauthorized("Invalid or expired API key.");

                if (user.Role != "Admin")
                    return Forbid("You don't have permission to access all devis");

                var devisList = await _context.Devis
                    .Include(d => d.Client)
                    .Include(d => d.Entreprise)
                    .Include(d => d.DevisItems)
                        .ThenInclude(di => di.Product)
                    .OrderByDescending(d => d.GeneratedAt)
                    .ToListAsync();

                var devisDtos = devisList.Select(MapDevisToDto).ToList();

                return Ok(devisDtos);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error fetching all devis: {ex.Message}");
                return StatusCode(500, "An error occurred while retrieving devis data");
            }
        }

        // GET: api/devis/client
        [HttpGet("client")]
        [Authorize(Roles = "Client")]
        public async Task<ActionResult<object>> GetClientDevis()
        {
            try
            {
                var user = await GetUserFromApiKeyAsync();
                if (user == null)
                    return Unauthorized("Invalid or expired API key.");

                var devisList = await _context.Devis
                    .Include(d => d.Client) 
                    .Include(d => d.Entreprise)
                    .Include(d => d.DevisItems)
                        .ThenInclude(di => di.Product)
                    .Where(d => d.ClientId == user.Id)
                    .OrderByDescending(d => d.GeneratedAt)
                    .ToListAsync();

                var devisDtos = devisList.Select(MapDevisToDto).ToList();
                
                // Return structured response with both quotes and debug info
                var response = new
                {
                    quotes = devisDtos,
                    userId = user.Id,
                    userRole = user.Role,
                    quotesFound = devisDtos.Count,
                    timestamp = DateTime.UtcNow
                };

                return Ok(response);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error fetching client devis: {ex.Message}");
                return StatusCode(500, "An error occurred while retrieving devis data");
            }
        }

        // GET: api/devis/entreprise
        [HttpGet("entreprise")]
[Authorize(Roles = "EntrepriseAdmin")]
public async Task<ActionResult<IEnumerable<DevisDTO>>> GetEntrepriseDevis()
{
    try
    {
        var user = await GetUserFromApiKeyAsync();
        if (user == null)
            return Unauthorized("Invalid or expired API key.");

        if (user.Role != "EntrepriseAdmin" || !user.EntrepriseId.HasValue)
            return Forbid("You don't have permission to access enterprise devis");

        var devisList = await _context.Devis
            .Include(d => d.Client)
            .Include(d => d.DevisItems)
                .ThenInclude(di => di.Product)
            .Where(d =>
                d.EntrepriseId == user.EntrepriseId.Value &&
                d.Client != null &&
                d.DevisItems.Any()) // 
            .OrderByDescending(d => d.GeneratedAt)
            .ToListAsync();

        var devisDtos = devisList.Select(MapDevisToDto).ToList(); // 

        return Ok(devisDtos);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error fetching enterprise devis: {ex.Message}");
        return StatusCode(500, "An error occurred while retrieving devis data");
    }
}


        // GET: api/devis/{devisId}
        [HttpGet("{devisId}")]
        [Authorize]
        public async Task<ActionResult<DevisDTO>> GetDevis(Guid devisId)
        {
            try
            {
                var user = await GetUserFromApiKeyAsync();
                if (user == null)
                    return Unauthorized("Invalid or expired API key.");

                var devis = await _context.Devis
                    .Include(d => d.DevisItems)
                        .ThenInclude(di => di.Product)
                    .Include(d => d.Entreprise)
                    .Include(d => d.Client)
                    .FirstOrDefaultAsync(d => d.DevisId == devisId);

                if (devis == null)
                    return NotFound("Devis not found");

                // Check if user has access to this devis
                bool hasAccess = false;

                // Client who received the devis
                if (devis.ClientId == user.Id)
                    hasAccess = true;

                // Enterprise admin who created the devis
                if (user.Role == "EntrepriseAdmin" && user.EntrepriseId.HasValue && 
                    devis.EntrepriseId == user.EntrepriseId.Value)
                    hasAccess = true;

                // System admin can access all
                if (user.Role == "Admin")
                    hasAccess = true;

                if (!hasAccess)
                    return Forbid("You don't have permission to access this devis");

                var devisDto = MapDevisToDto(devis);

                return Ok(devisDto);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error fetching devis: {ex.Message}");
                return StatusCode(500, "An error occurred while retrieving devis data");
            }
        }

        // POST: api/devis
        [HttpPost]
        [Authorize(Roles = "EntrepriseAdmin")]
        public async Task<ActionResult<DevisDTO>> CreateDevis([FromBody] DevisCreateDTO devisCreateDto)
        {
            try
            {
                var user = await GetUserFromApiKeyAsync();
                if (user == null)
                    return Unauthorized("Invalid or expired API key.");

                // Only enterprise admins can create devis
                if (user.Role != "EntrepriseAdmin" || !user.EntrepriseId.HasValue)
                    return Forbid("You don't have permission to create devis");

                // Validate the enterprise and client exist
                var entreprise = await _context.Entreprises.FindAsync(user.EntrepriseId.Value);
                if (entreprise == null)
                    return BadRequest("Enterprise not found");

                var client = await _context.Users.FindAsync(devisCreateDto.ClientId);
                if (client == null)
                    return BadRequest("Client not found");

                if (client.Role != "Client")
                    return BadRequest("The specified user is not a client");

                // Create transaction to ensure all operations succeed or fail together
                using var transaction = await _context.Database.BeginTransactionAsync();

                try
                {
                    // Generate a unique devis code
                    var devisCode = await _devisService.GenerateDevisCodeAsync(user.EntrepriseId.Value);

                    // Create the devis
                    var devis = new Devis
                    {
                        DevisId = Guid.NewGuid(),
                        DevisCode = devisCode,
                        GeneratedAt = DateTime.UtcNow,
                        ValidUntil = DateTime.UtcNow.AddDays(30), // Set validity to 30 days by default
                        Status = DevisStatus.Pending.ToString(),
                        PdfPath = "pending_generation", // Set a temporary value instead of null
                        TotalAmount = 0, // Will be calculated from items
                        ClientId = devisCreateDto.ClientId,
                        EntrepriseId = user.EntrepriseId.Value
                    };

                    _context.Devis.Add(devis);
                    await _context.SaveChangesAsync();

                    // Process items and calculate total
                    decimal totalAmount = 0;
                    decimal totalVatAmount = 0;
                    decimal totalShipping = 0;
                    var devisItems = new List<DevisItem>();

                    foreach (var itemDto in devisCreateDto.Items)
                    {
                        try
                        {
                            var product = await _context.Products.FindAsync(itemDto.ProductId);
                            if (product == null)
                            {
                                await transaction.RollbackAsync();
                                return BadRequest($"Product with ID {itemDto.ProductId} not found");
                            }

                            // Ensure the product belongs to the enterprise
                            if (product.EntrepriseId != user.EntrepriseId.Value)
                            {
                                await transaction.RollbackAsync();
                                return BadRequest($"Product with ID {itemDto.ProductId} doesn't belong to your enterprise");
                            }

                            var devisItem = new DevisItem
                            {
                                DevisItemId = Guid.NewGuid(),
                                DevisId = devis.DevisId,
                                ProductId = product.Id,
                                Quantity = itemDto.Quantity,
                                UnitPrice = product.Price
                            };

                            devisItems.Add(devisItem);
                            
                            // Apply discount when calculating the total
                            decimal itemPrice = product.Discount > 0 
                                ? product.Price * (1 - (decimal)(product.Discount / 100)) 
                                : product.Price;
                                
                            decimal lineTotal = devisItem.Quantity * itemPrice;
                            totalAmount += lineTotal;
                            
                            // Calculate VAT for this item
                            decimal vatRate = product.VatRate; // Use the product's VAT rate
                            decimal vatAmount = lineTotal * (vatRate / 100m);
                            totalVatAmount += vatAmount;
                            
                            // Add shipping cost if applicable
                            if (!product.FreeShipping)
                            {
                                totalShipping += product.ShippingCost;
                            }
                            
                            Console.WriteLine($"Added product {product.Name} to devis, quantity: {itemDto.Quantity}, price: {product.Price}, discount: {product.Discount}%, final price: {itemPrice}, VAT({vatRate}%): {vatAmount}, shipping: {(product.FreeShipping ? 0 : product.ShippingCost)}");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Error processing product {itemDto.ProductId}: {ex.Message}");
                            await transaction.RollbackAsync();
                            return StatusCode(500, $"Error processing product: {ex.Message}");
                        }
                    }

                    try 
                    {
                        _context.DevisItems.AddRange(devisItems);
                        Console.WriteLine($"Added {devisItems.Count} items to devis");
                    
                        // Calculate final total with VAT and shipping
                        decimal finalTotal = totalAmount + totalVatAmount + totalShipping;
                        Console.WriteLine($"Devis calculation: Subtotal={totalAmount}, VAT={totalVatAmount}, Shipping={totalShipping}, Final Total={finalTotal}");
                        
                        // Update total amount to include VAT and shipping
                        devis.TotalAmount = finalTotal;
                        _context.Entry(devis).State = EntityState.Modified;
                        
                        Console.WriteLine($"Saving changes to database");
                        await _context.SaveChangesAsync();
                        Console.WriteLine($"Successfully saved devis with {devisItems.Count} items, total: {finalTotal}");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error saving devis items: {ex.Message}");
                        if (ex.InnerException != null)
                        {
                            Console.WriteLine($"Inner exception: {ex.InnerException.Message}");
                        }
                        await transaction.RollbackAsync();
                        return StatusCode(500, $"Error saving devis items: {ex.Message}");
                    }

                    // Generate PDF
                    try {
                        var pdfPath = await _devisPdfGeneratorService.GenerateDevisPdfAsync(devis.DevisId);
                        
                        if (!string.IsNullOrEmpty(pdfPath))
                        {
                            devis.PdfPath = pdfPath;
                        }
                        else
                        {
                            // If PDF generation returns empty path, keep the temporary path
                            Console.WriteLine("PDF generation returned empty path - keeping temporary placeholder");
                            // devis.PdfPath is already set to "pending_generation"
                        }
                        
                        _context.Entry(devis).State = EntityState.Modified;
                        await _context.SaveChangesAsync();
                    }
                    catch (Exception ex) {
                        // Log PDF generation failure but don't fail the entire transaction
                        Console.WriteLine($"PDF generation failed: {ex.Message}");
                        // Continue with the temporary PDF path value
                    }

                    await transaction.CommitAsync();

                    // Return the created devis
                    var devisDto = MapDevisToDto(devis);
                    return CreatedAtAction(nameof(GetDevis), new { devisId = devis.DevisId }, devisDto);
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    Console.WriteLine($"Error creating devis: {ex.Message}");
                    return StatusCode(500, "An error occurred while creating the devis");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error creating devis: {ex.Message}");
                return StatusCode(500, "An error occurred while creating the devis");
            }
        }

        // PUT: api/devis/{devisId}/status
[HttpPut("{devisId}/status")]
[Authorize(Roles = "Client")]
public async Task<IActionResult> UpdateDevisStatus(Guid devisId, [FromBody] DevisUpdateDTO devisUpdateDto)
{
    try
    {
        var user = await GetUserFromApiKeyAsync();
        if (user == null)
            return Unauthorized("Invalid or expired API key.");

        var devis = await _context.Devis
            .Include(d => d.DevisItems)
                .ThenInclude(di => di.Product)
            .Include(d => d.Entreprise)
            .FirstOrDefaultAsync(d => d.DevisId == devisId);
            
        if (devis == null)
            return NotFound("Devis not found");

        if (devis.ClientId != user.Id)
            return Forbid("You don't have permission to update this devis");

        if (devis.Status != DevisStatus.Pending.ToString())
            return BadRequest("Only pending devis can be accepted or rejected");

        // Parse incoming string status to enum
        if (!Enum.TryParse<DevisStatus>(devisUpdateDto.Status, true, out var parsedStatus))
            return BadRequest("Invalid status value. Must be 'Accepted' or 'Rejected'");

        if (parsedStatus != DevisStatus.Accepted && parsedStatus != DevisStatus.Rejected)
            return BadRequest("Status must be either 'Accepted' or 'Rejected'");

        // Update status
        devis.Status = parsedStatus.ToString();

        // Handle optional rejection reason
        if (parsedStatus == DevisStatus.Rejected && !string.IsNullOrWhiteSpace(devisUpdateDto.RejectReason))
        {
            devis.RejectReason = devisUpdateDto.RejectReason;
        }
        
        _context.Entry(devis).State = EntityState.Modified;
        await _context.SaveChangesAsync();

        return NoContent();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Error updating devis status: {ex.Message}");
        return StatusCode(500, "An error occurred while updating the devis status");
    }
}

        // PUT: api/devis/{devisId}/reset
        [HttpPut("{devisId}/reset")]
        [Authorize(Roles = "Client")]
        public async Task<IActionResult> ResetDevisStatus(Guid devisId)
        {
            try
            {
                var user = await GetUserFromApiKeyAsync();
                if (user == null)
                    return Unauthorized("Invalid or expired API key.");

                var devis = await _context.Devis
                    .Include(d => d.DevisItems)
                        .ThenInclude(di => di.Product)
                    .Include(d => d.Entreprise)
                    .FirstOrDefaultAsync(d => d.DevisId == devisId);
            
                if (devis == null)
                    return NotFound("Devis not found");

                if (devis.ClientId != user.Id)
                    return Forbid("You don't have permission to update this devis");

                // Allow resetting from any status back to Pending
                Console.WriteLine($"Resetting devis {devisId} status from {devis.Status} to Pending");
                
                // Update status to Pending
                devis.Status = DevisStatus.Pending.ToString();
                
                // Clear any rejection reason if it exists
                devis.RejectReason = null;
                
                _context.Entry(devis).State = EntityState.Modified;
                await _context.SaveChangesAsync();

                return NoContent();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error resetting devis status: {ex.Message}");
                return StatusCode(500, "An error occurred while resetting the devis status");
            }
        }

        // GET: api/devis/download/{devisId}
        [HttpGet("download/{devisId}")]
        [Authorize]
        public async Task<IActionResult> DownloadDevis(Guid devisId)
        {
            try
            {
                var user = await GetUserFromApiKeyAsync();
                if (user == null)
                    return Unauthorized("Invalid or expired API key.");

                var devis = await _context.Devis
                    .Include(d => d.Client)
                    .Include(d => d.Entreprise)
                    .FirstOrDefaultAsync(d => d.DevisId == devisId);

                if (devis == null)
                    return NotFound("Devis not found");

                // Check if user has access to this devis
                bool hasAccess = false;

                // Client who received the devis
                if (devis.ClientId == user.Id)
                    hasAccess = true;

                // Enterprise admin who created the devis
                if (user.Role == "EntrepriseAdmin" && user.EntrepriseId.HasValue && 
                    devis.EntrepriseId == user.EntrepriseId.Value)
                    hasAccess = true;

                // System admin can access all
                if (user.Role == "Admin")
                    hasAccess = true;

                if (!hasAccess)
                    return Forbid("You don't have permission to download this devis");

                // Check if the PDF exists
                if (string.IsNullOrEmpty(devis.PdfPath))
                {
                    // Try to generate it now
                    var pdfPath = await _devisPdfGeneratorService.GenerateDevisPdfAsync(devis.DevisId);
                    
                    if (string.IsNullOrEmpty(pdfPath))
                        return StatusCode(500, "Failed to generate PDF file");

                    devis.PdfPath = pdfPath;
                    _context.Entry(devis).State = EntityState.Modified;
                    await _context.SaveChangesAsync();
                }

                var filePath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", devis.PdfPath);
                
                if (!System.IO.File.Exists(filePath))
                    return NotFound("PDF file not found");

                var fileBytes = await System.IO.File.ReadAllBytesAsync(filePath);
                return File(fileBytes, "application/pdf");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error downloading devis: {ex.Message}");
                return StatusCode(500, "An error occurred while downloading the devis");
            }
        }

        // DELETE: api/devis/{devisId}
        [HttpDelete("{devisId}")]
        [Authorize(Roles = "EntrepriseAdmin,Admin")]
        public async Task<IActionResult> DeleteDevis(Guid devisId)
        {
            try
            {
                var user = await GetUserFromApiKeyAsync();
                if (user == null)
                    return Unauthorized("Invalid or expired API key.");

                var devis = await _context.Devis
                    .Include(d => d.DevisItems)
                    .FirstOrDefaultAsync(d => d.DevisId == devisId);

                if (devis == null)
                    return NotFound("Devis not found");

                // Check if user has permission to delete
                bool hasPermission = false;

                // Admin can delete any devis
                if (user.Role == "Admin")
                    hasPermission = true;

                // Enterprise admin can only delete their own devis
                if (user.Role == "EntrepriseAdmin" && user.EntrepriseId.HasValue && 
                    devis.EntrepriseId == user.EntrepriseId.Value)
                    hasPermission = true;

                if (!hasPermission)
                    return Forbid("You don't have permission to delete this devis");

                // Delete related items first
                _context.DevisItems.RemoveRange(devis.DevisItems);

                // Delete the devis
                _context.Devis.Remove(devis);
                await _context.SaveChangesAsync();

                return NoContent();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error deleting devis: {ex.Message}");
                return StatusCode(500, "An error occurred while deleting the devis");
            }
        }

        // Helper method to map Devis entity to DTO
        private DevisDTO MapDevisToDto(Devis devis)
        {
            // Calculate subtotal, VAT, and shipping
            decimal subtotal = 0;
            decimal vatAmount = 0;
            decimal shippingAmount = 0;
            
            var devisItemDtos = new List<DevisItemDTO>();
            
            if (devis.DevisItems != null)
            {
                foreach (var item in devis.DevisItems)
                {
                    // Calculate price with discount if applicable
                    decimal unitPrice = item.UnitPrice;
                    decimal discount = item.Product?.Discount ?? 0;
                    if (discount > 0 && item.Product != null)
                    {
                        unitPrice = item.Product.Price * (1 - (decimal)(discount / 100));
                    }
                    
                    decimal lineTotal = unitPrice * item.Quantity;
                    subtotal += lineTotal;
                    
                    // Calculate VAT
                    decimal vatRate = item.Product?.VatRate ?? 19; // Default VAT rate
                    decimal itemVatAmount = lineTotal * (vatRate / 100m);
                    vatAmount += itemVatAmount;
                    
                    // Calculate shipping
                    decimal itemShippingCost = 0;
                    bool freeShipping = true;
                    if (item.Product != null && !item.Product.FreeShipping)
                    {
                        itemShippingCost = item.Product.ShippingCost;
                        shippingAmount += itemShippingCost;
                        freeShipping = false;
                    }
                    
                    // Create item DTO with VAT and shipping info
                    devisItemDtos.Add(new DevisItemDTO
                    {
                        DevisItemId = item.DevisItemId,
                        ProductId = item.ProductId,
                        ProductName = item.Product?.Name,
                        ProductImageUrl = item.Product?.ImageUrls != null && item.Product.ImageUrls.Length > 0 
                            ? item.Product.ImageUrls[0] : null,
                        Quantity = item.Quantity,
                        UnitPrice = unitPrice,
                        TotalPrice = lineTotal,
                        VatRate = vatRate,
                        VatAmount = itemVatAmount,
                        TotalPriceWithVat = lineTotal + itemVatAmount,
                        FreeShipping = freeShipping,
                        ShippingCost = itemShippingCost
                    });
                }
            }
            
            // Create the devis DTO with all the calculated values
            var devisDto = new DevisDTO
            {
                DevisId = devis.DevisId,
                DevisCode = devis.DevisCode,
                GeneratedAt = devis.GeneratedAt,
                ValidUntil = devis.ValidUntil,
                Status = devis.Status,
                PdfPath = devis.PdfPath,
                SubtotalAmount = subtotal,
                VatAmount = vatAmount,
                ShippingAmount = shippingAmount,
                TotalAmount = devis.TotalAmount, // Use the stored total amount
                RejectReason = devis.RejectReason,
                ClientId = devis.ClientId,
                EntrepriseId = devis.EntrepriseId,
                EntrepriseName = devis.Entreprise?.Name,
                EntrepriseRib = devis.Entreprise?.Rib,
                ClientName = devis.Client?.FullName,
                ClientEmail = devis.Client?.Email,
                Items = devisItemDtos
            };

            return devisDto;
        }
    }
} 
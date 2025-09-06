using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.DTO;
using PfeNexusApi.DTOs;
using PfeNexusApi.Models;
using PfeNexusApi.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using System.IO;

namespace PfeNexusApi.Controllers.Client
{
    [Route("api/[controller]")]
    [ApiController]
    public class OrderController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IFactureService _factureService;
        private readonly IInvoiceGeneratorService _invoiceGenerator;
        private readonly EmailService _emailService;

        public OrderController(AppDbContext context, IFactureService factureService, IInvoiceGeneratorService invoiceGenerator, EmailService emailService)
        {
            _context = context;
            _factureService = factureService;
            _invoiceGenerator = invoiceGenerator;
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

        // GET: api/order
        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<IEnumerable<OrderDTO>>> GetOrders()
        {
            var orders = await _context.Orders
                .Include(o => o.User)
                .Select(o => new OrderDTO
                {
                    OrderId = o.OrderId,
                    UserId = o.UserId,
                    TotalAmount = o.TotalAmount,
                    Status = Enum.Parse<OrderStatus>(o.Status.ToString()),
                    CreatedAt = o.CreatedAt,
                    IsPaid = o.IsPaid,
                    PaidAt = o.PaidAt,
                    PaymentMethod = o.PaymentMethod
                })
                .OrderByDescending(o => o.CreatedAt)
                .ToListAsync();

            return Ok(orders);
        }

        // GET: api/order/{id}
        [HttpGet("{id}")]
        [Authorize]
        public async Task<ActionResult<OrderDTO>> GetOrder(Guid id)
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            var order = await _context.Orders
                .Include(o => o.User)
                .Where(o => o.OrderId == id)
                .FirstOrDefaultAsync();

            if (order == null)
            {
                return NotFound();
            }

            // ✅ Security check: Only allow owner, admin, or enterprise admin involved
            bool hasAccess = order.UserId == user.Id || user.Role == "Admin";
            
            // If EntrepriseAdmin, check if any SubOrder belongs to their enterprise
            if (!hasAccess && user.Role == "EntrepriseAdmin" && user.EntrepriseId.HasValue)
            {
                var hasEnterpriseSubOrder = await _context.SubOrders
                    .AnyAsync(so => so.GlobalOrderId == id && so.EntrepriseId == user.EntrepriseId.Value);
                    
                hasAccess = hasEnterpriseSubOrder;
            }
            
            if (!hasAccess)
                return Forbid("You don't have permission to access this order");

            return Ok(new OrderDTO
            {
                OrderId = order.OrderId,
                UserId = order.UserId,
                TotalAmount = order.TotalAmount,
                Status = order.Status,
                CreatedAt = order.CreatedAt,
                IsPaid = order.IsPaid,
                PaidAt = order.PaidAt,
                PaymentMethod = order.PaymentMethod
            });
        }

        [HttpPost]
        [Authorize(Roles = "Client")]
        public async Task<ActionResult<OrderDTO>> CreateOrder([FromBody] OrderCreateDTO orderDto)
        {
            // ✅ Verify the request is for the authenticated user
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");
                
            if (user.Id != orderDto.UserId)
                return StatusCode(403, "You can only create orders for your own account");

            var userId = orderDto.UserId;
            
            // ✅ Log the start of order creation
            Console.WriteLine($"Starting order creation for user {userId}");

            // ✅ Create the invoices directory once before any processing
            var invoicesDir = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "invoices");
            Directory.CreateDirectory(invoicesDir);
            Console.WriteLine($"Ensured invoices directory exists at: {invoicesDir}");

            // ✅ WRAP EVERYTHING IN A TRANSACTION for ACID guarantee
            using var transaction = await _context.Database.BeginTransactionAsync();
            
            try
            {
                // Step 1: Get user's cart + products
                Console.WriteLine($"Fetching cart for user {userId}");
                var cart = await _context.Carts
                    .Include(c => c.CartItems)
                        .ThenInclude(ci => ci.Product)
                    .FirstOrDefaultAsync(c => c.UserId == userId);

                if (cart == null)
                {
                    Console.WriteLine($"No cart found for user {userId}");
                    return BadRequest("Cart does not exist.");
                }

                if (!cart.CartItems.Any())
                {
                    Console.WriteLine($"Cart for user {userId} is empty");
                    return BadRequest("Cart is empty.");
                }

                Console.WriteLine($"Cart found with {cart.CartItems.Count} items");

                // Step 2: Group cart items by entreprise
                var groupedByEntreprise = cart.CartItems
                    .GroupBy(ci => ci.Product.EntrepriseId)
                    .ToList();

                Console.WriteLine($"Cart items grouped into {groupedByEntreprise.Count} enterprises");

                // Step 3: Create the global order
                var globalOrder = new Order
                {
                    OrderId = Guid.NewGuid(),
                    UserId = userId,
                    TotalAmount = 0, // we'll calculate it below
                    Status = OrderStatus.Pending, // Always start with Pending delivery status
                    CreatedAt = DateTime.UtcNow,
                    // Set IsPaid based on payment method
                    IsPaid = orderDto.PaymentMethod == "card",
                    PaymentMethod = orderDto.PaymentMethod,
                    // Set PaidAt if using card payment
                    PaidAt = orderDto.PaymentMethod == "card" ? DateTime.UtcNow : null
                };

                _context.Orders.Add(globalOrder);
                await _context.SaveChangesAsync();
                Console.WriteLine($"Created global order with ID: {globalOrder.OrderId}");
                
                // Step 3.1: Create and save shipping address if provided
                ShippingAddress? shippingAddress = null;
                if (orderDto.ShippingAddress != null)
                {
                    shippingAddress = new ShippingAddress
                    {
                        ShippingAddressId = Guid.NewGuid(),
                        OrderId = globalOrder.OrderId,
                        FullName = orderDto.ShippingAddress.FullName,
                        Phone = orderDto.ShippingAddress.Phone,
                        Email = orderDto.ShippingAddress.Email,
                        Address = orderDto.ShippingAddress.Address,
                        City = orderDto.ShippingAddress.City,
                        PostalCode = orderDto.ShippingAddress.PostalCode
                    };
                    
                    _context.ShippingAddresses.Add(shippingAddress);
                    await _context.SaveChangesAsync();
                    Console.WriteLine($"Added shipping address for order {globalOrder.OrderId}");
                }

                decimal totalGlobal = 0;

                foreach (var group in groupedByEntreprise)
                {
                    var entrepriseId = group.Key;
                    Console.WriteLine($"Processing enterprise ID: {entrepriseId}");
                    
                    var subOrderId = Guid.NewGuid();
                    
                    // Calculate subtotal (sum of items before VAT and shipping)
                    decimal subtotal = group.Sum(ci => ci.Quantity * ci.UnitPrice);
                    
                    // Calculate VAT and shipping
                    decimal vatRate = 0;
                    decimal vatAmount = 0;
                    decimal shippingCost = 0;
                    
                    // Get VAT rate from the first product (or default to 19%)
                    // And calculate shipping costs
                    foreach (var ci in group)
                    {
                        var product = await _context.Products.FindAsync(ci.ProductId);
                        if (product != null)
                        {
                            // Use the highest VAT rate among the products
                            if (product.VatRate > vatRate)
                            {
                                vatRate = product.VatRate;
                            }
                            
                            // Add shipping cost if not free shipping
                            if (!product.FreeShipping)
                            {
                                shippingCost += product.ShippingCost;
                            }
                        }
                    }
                    
                    // Calculate VAT amount
                    vatAmount = subtotal * (vatRate / 100m);
                    
                    // Calculate total with VAT and shipping
                    decimal totalSub = subtotal + vatAmount + shippingCost;
                    totalGlobal += totalSub;
                    
                    Console.WriteLine($"SubOrder calculation: Subtotal={subtotal}, VAT({vatRate}%)={vatAmount}, Shipping={shippingCost}, Total={totalSub}");

                    // ✅ Create SubOrder
                    var subOrder = new SubOrder
                    {
                        SubOrderId = subOrderId,
                        GlobalOrderId = globalOrder.OrderId,
                        EntrepriseId = entrepriseId,
                        TotalAmount = totalSub,
                        CreatedAt = DateTime.UtcNow
                    };
                    _context.SubOrders.Add(subOrder);
                    Console.WriteLine($"Created sub-order with ID: {subOrderId} for enterprise {entrepriseId}");

                    // ✅ Create FactureCode
                    var factureCode = await _factureService.GenerateFactureCodeAsync(entrepriseId);
                    Console.WriteLine($"Generated facture code: {factureCode}");
                    var existingFacture = await _context.Factures
    .FirstOrDefaultAsync(f => f.SubOrderId == subOrderId);

                    if (existingFacture != null)
                    {
                        Console.WriteLine($"⚠️ Skipping facture creation: already exists for SubOrder {subOrderId}");
                        continue; // move to next entreprise group
                    }

                    // ✅ Create Facture entity
                    var facture = new Facture
                    {
                        FactureId = Guid.NewGuid(),
                        SubOrderId = subOrderId,
                        FactureCode = factureCode,
                        GeneratedAt = DateTime.UtcNow,
                        PdfPath = null, // Explicitly set PdfPath to null - will be generated only after payment
                        IsPaid = orderDto.PaymentMethod == "card", // Set IsPaid to true for card payments
                        PaymentMethod = orderDto.PaymentMethod ?? "Pending", // Use provided payment method or default to "Pending"
                        TotalAmount = totalSub, // Set the TotalAmount including VAT and shipping
                        ClientId = globalOrder.UserId, // Set the ClientId to link to the user
                        PaidAt = orderDto.PaymentMethod == "card" ? DateTime.UtcNow : null // Set payment date for card payments
                    };
                    _context.Factures.Add(facture);
                    Console.WriteLine($"Created facture with ID: {facture.FactureId}");

                    // Track commission for all payment methods
                    // Check if commission log already exists for this facture
                    var alreadyLogged = await _context.CommissionLogs
                        .AnyAsync(c => c.FactureId == facture.FactureId);

                    // Create commission logs for ALL payment methods, not just immediate ones
                    // This ensures commission logs are created regardless of payment method
                    if (!alreadyLogged)
                    {
                        var commission = 0m;

                        foreach (var ci in group)
                        {
                            var product = await _context.Products
                                .Include(p => p.Entreprise)
                                .FirstOrDefaultAsync(p => p.Id == ci.ProductId);
                                
                            if (product != null)
                            {
                                // Calculate commission amount correctly based on product base price
                                // CommissionAmount = BasePrice × CommissionRate
                                // Example: 55 DT × 0.20 = 11 DT (enterprise owes platform 11 DT)
                                decimal basePrice = ci.UnitPrice;
                                // Use product-specific commission rate if available, otherwise fall back to enterprise default
                                decimal commissionRate = product.CommissionRate ?? product.Entreprise?.DefaultCommissionRate ?? 0.20m; // Default to 20% if all else fails
                                decimal itemCommission = basePrice * commissionRate;
                                commission += itemCommission * ci.Quantity;
                                Console.WriteLine($"Product: {product.Name}, Base Price: {basePrice}, Qty: {ci.Quantity}, Rate: {commissionRate}, Commission per item: {itemCommission:C}, Total commission: {itemCommission * ci.Quantity:C}");
                            }
                        }

                        var log = new CommissionLog
                        {
                            FactureId = facture.FactureId,
                            EntrepriseId = entrepriseId,
                            Amount = commission,
                            // Always set IsPaid to false - admin must approve
                            IsPaid = false
                        };

                        _context.CommissionLogs.Add(log);
                        await _context.SaveChangesAsync(); // Explicitly save the commission log
                        Console.WriteLine($"Created commission log for invoice {facture.FactureId}: {commission:C} (Awaiting admin approval)");
                    }

                    // ✅ Prepare OrderItems
                    var orderItemsForPDF = new List<OrderItem>();

                    foreach (var ci in group)
                    {
                        var product = await _context.Products.FindAsync(ci.ProductId);
                        
                        // ✅ Validate product exists
                        if (product == null)
                        {
                            throw new Exception($"Product with ID {ci.ProductId} not found.");
                        }
                        
                        // ✅ Check stock quantity
                        if (ci.Quantity > product.StockQuantity)
                        {
                            throw new Exception($"Not enough stock for product {product.Name}. Requested: {ci.Quantity}, Available: {product.StockQuantity}");
                        }

                        Console.WriteLine($"Processing product: {product.Name}, quantity: {ci.Quantity}");

                        // Decrease stock
                        product.StockQuantity -= ci.Quantity;
                        _context.Entry(product).State = EntityState.Modified;

                        orderItemsForPDF.Add(new OrderItem
                        {
                            OrderItemId = Guid.NewGuid(),
                            OrderId = globalOrder.OrderId,
                            SubOrderId = subOrderId,
                            ProductId = ci.ProductId,
                            Quantity = ci.Quantity,
                            UnitPrice = ci.UnitPrice,
                            Product = product
                        });
                    }

                    _context.OrderItems.AddRange(orderItemsForPDF);
                    Console.WriteLine($"Added {orderItemsForPDF.Count} order items");

                    // ✅ Load entreprise info
                    var entreprise = await _context.Entreprises.FindAsync(entrepriseId);
                    if (entreprise == null)
                    {
                        throw new Exception($"Enterprise with ID {entrepriseId} not found.");
                    }

                    // ✅ Generate the PDF
                    try
                    {
                        Console.WriteLine($"Generating PDF invoice for facture {facture.FactureCode}");
                        
                        // Make sure to save changes before generating the PDF so the relationships are persisted
                        await _context.SaveChangesAsync();
                        
                        // Call the new async method to generate the invoice PDF
                        var pdfPath = await _invoiceGenerator.GenerateInvoicePdfAsync(facture.FactureId);
                        
                        if (!string.IsNullOrEmpty(pdfPath))
                        {
                            Console.WriteLine($"Successfully generated PDF at: {pdfPath}");
                        }
                        else
                        {
                            Console.WriteLine($"WARNING: PDF file was not created");
                        }
                    }
                    catch (Exception pdfEx)
                    {
                        Console.WriteLine($"Error generating PDF: {pdfEx.Message}");
                        Console.WriteLine($"PDF Exception Stack Trace: {pdfEx.StackTrace}");
                        
                        // Continue with the order even if PDF generation fails
                        // We'll log the error but not throw an exception to avoid cancelling the entire order
                    }
                }

                // Step 5: Update the global order total
                globalOrder.TotalAmount = totalGlobal;
                _context.Entry(globalOrder).State = EntityState.Modified;

                // Step 6: Clear the cart
                _context.CartItems.RemoveRange(cart.CartItems);

                await _context.SaveChangesAsync();
                
                // ✅ Commit the transaction after everything succeeds
                await transaction.CommitAsync();
                
                // Send order confirmation email
                try
                {
                    // Get user information for email
                    var customer = await _context.Users.FindAsync(userId);
                    if (customer != null)
                    {
                        string customerEmail = shippingAddress?.Email ?? customer.Email ?? "";
                        if (!string.IsNullOrEmpty(customerEmail))
                        {
                            Console.WriteLine($"Sending order confirmation email to {customerEmail}");
                            
                            // Find invoice PDF path for card payments (immediate payment)
                            string invoicePdfPath = null;
                            if (orderDto.PaymentMethod == "card" || orderDto.PaymentMethod == "paypal")
                            {
                                // For card payments, try to find the generated invoice PDF
                                await Task.Delay(1000); // Give a brief delay to ensure PDF generation completes
                                
                                // Query database for all factures related to this order
                                var facturesForOrder = await _context.Factures
                                    .Include(f => f.SubOrder)
                                    .Where(f => f.SubOrder.GlobalOrderId == globalOrder.OrderId)
                                    .ToListAsync();
                                
                                Console.WriteLine($"Found {facturesForOrder.Count} factures for order {globalOrder.OrderId}");
                                
                                // Try to find the first facture with a valid PDF path
                                var factureWithPdf = facturesForOrder.FirstOrDefault(f => !string.IsNullOrEmpty(f.PdfPath));
                                if (factureWithPdf != null)
                                {
                                    invoicePdfPath = factureWithPdf.PdfPath;
                                    Console.WriteLine($"Found invoice PDF to attach: {invoicePdfPath}");
                                    
                                    // Verify the file exists
                                    string fullPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", invoicePdfPath);
                                    if (!System.IO.File.Exists(fullPath))
                                    {
                                        Console.WriteLine($"WARNING: PDF file at {fullPath} does not exist. Generating now...");
                                        
                                        // Try to regenerate the PDF
                                        try
                                        {
                                            var newPdfPath = await _invoiceGenerator.GenerateInvoicePdfAsync(factureWithPdf.FactureId);
                                            if (!string.IsNullOrEmpty(newPdfPath))
                                            {
                                                // Update the facture with the new path
                                                factureWithPdf.PdfPath = newPdfPath;
                                                await _context.SaveChangesAsync();
                                                
                                                invoicePdfPath = newPdfPath;
                                                Console.WriteLine($"Successfully regenerated PDF at {newPdfPath}");
                                            }
                                        }
                                        catch (Exception pdfEx)
                                        {
                                            Console.WriteLine($"Failed to regenerate PDF: {pdfEx.Message}");
                                        }
                                    }
                                }
                                else
                                {
                                    Console.WriteLine("No facture with PDF path found");
                                }
                            }
                            
                            await _emailService.SendOrderConfirmationEmailAsync(
                                globalOrder,
                                customerEmail,
                                shippingAddress?.FullName ?? customer.FullName ?? "Customer",
                                invoicePdfPath
                            );
                        }
                    }
                    
                    // NEW CODE: Send order confirmation emails to enterprise owners for each sub-order
                    Console.WriteLine("Sending order confirmation emails to enterprise owners...");
                    
                    // Get all sub-orders for this global order
                    var subOrders = await _context.SubOrders
                        .Where(so => so.GlobalOrderId == globalOrder.OrderId)
                        .ToListAsync();
                    
                    foreach (var subOrder in subOrders)
                    {
                        try
                        {
                            // Find the enterprise owner for this sub-order
                            var enterpriseOwner = await _context.EntrepriseAdmins
                                .Include(ea => ea.User)
                                .Where(ea => ea.EntrepriseId == subOrder.EntrepriseId && ea.IsOwner == true)
                                .FirstOrDefaultAsync();
                            
                            if (enterpriseOwner != null && enterpriseOwner.User != null && 
                                !string.IsNullOrEmpty(enterpriseOwner.User.Email))
                            {
                                Console.WriteLine($"Found enterprise owner for enterprise ID {subOrder.EntrepriseId}: {enterpriseOwner.User.Email}");
                                
                                // Get the enterprise name for a more personalized email
                                var enterprise = await _context.Entreprises.FindAsync(subOrder.EntrepriseId);
                                string enterpriseName = enterprise?.Name ?? "your enterprise";
                                
                                // Calculate the sub-order total
                                decimal subOrderTotal = subOrder.TotalAmount;
                                
                                // Get the invoice PDF for this sub-order if available
                                string ownerInvoicePdfPath = null;
                                var subOrderFacture = await _context.Factures
                                    .FirstOrDefaultAsync(f => f.SubOrderId == subOrder.SubOrderId);
                                
                                if (subOrderFacture != null && !string.IsNullOrEmpty(subOrderFacture.PdfPath))
                                {
                                    ownerInvoicePdfPath = subOrderFacture.PdfPath;
                                }
                                
                                // Send the confirmation email to the enterprise owner
                                await _emailService.SendOrderNotificationToEnterpriseOwnerAsync(
                                    globalOrder,
                                    enterpriseOwner.User.Email,
                                    enterpriseOwner.User.FullName,
                                    enterpriseName,
                                    subOrder.SubOrderId,
                                    subOrderTotal,
                                    ownerInvoicePdfPath
                                );
                                
                                Console.WriteLine($"Sent order notification email to enterprise owner: {enterpriseOwner.User.Email}");
                            }
                            else
                            {
                                Console.WriteLine($"No owner found for enterprise ID {subOrder.EntrepriseId}");
                            }
                        }
                        catch (Exception ownerEmailEx)
                        {
                            // Log error but don't fail the order process
                            Console.WriteLine($"Error sending email to enterprise owner for enterprise ID {subOrder.EntrepriseId}: {ownerEmailEx.Message}");
                        }
                    }
                }
                catch (Exception emailEx)
                {
                    // Log error but don't fail the order creation
                    Console.WriteLine($"Error sending order confirmation email: {emailEx.Message}");
                }
                
                // Log the successful order
                Console.WriteLine($"Order {globalOrder.OrderId} created successfully for user {userId} with total amount {totalGlobal}");

                return CreatedAtAction(nameof(GetOrder), new { id = globalOrder.OrderId }, new OrderDTO
                {
                    OrderId = globalOrder.OrderId,
                    UserId = globalOrder.UserId,
                    TotalAmount = globalOrder.TotalAmount,
                    Status = globalOrder.Status,
                    CreatedAt = globalOrder.CreatedAt,
                    IsPaid = globalOrder.IsPaid,
                    PaidAt = globalOrder.PaidAt,
                    PaymentMethod = globalOrder.PaymentMethod
                });
            }
            catch (Exception ex)
            {
                // ✅ Log the error details
                Console.WriteLine($"Error creating order: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                
                if (ex.InnerException != null)
                {
                    Console.WriteLine($"Inner exception: {ex.InnerException.Message}");
                }
                
                // ✅ Rollback the transaction if anything fails
                await transaction.RollbackAsync();
                
                return StatusCode(500, $"An error occurred while processing your order: {ex.Message}");
            }
        }

        // PUT: api/order/{id}
        [HttpPut("{id}")]
        [Authorize(Roles = "Admin,EntrepriseAdmin")]
        public async Task<IActionResult> UpdateOrder(Guid id, OrderDTO orderDTO)
        {
            // ✅ Get the authenticated user
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");
                
            var order = await _context.Orders
                .Include(o => o.SubOrders)
                .FirstOrDefaultAsync(o => o.OrderId == id);
                
            if (order == null)
            {
                return NotFound();
            }
            
            // ✅ Check permissions - Admin can update any order
            bool hasAccess = user.Role == "Admin";
            
            // EntrepriseAdmin can only update orders for their enterprise
            if (!hasAccess && user.Role == "EntrepriseAdmin" && user.EntrepriseId.HasValue)
            {
                var hasEnterpriseSubOrder = order.SubOrders.Any(so => so.EntrepriseId == user.EntrepriseId);
                hasAccess = hasEnterpriseSubOrder;
            }
            
            if (!hasAccess)
                return Forbid("You don't have permission to update this order");

            if (orderDTO.Status.HasValue && !Enum.IsDefined(typeof(OrderStatus), orderDTO.Status.Value))
            {
                return BadRequest("Invalid order status.");
            }

            // ✅ Secure status transition logic
            if (orderDTO.Status.HasValue)
            {
                // Only allow specific transitions based on current status
                switch (order.Status)
                {
                    case OrderStatus.Pending:
                        // Can move from Pending to Processing, Shipped, or Canceled only
                        if (orderDTO.Status != OrderStatus.Processing && 
                            orderDTO.Status != OrderStatus.Shipped && 
                            orderDTO.Status != OrderStatus.Canceled)
                        {
                            return BadRequest($"Cannot transition from Pending to {orderDTO.Status}. Valid transitions: Processing, Shipped, Canceled");
                        }
                        break;
                        
                    case OrderStatus.Processing:
                        // Can move from Processing to Shipped or Canceled only
                        if (orderDTO.Status != OrderStatus.Shipped && 
                            orderDTO.Status != OrderStatus.Canceled)
                        {
                            return BadRequest($"Cannot transition from Processing to {orderDTO.Status}. Valid transitions: Shipped, Canceled");
                        }
                        break;
                        
                    case OrderStatus.Shipped:
                        // Can move from Shipped to Delivered only
                        if (orderDTO.Status != OrderStatus.Delivered)
                        {
                            return BadRequest($"Cannot transition from Shipped to {orderDTO.Status}. Valid transition: Delivered");
                        }
                        break;
                        
                    case OrderStatus.Delivered:
                    case OrderStatus.Canceled:
                        // Final states - no further transitions allowed
                        return BadRequest($"Order is already in {order.Status} state. No further status changes allowed.");
                }
                
                // If we got here, the transition is valid
                order.Status = orderDTO.Status.Value;
            }

            // Only allow admin to update payment status, user, or amount
            if (user.Role == "Admin")
            {
                if (orderDTO.UserId != Guid.Empty)
                    order.UserId = orderDTO.UserId;
                    
                if (orderDTO.TotalAmount > 0)
                    order.TotalAmount = orderDTO.TotalAmount;
                    
                // Handle payment status update separately from order status
                if (orderDTO.IsPaid.HasValue && orderDTO.IsPaid.Value != order.IsPaid)
                {
                    order.IsPaid = orderDTO.IsPaid.Value;
                    
                    // Update PaidAt timestamp if payment is being marked as completed
                    if (order.IsPaid && !order.PaidAt.HasValue)
                    {
                        order.PaidAt = DateTime.UtcNow;
                    }
                    else if (!order.IsPaid)
                    {
                        // Clear PaidAt when setting IsPaid to false
                        order.PaidAt = null;
                    }
                }
                
                // Update payment method if provided
                if (!string.IsNullOrEmpty(orderDTO.PaymentMethod))
                {
                    order.PaymentMethod = orderDTO.PaymentMethod;
                }
            }

            _context.Entry(order).State = EntityState.Modified;
            await _context.SaveChangesAsync();
            
            // Log the update
            Console.WriteLine($"Order {id} updated to status {order.Status} by user {user.Id} at {DateTime.UtcNow}");

            return NoContent();
        }

        // DELETE: api/order/{id}
        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteOrder(Guid id)
        {
            // ✅ Get the authenticated user
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");
                
            // Only admin can delete orders
            if (user.Role != "Admin")
                return Forbid("Only administrators can delete orders");
                
            using var transaction = await _context.Database.BeginTransactionAsync();
            
            try
            {
                var order = await _context.Orders
                    .Include(o => o.SubOrders)
                        .ThenInclude(so => so.OrderItems)
                    .Include(o => o.SubOrders)
                        .ThenInclude(so => so.Facture)
                    .FirstOrDefaultAsync(o => o.OrderId == id);
                    
                if (order == null)
                {
                    return NotFound();
                }
                
                // Delete related records first to preserve referential integrity
                foreach (var subOrder in order.SubOrders)
                {
                    // First delete the facture
                    if (subOrder.Facture != null)
                    {
                        _context.Factures.Remove(subOrder.Facture);
                    }
                    
                    // Delete order items
                    _context.OrderItems.RemoveRange(subOrder.OrderItems);
                    
                    // Delete the suborder
                    _context.SubOrders.Remove(subOrder);
                }

                // Finally delete the order
                _context.Orders.Remove(order);
                await _context.SaveChangesAsync();
                
                await transaction.CommitAsync();
                
                // Log the deletion
                Console.WriteLine($"Order {id} deleted by admin user {user.Id} at {DateTime.UtcNow}");
                
                return NoContent();
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return StatusCode(500, $"An error occurred while deleting the order: {ex.Message}");
            }
        }

        // GET: api/Order/history
        [HttpGet("history")]
        [Authorize(Roles = "Client")]
        public async Task<ActionResult<IEnumerable<OrderDTO>>> GetClientOrderHistory()
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");

            var userId = user.Id;
            
            try
            {
                // Get orders for this client including ShippingAddress and Factures
                var orders = await _context.Orders
                    .Include(o => o.SubOrders)
                        .ThenInclude(so => so.OrderItems)
                            .ThenInclude(oi => oi.Product)
                    .Include(o => o.SubOrders)
                        .ThenInclude(so => so.Facture) // Include Facture to get the current fulfillment status
                    .Include(o => o.ShippingAddress)  // Include ShippingAddress
                    .Where(o => o.UserId == userId)
                    .OrderByDescending(o => o.CreatedAt)
                    .ToListAsync();
                
                Console.WriteLine($"Successfully retrieved {orders.Count} orders for user {userId}");
                
                if (!orders.Any())
                {
                    return Ok(new List<object>());
                }
                
                // Map to expanded DTOs with all required frontend data
                var orderDTOs = orders.Select(o => 
                {
                    // Get the facture from the first suborder (if exists)
                    var facture = o.SubOrders.FirstOrDefault()?.Facture;
                    
                    // Log the facture data for debugging
                    if (facture != null)
                    {
                        Console.WriteLine($"Order {o.OrderId} has facture with fulfillment status: {facture.FulfillmentStatus}");
                    }
                    else
                    {
                        Console.WriteLine($"Order {o.OrderId} has no facture found");
                    }
                    
                    return new 
                    {
                        OrderId = o.OrderId,
                        // Generate an order number based on ID
                        OrderNumber = $"ORD-{o.OrderId.ToString().Substring(0, 8)}",
                        UserId = o.UserId,
                        TotalAmount = o.TotalAmount,
                        // Use delivery status (order.Status)
                        Status = o.Status.ToString().ToLower(), // Convert enum to lowercase string as expected by frontend
                        // Add the fulfillment status from Facture if available
                        FulfillmentStatus = facture != null ? facture.FulfillmentStatus.ToString() : "Pending",
                        OrderDate = o.CreatedAt.ToString("yyyy-MM-dd"),
                        CreatedAt = o.CreatedAt,
                        
                        // Payment info - completely separate from delivery status
                        IsPaid = o.IsPaid,
                        PaidAt = o.PaidAt,
                        PaymentMethod = o.PaymentMethod ?? "Credit Card", // Use the actual payment method or fallback
                        // Add payment status from Facture if available
                        PaymentStatus = facture != null ? facture.PaymentStatus.ToString() : (o.IsPaid ? "Paid" : "Pending"),
                        
                        // Calculate additional payment details
                        Subtotal = o.TotalAmount * 0.8m, // Example calculation, adjust as needed
                        TaxRate = 20, // Example rate
                        TaxAmount = o.TotalAmount * 0.2m, // Example calculation
                        ShippingCost = 0m, // Example value
                        Total = o.TotalAmount,
                        
                        // Tracking info
                        TrackingNumber = string.Empty, // Order doesn't have TrackingNumber property, using default empty string
                        
                        // Use actual shipping address data if available
                        ShippingAddress = o.ShippingAddress != null ? new
                        {
                            FullName = o.ShippingAddress.FullName,
                            Phone = o.ShippingAddress.Phone,
                            Email = o.ShippingAddress.Email,
                            Street = o.ShippingAddress.Address,
                            City = o.ShippingAddress.City,
                            PostalCode = o.ShippingAddress.PostalCode,
                            Country = "Tunisia"
                        } : new
                        {
                            FullName = user.FullName,
                            Phone = "N/A",
                            Email = user.Email,
                            Street = "N/A",
                            City = "N/A",
                            PostalCode = "N/A",
                            Country = "Tunisia"
                        },
                        
                        // Add order items from all suborders
                        Items = o.SubOrders.SelectMany(so => so.OrderItems).Select(oi => new
                        {
                            id = oi.OrderItemId,
                            name = oi.Product.Name,
                            price = oi.UnitPrice,
                            quantity = oi.Quantity,
                            image = oi.Product.ImageUrls != null && oi.Product.ImageUrls.Length > 0 ? oi.Product.ImageUrls[0] : "/images/placeholder.png"
                        }).ToList()
                    };
                }).ToList();
                
                return Ok(orderDTOs);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error retrieving order history: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                
                // More detailed error response
                if (ex.Message.Contains("ShippingAddresses") && ex.Message.Contains("does not exist"))
                {
                    Console.WriteLine("Missing ShippingAddresses table - this might be a DB migration issue");
                    return StatusCode(500, "Database schema issue: ShippingAddresses table missing. Please run migrations.");
                }
                
                return StatusCode(500, "An error occurred while retrieving your order history.");
            }
        }

        // ✅ NEW: Allow clients to cancel their own orders
        [HttpPost("cancel/{orderId}")]
        [Authorize(Roles = "Client")]
        public async Task<ActionResult> CancelOrder(Guid orderId)
        {
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");
            
            try
            {
                // Get the order with its related records
                var order = await _context.Orders
                    .Include(o => o.SubOrders)
                        .ThenInclude(so => so.Facture)
                    .FirstOrDefaultAsync(o => o.OrderId == orderId);
                    
                if (order == null)
                    return NotFound($"Order with ID {orderId} not found.");
                    
                // Verify the order belongs to this user
                if (order.UserId != user.Id)
                    return Forbid("You do not have permission to cancel this order.");
                    
                // Check if order is in a state that can be cancelled
                // Only Pending or Processing (Confirmed) orders can be cancelled
                if (order.Status != OrderStatus.Pending && order.Status != OrderStatus.Processing)
                    return BadRequest($"Order in status '{order.Status}' cannot be cancelled. Only pending or processing orders can be cancelled.");
                
                // Update order status to Canceled
                order.Status = OrderStatus.Canceled;
                
                // Also update the fulfillment status of all related factures to Cancelled
                foreach (var subOrder in order.SubOrders)
                {
                    if (subOrder.Facture != null)
                    {
                        subOrder.Facture.FulfillmentStatus = FulfillmentStatus.Cancelled;
                        Console.WriteLine($"Updated fulfillment status of facture {subOrder.Facture.FactureId} to Cancelled");
                    }
                }
                
                await _context.SaveChangesAsync();
                
                Console.WriteLine($"Order {orderId} has been cancelled by client {user.Id}");
                
                return Ok(new { message = "Order cancelled successfully", orderId = orderId });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error cancelling order: {ex.Message}");
                return StatusCode(500, "An error occurred while cancelling the order.");
            }
        }

        // ✅ NEW: Create an order from an accepted quote
        [HttpPost("create-from-quote/{devisId}")]
        [Authorize(Roles = "Client")]
        public async Task<ActionResult<object>> CreateOrderFromQuote(Guid devisId, [FromBody] QuoteOrderDTO orderRequest)
        {
            // Verify the request is for the authenticated user
            var user = await GetUserFromApiKeyAsync();
            if (user == null)
                return Unauthorized("Invalid or expired API key.");
            
            Console.WriteLine($"Creating order from quote {devisId} for user {user.Id}");
            
            // Get the quote with all related data
            var devis = await _context.Devis
                .Include(d => d.Client)
                .Include(d => d.Entreprise)
                .Include(d => d.DevisItems)
                    .ThenInclude(di => di.Product)
                .FirstOrDefaultAsync(d => d.DevisId == devisId);
                
            if (devis == null)
                return NotFound("Quote not found");
                
            // Verify the quote belongs to this user
            if (devis.ClientId != user.Id)
                return Forbid("You don't have permission to create an order from this quote");
                
            // Verify the quote is in Accepted status
            if (devis.Status != "Accepted")
                return BadRequest("Only accepted quotes can be converted to orders");
            
            // ✅ Create the invoices directory if it doesn't exist
            var invoicesDir = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "invoices");
            Directory.CreateDirectory(invoicesDir);
            
            using var transaction = await _context.Database.BeginTransactionAsync();
            
            try {
                // Step 1: Create the global order
                var globalOrder = new Order
                {
                    OrderId = Guid.NewGuid(),
                    UserId = user.Id,
                    TotalAmount = devis.TotalAmount,
                    Status = OrderStatus.Pending,
                    CreatedAt = DateTime.UtcNow,
                    // Set payment info based on the request
                    PaymentMethod = orderRequest.PaymentMethod,
                    IsPaid = orderRequest.PaymentMethod == "card", // Only card payments are immediately marked as paid
                    PaidAt = orderRequest.PaymentMethod == "card" ? DateTime.UtcNow : null
                };
                
                _context.Orders.Add(globalOrder);
                await _context.SaveChangesAsync();
                Console.WriteLine($"Created global order with ID: {globalOrder.OrderId}");
                
                // Step 2: Create SubOrder for the enterprise
                var subOrderId = Guid.NewGuid();
                var subOrder = new SubOrder
                {
                    SubOrderId = subOrderId,
                    GlobalOrderId = globalOrder.OrderId,
                    EntrepriseId = devis.EntrepriseId,
                    TotalAmount = devis.TotalAmount,
                    CreatedAt = DateTime.UtcNow
                };
                
                _context.SubOrders.Add(subOrder);
                await _context.SaveChangesAsync();
                Console.WriteLine($"Created sub-order with ID: {subOrderId}");
                
                // Step 3: Create OrderItems from DevisItems
                foreach (var devisItem in devis.DevisItems)
                {
                    var orderItem = new OrderItem
                    {
                        OrderItemId = Guid.NewGuid(),
                        OrderId = globalOrder.OrderId, // Set to the global order ID
                        SubOrderId = subOrderId,
                        ProductId = devisItem.ProductId,
                        Quantity = devisItem.Quantity,
                        UnitPrice = devisItem.UnitPrice
                    };
                    
                    _context.OrderItems.Add(orderItem);
                }
                
                await _context.SaveChangesAsync();
                Console.WriteLine($"Created {devis.DevisItems.Count} order items");
                
                // Step 4: Generate facture code and create invoice
                var factureCode = await _factureService.GenerateFactureCodeAsync(devis.EntrepriseId);
                Console.WriteLine($"Generated facture code: {factureCode}");
                
                var factureId = Guid.NewGuid();
                var facture = new Facture
                {
                    FactureId = factureId,
                    FactureCode = factureCode,
                    SubOrderId = subOrderId,
                    GeneratedAt = DateTime.UtcNow,
                    IsPaid = orderRequest.PaymentMethod == "card",
                    PaidAt = orderRequest.PaymentMethod == "card" ? DateTime.UtcNow : null,
                    PaymentMethod = orderRequest.PaymentMethod,
                    ClientId = user.Id,
                    TotalAmount = devis.TotalAmount // Make sure to set the total amount
                };
                
                _context.Factures.Add(facture);
                await _context.SaveChangesAsync();
                Console.WriteLine($"Created facture with ID: {factureId}");
                
                // Track commission for all payment methods
                // Check if commission log already exists for this facture
                var alreadyLogged = await _context.CommissionLogs
                    .AnyAsync(c => c.FactureId == facture.FactureId);

                // Create commission logs for ALL payment methods, not just immediate ones
                // This ensures commission logs are created regardless of payment method
                if (!alreadyLogged)
                {
                    var commission = 0m;

                    foreach (var devisItem in devis.DevisItems)
                    {
                        // Get the product details
                        var product = await _context.Products
                            .Include(p => p.Entreprise)
                            .FirstOrDefaultAsync(p => p.Id == devisItem.ProductId);
                            
                        if (product != null)
                        {
                            // Calculate commission amount correctly based on product base price
                            decimal basePrice = devisItem.UnitPrice;
                            // Use product-specific commission rate if available, otherwise fall back to enterprise default
                            decimal commissionRate = product.CommissionRate ?? product.Entreprise?.DefaultCommissionRate ?? 0.20m; // Default to 20% if all else fails
                            decimal itemCommission = basePrice * commissionRate;
                            commission += itemCommission * devisItem.Quantity;
                            Console.WriteLine($"Product: {product.Name}, Base Price: {basePrice}, Qty: {devisItem.Quantity}, Rate: {commissionRate}, Commission per item: {itemCommission:C}, Total commission: {itemCommission * devisItem.Quantity:C}");
                        }
                    }

                    var log = new CommissionLog
                    {
                        FactureId = facture.FactureId,
                        EntrepriseId = devis.EntrepriseId,
                        Amount = commission,
                        // Always set IsPaid to false - admin must approve
                        IsPaid = false
                    };

                    _context.CommissionLogs.Add(log);
                    await _context.SaveChangesAsync(); // Explicitly save the commission log
                    Console.WriteLine($"Created commission log for invoice {facture.FactureId}: {commission:C} (Awaiting admin approval)");
                }
                
                // Step 5: Generate invoice PDF
                try {
                    var pdfPath = await _invoiceGenerator.GenerateInvoicePdfAsync(factureId);
                    if (!string.IsNullOrEmpty(pdfPath))
                    {
                        facture.PdfPath = pdfPath;
                        await _context.SaveChangesAsync();
                        Console.WriteLine($"Generated PDF at: {pdfPath}");
                    }
                } catch (Exception pdfEx) {
                    Console.WriteLine($"Error generating PDF: {pdfEx.Message}");
                    // Continue anyway, we'll generate PDF later when needed
                }
                
                // Commit the transaction
                await transaction.CommitAsync();
                
                // Send email confirmation
                if (!string.IsNullOrEmpty(user.Email))
                {
                    try
                    {
                        await _emailService.SendOrderConfirmationEmailAsync(
                            globalOrder,
                            user.Email,
                            user.FullName,
                            facture.PdfPath
                        );
                    }
                    catch (Exception emailEx)
                    {
                        Console.WriteLine($"Error sending email: {emailEx.Message}");
                        // Continue anyway, email is not critical
                    }
                }
                
                return Ok(new
                {
                    orderId = globalOrder.OrderId,
                    factureId = factureId,
                    status = globalOrder.Status.ToString(),
                    isPaid = globalOrder.IsPaid,
                    paymentMethod = globalOrder.PaymentMethod
                });
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                Console.WriteLine($"Error creating order from quote: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
                return StatusCode(500, "An error occurred while creating the order.");
            }
        }
        
        public class QuoteOrderDTO
        {
            public string PaymentMethod { get; set; } = "card";
            public string? TransactionId { get; set; }
            public string? ClientName { get; set; }
            public string? ClientEmail { get; set; }
            public bool IsWireTransfer { get; set; } = false;
            public string? Reference { get; set; }
        }
    }
}

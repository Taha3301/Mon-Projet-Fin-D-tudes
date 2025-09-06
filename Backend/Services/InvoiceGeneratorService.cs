using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Models;
using System;
using System.IO;
using System.Threading.Tasks;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using QuestPDF.Helpers;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;

namespace PfeNexusApi.Services
{
    public class PdfInvoiceGeneratorService : IInvoiceGeneratorService
    {
        private readonly AppDbContext _context;
        private readonly string _invoiceDir;
        private readonly CultureInfo _tunisianCulture;

        public PdfInvoiceGeneratorService(AppDbContext context)
        {
            _context = context;
            _invoiceDir = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "invoices");
            EnsureInvoiceDirectoryExists();
            
            // Set up Tunisian culture with TND currency
            _tunisianCulture = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
            _tunisianCulture.NumberFormat.CurrencySymbol = "TND";
            _tunisianCulture.NumberFormat.CurrencyDecimalSeparator = ",";
            _tunisianCulture.NumberFormat.CurrencyGroupSeparator = " ";
            _tunisianCulture.NumberFormat.CurrencyDecimalDigits = 3;
        }

        private void EnsureInvoiceDirectoryExists()
        {
            try
            {
                if (!Directory.Exists(_invoiceDir))
                {
                    Directory.CreateDirectory(_invoiceDir);
                    Console.WriteLine($"Created invoice directory at: {_invoiceDir}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error creating invoice directory: {ex.Message}");
                throw new DirectoryNotFoundException($"Failed to create or access invoice directory: {ex.Message}");
            }
        }
        
        private string FormatPriceTND(decimal price)
        {
            return string.Format(_tunisianCulture, "{0:0.000} TND", price);
        }

        public async Task<string> GenerateInvoicePdfAsync(Guid factureId)
        {
            try
            {
                Console.WriteLine($"Generating PDF for invoice {factureId}");

                // Get the invoice with all related data
                var facture = await _context.Factures
                    .Include(f => f.SubOrder)
                        .ThenInclude(so => so.Entreprise)
                    .Include(f => f.SubOrder)
                        .ThenInclude(so => so.GlobalOrder)
                            .ThenInclude(o => o.User)
                    .Include(f => f.SubOrder)
                        .ThenInclude(so => so.OrderItems)
                            .ThenInclude(soi => soi.Product)
                    .FirstOrDefaultAsync(f => f.FactureId == factureId);

                if (facture == null)
                {
                    Console.WriteLine($"Invoice {factureId} not found");
                    return string.Empty;
                }

                // Generate a unique filename
                string fileName = $"FACT-{facture.FactureCode}-{DateTime.Now:yyyyMMdd-HHmmss}.pdf";
                string relativePath = Path.Combine("invoices", fileName);
                string fullPath = Path.Combine(_invoiceDir, fileName);

                // Set QuestPDF license
                QuestPDF.Settings.License = LicenseType.Community;

                // Generate PDF using QuestPDF
                Document.Create(container =>
                {
                    container.Page(page =>
                    {
                        page.Size(PageSizes.A4);
                        page.Margin(50);
                        page.DefaultTextStyle(x => x.FontSize(11).FontFamily("Arial"));
                        
                        // Header section with logo and company info
                        page.Header().Row(row => {
                            // Left - Company logo and info
                            row.ConstantItem(350).Column(col => {
                                col.Item().Text($"{facture.SubOrder?.Entreprise?.Name ?? "Nexus"}")
                                    .FontSize(22).Bold().FontColor("#483D8B"); // DarkSlateBlue hex value
                                col.Item().PaddingBottom(5);
                                
                                col.Item().Text($"Email: {facture.SubOrder?.Entreprise?.Email ?? "contact@nexus.com"}")
                                    .FontSize(10);
                                col.Item().Text($"Tel: {facture.SubOrder?.Entreprise?.Phone ?? "+216 xxxx xxxx"}")
                                    .FontSize(10);
                                col.Item().Text($"Address: {facture.SubOrder?.Entreprise?.Address ?? "Tunis, Tunisia"}")
                                    .FontSize(10);
                            });
                            
                            // Right - Invoice details
                            row.RelativeItem().Column(col => {
                                // Display invoice number in a styled box
                                col.Item().Background("#E6E6FA").Padding(10).Column(invoiceNum => { // LightBlue.Lighten3 equivalent
                                    invoiceNum.Item().Text("INVOICE").Bold().FontSize(14);
                                    invoiceNum.Item().Text($"#{facture.FactureCode}")
                                        .FontSize(12);
                                    invoiceNum.Item().Text($"Date: {facture.GeneratedAt:d MMMM yyyy}")
                                        .FontSize(10);
                                    
                                    // Show payment status in a colored badge
                                    string statusText = facture.IsPaid ? "PAID" : "PENDING";
                                    string statusColor = facture.IsPaid ? "#4CAF50" : "#FFA726"; // Green for paid, orange for pending
                                    
                                    invoiceNum.Item().PaddingTop(5).Background(statusColor).Padding(5)
                                        .AlignCenter().Text(statusText)
                                        .Bold().FontColor("#FFFFFF").FontSize(11);
                                        
                                    // If there's a payment method, show it
                                    if (!string.IsNullOrEmpty(facture.PaymentMethod))
                                    {
                                        string method = "";
                                        switch (facture.PaymentMethod.ToLower())
                                        {
                                            case "card": method = "Credit Card"; break;
                                            case "cod": method = "Cash on Delivery"; break;
                                            case "later": method = "Pay Later"; break;
                                            default: method = facture.PaymentMethod; break;
                                        }
                                        
                                        invoiceNum.Item().PaddingTop(5).Text($"Payment Method: {method}")
                                            .FontSize(10);
                                    }
                                    
                                    // Show payment date if paid
                                    if (facture.PaidAt.HasValue)
                                    {
                                        invoiceNum.Item().Text($"Paid on: {facture.PaidAt.Value:d MMMM yyyy}")
                                            .FontSize(10);
                                    }
                                });
                            });
                        });
                        
                        // Bill to section
                        page.Content().PaddingVertical(20).Column(col => {
                            // Client information
                            col.Item().BorderBottom(1).BorderColor("#D3D3D3").PaddingBottom(10) // Grey.Lighten2 equivalent
                                .Text("Client Information").Bold().FontSize(14).FontColor("#483D8B"); // DarkSlateBlue hex value
                                
                            // Replace obsolete Grid with Row/Column combination
                            col.Item().PaddingVertical(10).Column(clientInfo => {
                                clientInfo.Item().Text($"Name: {facture.SubOrder?.GlobalOrder?.User?.FullName ?? "N/A"}")
                                    .FontSize(11);
                                clientInfo.Item().Text($"Email: {facture.SubOrder?.GlobalOrder?.User?.Email ?? "N/A"}")
                                    .FontSize(11);
                                clientInfo.Item().Text($"Order #: {facture.SubOrder?.GlobalOrderId.ToString().Substring(0, 8) ?? "N/A"}")
                                    .FontSize(11);
                            });
                            
                            // Order items table
                            col.Item().PaddingTop(20).Element(tableContainer => {
                                tableContainer.Table(table => {
                                    // Header
                                    table.ColumnsDefinition(columns => {
                                        columns.ConstantColumn(30); // Item #
                                        columns.ConstantColumn(80); // Reference
                                        columns.RelativeColumn(3); // Product
                                        columns.RelativeColumn(1); // Quantity
                                        columns.RelativeColumn(2); // Unit Price HT
                                        columns.ConstantColumn(50); // TVA %
                                        columns.RelativeColumn(2); // TVA Value
                                        columns.RelativeColumn(2); // Price TTC
                                    });
                                    
                                    // Table header
                                    table.Header(header => {
                                        header.Cell().Background("#F5F5F5").Padding(5)
                                            .Text("#").Bold().FontColor("#483D8B");
                                        header.Cell().Background("#F5F5F5").Padding(5)
                                            .Text("REF").Bold().FontColor("#483D8B");
                                        header.Cell().Background("#F5F5F5").Padding(5)
                                            .Text("Description").Bold().FontColor("#483D8B");
                                        header.Cell().Background("#F5F5F5").Padding(5)
                                            .Text("Qty").Bold().FontColor("#483D8B").AlignRight();
                                        header.Cell().Background("#F5F5F5").Padding(5)
                                            .Text("Prix HT").Bold().FontColor("#483D8B").AlignRight();
                                        header.Cell().Background("#F5F5F5").Padding(5)
                                            .Text("TVA %").Bold().FontColor("#483D8B").AlignCenter();
                                        header.Cell().Background("#F5F5F5").Padding(5)
                                            .Text("TVA").Bold().FontColor("#483D8B").AlignRight();
                                        header.Cell().Background("#F5F5F5").Padding(5)
                                            .Text("Prix TTC").Bold().FontColor("#483D8B").AlignRight();
                                    });
                                    
                                    // Data rows
                                    if (facture.SubOrder?.OrderItems != null)
                                    {
                                        int index = 1;
                                        // Create a list to store the actual displayed line totals
                                        List<decimal> displayedLineTotals = new List<decimal>();
                                        decimal totalVatAmount = 0; // Track total VAT amount
                                        
                                        foreach (var item in facture.SubOrder.OrderItems)
                                        {
                                            // Debug logging for discount information
                                            Console.WriteLine($"OrderItem: ID={item.OrderItemId}, ProductId={item.ProductId}, UnitPrice={item.UnitPrice}, OriginalPrice={item.OriginalPrice}, Discount={item.Discount}");
                                            
                                            // Alternate row background for readability
                                            var color = index % 2 == 0 ? "#FFFFFF" : "#F9F9F9"; // White or Grey.Lighten5 equivalent
                                            
                                            // Get the VAT rate for this specific product
                                            decimal productVatRate = item.Product?.VatRate ?? 19;
                                            
                                            // Calculate the discounted price if a discount is available
                                            decimal originalPrice = item.UnitPrice; // Original price stored in UnitPrice
                                            decimal discountedPrice = originalPrice;
                                            
                                            if (item.Discount.HasValue && item.Discount.Value > 0)
                                            {
                                                // Apply the discount: discounted = original * (1 - discount/100)
                                                discountedPrice = originalPrice * (1 - (item.Discount.Value / 100m));
                                                Console.WriteLine($"Applied discount: {item.Discount.Value}% to price {originalPrice} = {discountedPrice}");
                                            }
                                            
                                            // Use the discounted price for calculations
                                            decimal lineTotal = discountedPrice * item.Quantity;
                                            decimal vatAmount = lineTotal * (productVatRate / 100m);
                                            decimal lineTotalWithVat = lineTotal + vatAmount;
                                            
                                            // Track total VAT
                                            totalVatAmount += vatAmount;
                                            
                                            table.Cell().Background(color).BorderBottom(1).BorderColor("#D3D3D3").Padding(5)
                                                .Text(index.ToString());
                                            table.Cell().Background(color).BorderBottom(1).BorderColor("#D3D3D3").Padding(5)
                                                .Text(item.Product?.Reference != null 
                                                    ? (item.Product.Reference.StartsWith("REF-") 
                                                        ? item.Product.Reference 
                                                        : "REF-" + item.Product.Reference) 
                                                    : "N/A");
                                            table.Cell().Background(color).BorderBottom(1).BorderColor("#D3D3D3").Padding(5)
                                                .Text(item.Product?.Name ?? "Unknown Item");
                                            table.Cell().Background(color).BorderBottom(1).BorderColor("#D3D3D3").Padding(5)
                                                .AlignRight().Text(item.Quantity.ToString());
                                            
                                            // Check if this item has a discount
                                            bool hasDiscount = item.Discount.HasValue && item.Discount.Value > 0;
                                                
                                            Console.WriteLine($"Item {index}: hasDiscount={hasDiscount}, OriginalPrice={originalPrice}, DiscountedPrice={discountedPrice}, Discount={item.Discount}%");
                                            
                                            if (hasDiscount)
                                            {
                                                // Show both original and discounted price
                                                table.Cell().Background(color).BorderBottom(1).BorderColor("#D3D3D3").Padding(5)
                                                    .AlignRight().Column(priceCol => {
                                                        // Show original price with strikethrough
                                                        priceCol.Item().Text($"{FormatPriceTND(originalPrice)}")
                                                            .FontSize(9).FontColor("#9E9E9E").Strikethrough();
                                                            
                                                        // Show discounted price
                                                        priceCol.Item().Text($"{FormatPriceTND(discountedPrice)}")
                                                            .Bold().FontColor("#483D8B");
                                                        
                                                        // Show discount percentage
                                                        priceCol.Item().Text($"(-{item.Discount.Value:0.##}%)")
                                                            .FontSize(8).FontColor("#4CAF50");
                                                    });
                                            }
                                            else
                                            {
                                                // Show just the unit price
                                                table.Cell().Background(color).BorderBottom(1).BorderColor("#D3D3D3").Padding(5)
                                                    .AlignRight().Text($"{FormatPriceTND(originalPrice)}");
                                            }
                                            
                                            // TVA % (VAT rate)
                                            table.Cell().Background(color).BorderBottom(1).BorderColor("#D3D3D3").Padding(5)
                                                .AlignCenter().Text($"{productVatRate}%")
                                                .FontColor("#483D8B");
                                            
                                            // TVA Value (VAT amount)
                                            table.Cell().Background(color).BorderBottom(1).BorderColor("#D3D3D3").Padding(5)
                                                .AlignRight().Text($"{FormatPriceTND(vatAmount)}");
                                            
                                            // Prix TTC (Total with VAT)
                                            table.Cell().Background(color).BorderBottom(1).BorderColor("#D3D3D3").Padding(5)
                                                .AlignRight().Text($"{FormatPriceTND(lineTotalWithVat)}");
                                            
                                            // Add this line total to our tracking list (without VAT for subtotal)
                                            displayedLineTotals.Add(lineTotal);
                                            Console.WriteLine($"Line {index}: {item.Product?.Name}, Total HT: {lineTotal}, VAT({productVatRate}%): {vatAmount}, Total TTC: {lineTotalWithVat}");
                                            
                                            index++;
                                        }
                                        
                                        // Store the sum of all displayed line totals for use in the summary section
                                        // This now contains the sum of discounted prices * quantities
                                        facture.SubOrder.TotalAmount = displayedLineTotals.Sum();
                                        Console.WriteLine($"Sum of all displayed line totals (HT): {displayedLineTotals.Sum()}, Total VAT: {totalVatAmount}");
                                    }
                                });
                            });
                            
                            // Summary section
                            col.Item().PaddingTop(15).AlignRight().Column(summarySection => {
                                // Use the sum of displayed line totals from above (this is now HT - without VAT)
                                // This now contains the sum of discounted prices * quantities
                                decimal actualSubtotal = facture.SubOrder.TotalAmount;
                                Console.WriteLine($"Using actual subtotal from displayed line totals: {actualSubtotal}");
                                
                                // Calculate VAT for each product with its specific rate
                                decimal totalVatAmount = 0;
                                if (facture.VatAmount > 0)
                                {
                                    // Use the stored VAT amount if available
                                    totalVatAmount = facture.VatAmount;
                                    Console.WriteLine($"Using stored VAT amount: {totalVatAmount}");
                                }
                                else if (facture.SubOrder?.OrderItems != null)
                                {
                                    foreach (var item in facture.SubOrder.OrderItems)
                                    {
                                        decimal productVatRate = item.Product?.VatRate ?? 19;
                                        
                                        // Calculate the discounted price if a discount is available
                                        decimal originalPrice = item.UnitPrice;
                                        decimal discountedPrice = originalPrice;
                                        
                                        if (item.Discount.HasValue && item.Discount.Value > 0)
                                        {
                                            // Apply the discount: discounted = original * (1 - discount/100)
                                            discountedPrice = originalPrice * (1 - (item.Discount.Value / 100m));
                                        }
                                        
                                        // Use the discounted price for VAT calculation
                                        decimal lineTotal = discountedPrice * item.Quantity;
                                        decimal vatAmount = lineTotal * (productVatRate / 100m);
                                        totalVatAmount += vatAmount;
                                    }
                                }
                                
                                // Get shipping cost from the order or calculate based on products
                                decimal shippingCost = 0;
                                if (facture.ShippingCost > 0)
                                {
                                    // Use the stored shipping cost if available
                                    shippingCost = facture.ShippingCost;
                                    Console.WriteLine($"Using stored shipping cost: {shippingCost}");
                                }
                                else if (facture.SubOrder?.GlobalOrder != null)
                                {
                                    // If shipping cost is stored at the order level
                                    var order = facture.SubOrder.GlobalOrder;
                                    // Check if there's a ShippingCost property on the order
                                    var shippingCostProperty = order.GetType().GetProperty("ShippingCost");
                                    if (shippingCostProperty != null)
                                    {
                                        shippingCost = (decimal)shippingCostProperty.GetValue(order, null);
                                    }
                                    else
                                    {
                                        // Calculate shipping based on products if not stored at order level
                                        foreach (var item in facture.SubOrder.OrderItems)
                                        {
                                            if (item.Product != null)
                                            {
                                                if (!item.Product.FreeShipping)
                                                {
                                                    shippingCost += item.Product.ShippingCost;
                                                }
                                            }
                                        }
                                    }
                                }
                                
                                // Calculate the final total (actual subtotal + VAT + shipping)
                                decimal calculatedTotal = actualSubtotal + totalVatAmount + shippingCost;
                                
                                // Update the facture's TotalAmount to match our calculation
                                facture.TotalAmount = calculatedTotal;
                                
                                // Log the total amounts for debugging
                                Console.WriteLine($"Invoice {facture.FactureId}: Actual Subtotal (HT) = {actualSubtotal}, Total VAT = {totalVatAmount}, Shipping = {shippingCost}");
                                Console.WriteLine($"Invoice {facture.FactureId}: Updated Facture Total = {facture.TotalAmount}, Calculated Total = {calculatedTotal}");
                                
                                // Display the breakdown using the actual subtotal
                                summarySection.Item().Text($"Sous-total (HT): {FormatPriceTND(actualSubtotal)}")
                                    .FontSize(11);
                                    
                                summarySection.Item().Text($"TVA (Montant): {FormatPriceTND(totalVatAmount)}")
                                    .FontSize(11);
                                    
                                summarySection.Item().Text($"Frais de livraison: {FormatPriceTND(shippingCost)}")
                                    .FontSize(11);
                                    
                                summarySection.Item().LineHorizontal(1).LineColor("#D3D3D3"); // Grey.Lighten2 equivalent
                                
                                summarySection.Item().Background("#F5F5F5").Padding(10) // Grey.Lighten4 equivalent
                                    .Text($"TOTAL TTC: {FormatPriceTND(calculatedTotal)}")
                                    .Bold().FontSize(14).FontColor("#483D8B"); // DarkSlateBlue hex value
                            });
                            
                            // Payment information and notes
                            col.Item().PaddingTop(30).Column(paymentNotes => {
                                if (!facture.IsPaid)
                                {
                                    if (facture.PaymentMethod?.ToLower() == "cod")
                                    {
                                        paymentNotes.Item().Background("#FFF3E0").Padding(10).Column(cod => {
                                            cod.Item().Text("Cash on Delivery").Bold().FontColor("#E65100").FontSize(14);
                                            cod.Item().Text("Payment will be collected upon delivery of your order.")
                                                .FontSize(11);
                                        });
                                    }
                                    else if (facture.PaymentMethod?.ToLower() == "later")
                                    {
                                        paymentNotes.Item().Background("#E3F2FD").Padding(10).Column(later => {
                                            later.Item().Text("Payment Pending").Bold().FontColor("#0D47A1").FontSize(14);
                                            later.Item().Text("Please complete your payment to process your order.")
                                                .FontSize(11);
                                            later.Item().Text($"Banking Details: IBAN: {facture.SubOrder?.Entreprise?.Rib ?? "Information not available"}")
                                                .FontSize(11);
                                        });
                                    }
                                }
                                else
                                {
                                    paymentNotes.Item().Background("#E8F5E9").Padding(10).Column(paid => {
                                        paid.Item().Text("Payment Completed").Bold().FontColor("#2E7D32").FontSize(14);
                                        paid.Item().Text("Thank you for your payment!")
                                            .FontSize(11);
                                    });
                                }
                                
                                // Thank you note
                                paymentNotes.Item().PaddingTop(20).AlignCenter()
                                    .Text("Thank you for your business!")
                                    .FontSize(14).Italic().FontColor("#483D8B"); // DarkSlateBlue hex value
                            });
                        });
                        
                        // Footer
                        page.Footer().AlignCenter().Column(col => {
                            col.Item().LineHorizontal(1).LineColor("#D3D3D3"); // Grey.Lighten2 equivalent
                            col.Item().PaddingTop(10).Text(text => {
                                text.Span("Page ").FontSize(10);
                                text.CurrentPageNumber().FontSize(10);
                                text.Span(" of ").FontSize(10);
                                text.TotalPages().FontSize(10);
                            });
                            col.Item().PaddingTop(5).Text($"Generated by Nexus Invoice System on {DateTime.Now:yyyy-MM-dd HH:mm}")
                                .FontSize(9).FontColor("#9E9E9E"); // Grey.Medium equivalent
                        });
                    });
                })
                .GeneratePdf(fullPath);

                Console.WriteLine($"Successfully generated PDF at: {fullPath}");
                
                // Save the updated facture total amount to the database
                try
                {
                    _context.Entry(facture).State = EntityState.Modified;
                    await _context.SaveChangesAsync();
                    Console.WriteLine($"Successfully updated facture total amount in database: {facture.TotalAmount}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error updating facture total amount in database: {ex.Message}");
                }
                
                // Return the relative path for storage in the database
                return relativePath;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error generating PDF for invoice {factureId}: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                if (ex.InnerException != null)
                {
                    Console.WriteLine($"Inner exception: {ex.InnerException.Message}");
                }
                return string.Empty;
            }
        }
    }
} 
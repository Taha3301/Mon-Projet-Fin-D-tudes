using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using PfeNexusApi.Models;
using PfeNexusApi.Data;
using System.IO;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Globalization;

namespace PfeNexusApi.Services
{
    public class DevisPdfGeneratorService : IDevisPdfGeneratorService
    {
        private readonly AppDbContext _context;
        private string _devisDir;
        private readonly CultureInfo _tunisianCulture;

        public DevisPdfGeneratorService(AppDbContext context)
        {
            _context = context;
            var wwwrootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
            _devisDir = Path.Combine(wwwrootPath, "devis");
            EnsureDevisDirectoryExists();
            
            // Initialize Tunisian culture for currency formatting
            _tunisianCulture = new CultureInfo("fr-TN");
        }
        
        private string FormatPriceTND(decimal price)
        {
            return $"{price.ToString("N3", _tunisianCulture)} TND";
        }

        private void EnsureDevisDirectoryExists()
        {
            try
            {
                if (!Directory.Exists(_devisDir))
                {
                    // Create wwwroot directory if it doesn't exist
                    var wwwrootPath = Path.GetDirectoryName(_devisDir);
                    if (!string.IsNullOrEmpty(wwwrootPath) && !Directory.Exists(wwwrootPath))
                    {
                        Directory.CreateDirectory(wwwrootPath);
                        Console.WriteLine($"Created wwwroot directory at: {wwwrootPath}");
                    }

                    // Create devis directory
                    Directory.CreateDirectory(_devisDir);
                    Console.WriteLine($"Created devis directory at: {_devisDir}");
                }
                else
                {
                    Console.WriteLine($"Devis directory already exists at: {_devisDir}");
                }
                
                // Verify the directory is writable
                string testFile = Path.Combine(_devisDir, "test.txt");
                try {
                    File.WriteAllText(testFile, "Test");
                    File.Delete(testFile);
                    Console.WriteLine("Devis directory is writable");
                }
                catch (Exception ex) {
                    Console.WriteLine($"Warning: Devis directory may not be writable: {ex.Message}");
                    // Don't throw, just log the warning
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error creating devis directory: {ex.Message}");
                // Instead of throwing, set a fallback path
                try {
                    var tempPath = Path.Combine(Path.GetTempPath(), "nexus-devis");
                    if (!Directory.Exists(tempPath))
                    {
                        Directory.CreateDirectory(tempPath);
                    }
                    _devisDir = tempPath;
                    Console.WriteLine($"Using fallback devis directory: {_devisDir}");
                }
                catch {
                    // If even this fails, we'll just continue and the calling code will handle the empty path
                    Console.WriteLine("Could not create fallback directory - PDF generation will likely fail");
                }
            }
        }

        public async Task<string> GenerateDevisPdfAsync(Guid devisId)
        {
            try
            {
                Console.WriteLine($"Generating PDF for devis {devisId}");

                // Get the devis with all related data
                var devis = await _context.Devis
                    .Include(d => d.Client)
                    .Include(d => d.Entreprise)
                    .Include(d => d.DevisItems)
                        .ThenInclude(di => di.Product)
                    .FirstOrDefaultAsync(d => d.DevisId == devisId);

                if (devis == null)
                {
                    Console.WriteLine($"Devis {devisId} not found");
                    return string.Empty;
                }

                // Generate a unique filename
                string fileName = $"DEVIS-{devis.DevisCode}-{DateTime.Now:yyyyMMdd-HHmmss}.pdf";
                string relativePath = Path.Combine("devis", fileName);
                string fullPath = Path.Combine(_devisDir, fileName);

                // Set QuestPDF license
                QuestPDF.Settings.License = LicenseType.Community;
                
                // Calculate totals at the method level
                decimal subtotal = 0;
                decimal totalVatAmount = 0;
                decimal totalShipping = 0;
                
                // Calculate values from devis items
                if (devis.DevisItems != null)
                {
                    foreach (var item in devis.DevisItems)
                    {
                        var product = item.Product;
                        decimal originalPrice = product?.Price ?? item.UnitPrice;
                        decimal discount = product?.Discount ?? 0;
                        decimal discountedPrice = originalPrice;
                        
                        if (discount > 0)
                        {
                            discountedPrice = originalPrice * (1 - (decimal)discount / 100);
                        }
                        
                        decimal itemTotal = item.Quantity * discountedPrice;
                        subtotal += itemTotal;
                        
                        // Calculate VAT for this item
                        decimal vatRate = product?.VatRate ?? 19; // Default VAT rate of 19%
                        decimal vatAmount = itemTotal * (vatRate / 100m);
                        totalVatAmount += vatAmount;
                        
                        // Calculate shipping
                        if (product != null && !product.FreeShipping)
                        {
                            totalShipping += product.ShippingCost;
                        }
                    }
                }
                
                // Calculate final total
                decimal finalTotal = subtotal + totalVatAmount + totalShipping;

                // Generate PDF using QuestPDF
                Document.Create(container =>
                {
                    container.Page(page =>
                    {
                        page.Size(PageSizes.A4);
                        page.Margin(25);
                        page.DefaultTextStyle(x => x.FontSize(10));

                        // Get client information
                        string clientName = devis.Client?.FullName ?? "N/A";
                        string clientEmail = devis.Client?.Email ?? "N/A";

                        // Header section with company and quote info
                        page.Header().Row(row => {
                            // Left - Company logo and info
                            row.ConstantItem(350).Column(col => {
                                col.Item().Text($"{devis.Entreprise?.Name ?? "Nexus"}")
                                    .FontSize(18).Bold().FontColor("#483D8B");
                                col.Item().PaddingBottom(3);
                                
                                col.Item().Text($"Email: {devis.Entreprise?.Email ?? "contact@nexus.com"}")
                                    .FontSize(9);
                                col.Item().Text($"Tel: {devis.Entreprise?.Phone ?? "+216 xxxx xxxx"}")
                                    .FontSize(9);
                                col.Item().Text($"Address: {devis.Entreprise?.Address ?? "Tunis, Tunisia"}")
                                    .FontSize(9);
                            });
                            
                            // Right - Quote details
                            row.RelativeItem().Column(col => {
                                // Display quote number in a styled box
                                col.Item().Background("#E6E6FA").Padding(8).Column(quoteNum => {
                                    quoteNum.Item().Text("DEVIS / QUOTE").Bold().FontSize(12);
                                    quoteNum.Item().Text($"#{devis.DevisCode}")
                                        .FontSize(11);
                                    quoteNum.Item().Text($"Date: {devis.GeneratedAt:d MMMM yyyy}")
                                        .FontSize(9);
                                    
                                    // Show quote status in a colored badge
                                    string statusText = devis.Status;
                                    string statusColor = "#FFA726"; // Default orange for pending
                                    
                                    if (devis.Status == "Accepted")
                                        statusColor = "#4CAF50"; // Green for accepted
                                    else if (devis.Status == "Rejected")
                                        statusColor = "#F44336"; // Red for rejected
                                    
                                    quoteNum.Item().PaddingTop(5).Background(statusColor).Padding(3)
                                        .AlignCenter().Text(statusText)
                                        .Bold().FontColor("#FFFFFF").FontSize(10);
                                        
                                    // Show validity date
                            var validityDate = devis.ValidUntil.HasValue 
                                ? devis.ValidUntil.Value 
                                : devis.GeneratedAt.AddDays(30);
                                
                                    quoteNum.Item().PaddingTop(3).Text($"Valid until: {validityDate:d MMMM yyyy}")
                                        .FontSize(9);
                                });
                            });
                        });

                        // Client information section
                        page.Content().PaddingVertical(15).Column(col => {
                            // Client information
                            col.Item().BorderBottom(1).BorderColor("#D3D3D3").PaddingBottom(5)
                                .Text("Client Information").Bold().FontSize(12).FontColor("#483D8B");
                                
                            col.Item().PaddingVertical(5).Column(clientInfo => {
                                clientInfo.Item().Text($"Name: {clientName}")
                                    .FontSize(10);
                                clientInfo.Item().Text($"Email: {clientEmail}")
                                    .FontSize(10);
                            });
                            
                            // Products table
                            col.Item().PaddingTop(10).Element(tableContainer => {
                                tableContainer.Table(table => {
                                    // Define columns with better proportions
                                    table.ColumnsDefinition(columns => {
                                        columns.ConstantColumn(25); // Item #
                                        columns.RelativeColumn(3); // Product
                                        columns.ConstantColumn(40); // Quantity
                                        columns.RelativeColumn(1.5f); // Unit Price
                                        columns.ConstantColumn(40); // TVA %
                                        columns.RelativeColumn(1.5f); // Total
                                    });
                                    
                                    // Table header
                                    table.Header(header => {
                                        header.Cell().Background("#F5F5F5").Padding(3)
                                            .Text("#").Bold().FontColor("#483D8B").FontSize(9);
                                        header.Cell().Background("#F5F5F5").Padding(3)
                                            .Text("Product").Bold().FontColor("#483D8B").FontSize(9);
                                        header.Cell().Background("#F5F5F5").Padding(3)
                                            .Text("Qty").Bold().FontColor("#483D8B").AlignCenter().FontSize(9);
                                        header.Cell().Background("#F5F5F5").Padding(3)
                                            .Text("Unit Price").Bold().FontColor("#483D8B").AlignRight().FontSize(9);
                                        header.Cell().Background("#F5F5F5").Padding(3)
                                            .Text("TVA %").Bold().FontColor("#483D8B").AlignCenter().FontSize(9);
                                        header.Cell().Background("#F5F5F5").Padding(3)
                                            .Text("Total").Bold().FontColor("#483D8B").AlignRight().FontSize(9);
                                    });
                                    
                                // Add product rows
                                    if (devis.DevisItems != null)
                                    {
                                        int index = 1;
                                foreach (var item in devis.DevisItems)
                                {
                                            // Alternate row background for readability
                                            var color = index % 2 == 0 ? "#FFFFFF" : "#F9F9F9";
                                            
                                    var product = item.Product;
                                    decimal originalPrice = product?.Price ?? item.UnitPrice;
                                    decimal discount = product?.Discount ?? 0;
                                    decimal discountedPrice = originalPrice;
                                            
                                    if (discount > 0)
                                    {
                                                discountedPrice = originalPrice * (1 - (decimal)discount / 100);
                                    }
                                            
                                    decimal itemTotal = item.Quantity * discountedPrice;
                                            decimal vatRate = product?.VatRate ?? 19; // Default VAT rate of 19%
                                            
                                            // Item #
                                            table.Cell().Background(color).BorderBottom(1).BorderColor("#D3D3D3").Padding(3)
                                                .Text(index.ToString()).FontSize(9);
                                    
                                    // Product name
                                            table.Cell().Background(color).BorderBottom(1).BorderColor("#D3D3D3").Padding(3)
                                                .Text(product?.Name ?? "Unknown Product").FontSize(9);
                                    
                                    // Quantity
                                            table.Cell().Background(color).BorderBottom(1).BorderColor("#D3D3D3").Padding(3)
                                                .AlignCenter().Text(item.Quantity.ToString()).FontSize(9);
                                    
                                    // Unit price
                                    if (discount > 0)
                                    {
                                                // Show both original and discounted price
                                                table.Cell().Background(color).BorderBottom(1).BorderColor("#D3D3D3").Padding(3)
                                                    .AlignRight().Column(priceCol => {
                                                        priceCol.Item().Text($"{FormatPriceTND(originalPrice)}")
                                                            .FontSize(8).FontColor("#9E9E9E").Strikethrough();
                                                        priceCol.Item().Text($"{FormatPriceTND(discountedPrice)}")
                                                            .Bold().FontColor("#4CAF50").FontSize(9);
                                                    });
                                    }
                                    else
                                    {
                                                table.Cell().Background(color).BorderBottom(1).BorderColor("#D3D3D3").Padding(3)
                                                    .AlignRight().Text($"{FormatPriceTND(originalPrice)}").FontSize(9);
                                            }
                                            
                                            // VAT Rate
                                            table.Cell().Background(color).BorderBottom(1).BorderColor("#D3D3D3").Padding(3)
                                                .AlignCenter().Text($"{vatRate}%")
                                                .FontColor("#483D8B").FontSize(9);
                                            
                                            // Total
                                            table.Cell().Background(color).BorderBottom(1).BorderColor("#D3D3D3").Padding(3)
                                                .AlignRight().Text($"{FormatPriceTND(itemTotal)}").FontSize(9);
                                            
                                            index++;
                                        }
                                    }
                                });
                            });
                            
                            // Summary section
                            col.Item().PaddingTop(10).AlignRight().Column(summarySection => {
                                // Subtotal
                                summarySection.Item().Text($"Sous-total (HT): {FormatPriceTND(subtotal)}")
                                    .FontSize(10);
                                    
                                // VAT
                                summarySection.Item().Text($"TVA (Montant): {FormatPriceTND(totalVatAmount)}")
                                    .FontSize(10);
                                    
                                // Shipping
                                summarySection.Item().Text($"Frais de livraison: {FormatPriceTND(totalShipping)}")
                                    .FontSize(10);
                                    
                                summarySection.Item().LineHorizontal(1).LineColor("#D3D3D3");
                                
                                // Grand total
                                summarySection.Item().Background("#F5F5F5").Padding(5)
                                    .Text($"TOTAL TTC: {FormatPriceTND(finalTotal)}")
                                    .Bold().FontSize(12).FontColor("#483D8B");
                            });
                            
                            // Notes section
                            col.Item().PaddingTop(15).Column(notesSection => {
                                notesSection.Item().BorderBottom(1).BorderColor("#D3D3D3").PaddingBottom(5)
                                    .Text("Notes").Bold().FontSize(12).FontColor("#483D8B");
                                
                                notesSection.Item().PaddingTop(5).Text("This is a quote and not an invoice. No payment is required at this time.")
                                    .FontSize(9);
                                
                                // Determine validity date - either use ValidUntil or default to 30 days from creation
                                var validityDate = devis.ValidUntil.HasValue 
                                    ? devis.ValidUntil.Value 
                                    : devis.GeneratedAt.AddDays(30);
                                    
                                notesSection.Item().Text($"This quote is valid until {validityDate:d MMMM yyyy}.")
                                    .FontSize(9);
                                
                                // Add promotional note if there are promotional products
                                if (devis.DevisItems.Any(di => di.Product?.Discount > 0))
                                {
                                    notesSection.Item().PaddingTop(3)
                                        .Background("#FFF8E1")
                                        .Padding(3)
                                        .Text($"This quote includes promotional prices valid until {validityDate:d MMMM yyyy}. After this date, prices are subject to change.")
                                        .FontSize(9)
                                        .FontColor(Colors.Orange.Darken1);
                                }
                                
                                // Thank you note
                                notesSection.Item().PaddingTop(10).AlignCenter()
                                    .Text("Thank you for your interest in our products!")
                                    .FontSize(11).Italic().FontColor("#483D8B");
                            });
                        });
                        
                        // Footer
                        page.Footer().AlignCenter().Column(col => {
                            col.Item().LineHorizontal(1).LineColor("#D3D3D3");
                            col.Item().PaddingTop(5).Text(text => {
                                text.Span("Page ").FontSize(9);
                                text.CurrentPageNumber().FontSize(9);
                                text.Span(" of ").FontSize(9);
                                text.TotalPages().FontSize(9);
                            });
                            col.Item().PaddingTop(3).Text($"Generated by Nexus Quote System on {DateTime.Now:yyyy-MM-dd HH:mm}")
                                .FontSize(8).FontColor("#9E9E9E");
                        });
                    });
                })
                .GeneratePdf(fullPath);

                // Update the devis with the new total that includes VAT and shipping
                devis.TotalAmount = finalTotal;
                _context.Entry(devis).State = EntityState.Modified;
                await _context.SaveChangesAsync();
                
                Console.WriteLine($"Updated devis total amount to include VAT and shipping: {finalTotal:N3} TND");
                Console.WriteLine($"Successfully generated PDF at: {fullPath}");
                
                // Return the relative path for storage in the database
                return relativePath;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error generating PDF for devis {devisId}: {ex.Message}");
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
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Models;
using PfeNexusApi.DTO;
using PfeNexusApi.Services;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.IO;
using Microsoft.AspNetCore.Http;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using System.Security.Claims;

namespace PfeNexusApi.Controllers.Entreprise
{
    [Route("api/[controller]")]
    [ApiController]
    public class ProductController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly Cloudinary _cloudinary;
        private readonly EmailService _emailService;
        private readonly ILogger<ProductController> _logger;
        private readonly NotificationService _notificationService;

        public ProductController(AppDbContext context, IConfiguration config, EmailService emailService, ILogger<ProductController> logger, NotificationService notificationService)
        {
            _context = context;
            _emailService = emailService;
            _logger = logger;
            _notificationService = notificationService;

            var cloudName = config["Cloudinary:CloudName"];
            var apiKey = config["Cloudinary:ApiKey"];
            var apiSecret = config["Cloudinary:ApiSecret"];

            if (string.IsNullOrEmpty(cloudName) || string.IsNullOrEmpty(apiKey) || string.IsNullOrEmpty(apiSecret))
                throw new Exception("❌ Cloudinary API credentials are missing.");

            var cloudinaryAccount = new Account(cloudName, apiKey, apiSecret);
            _cloudinary = new Cloudinary(cloudinaryAccount);
            _cloudinary.Api.Secure = true;
        }
        [HttpGet("stock-summary")]
        public async Task<IActionResult> GetStockSummary()
        {
            // Get the current date and calculate the start of the current and previous weeks
            var today = DateTime.UtcNow;
            var startOfCurrentWeek = today.AddDays(-(int)today.DayOfWeek);
            var startOfLastWeek = startOfCurrentWeek.AddDays(-7);
            var endOfLastWeek = startOfCurrentWeek.AddSeconds(-1);

            // Calculate the total number of products
            var totalProducts = await _context.Products.CountAsync();

            // Calculate the total stock quantity of all products
            var totalStockQuantity = await _context.Products.SumAsync(p => p.StockQuantity);

            // Calculate total sales for the current week
            var currentWeekSales = await _context.OrderItems
                .Where(oi => oi.Order.CreatedAt >= startOfCurrentWeek)
                .SumAsync(oi => (int?)oi.Quantity) ?? 0;

            // Calculate total sales for the last week
            var lastWeekSales = await _context.OrderItems
                .Where(oi => oi.Order.CreatedAt >= startOfLastWeek && oi.Order.CreatedAt <= endOfLastWeek)
                .SumAsync(oi => (int?)oi.Quantity) ?? 0;

            // Calculate the difference in sales between this week and last week
            var salesDifference = currentWeekSales - lastWeekSales;

            // Return the summary
            return Ok(new
            {
                TotalProducts = totalProducts,
                TotalStockQuantity = totalStockQuantity,
                CurrentWeekSales = currentWeekSales,
                LastWeekSales = lastWeekSales,
                SalesDifference = salesDifference
            });
        }

        // ✅ GET: All products with enterprise details
        [HttpGet]
        public async Task<IActionResult> GetAllProducts(
            [FromQuery] string? search,
            [FromQuery] int? domainId,
            [FromQuery] int? categoryId,
            [FromQuery] bool? discountedOnly,
            [FromQuery] bool? inStockOnly,
            [FromQuery] int? minRating,
            [FromQuery] bool? newestOnly,
            [FromQuery] string? sort,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10)
        {
            var query = _context.Products
                .Include(p => p.Entreprise)
                .Include(p => p.Category)
                .AsNoTracking();

            // Log search parameters
            Console.WriteLine($"🔍 Search Parameters - Search: {search}, Domain: {domainId}, Category: {categoryId}, " +
                             $"DiscountedOnly: {discountedOnly}, InStockOnly: {inStockOnly}, " +
                             $"MinRating: {minRating}, NewestOnly: {newestOnly}, Sort: {sort}");

            // Apply search filter
            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.ToLower();
                query = query.Where(p =>
                    p.Name.ToLower().Contains(search) ||
                    p.Description.ToLower().Contains(search) ||
                    (p.SKU ?? "").ToLower().Contains(search) ||
                    (p.Marque ?? "").ToLower().Contains(search) || // Search by Marque
                    (p.Reference ?? "").ToLower().Contains(search)); // Search by Reference

                Console.WriteLine($"🔍 Applied search filter for: {search}");
            }

            // Apply domain filter
            if (domainId.HasValue)
            {
                query = query.Where(p => p.Category.DomainId == domainId.Value);
                Console.WriteLine($"🔍 Applied domain filter: {domainId}");
            }

            // Apply category filter
            if (categoryId.HasValue)
            {
                query = query.Where(p => p.CategoryId == categoryId.Value);
                Console.WriteLine($"🔍 Applied category filter: {categoryId}");
            }

            // Apply discount filter
            if (discountedOnly == true)
            {
                query = query.Where(p => p.Discount > 0);
                Console.WriteLine("🔍 Applied discount filter: Only discounted products");
            }

            // Apply in-stock filter
            if (inStockOnly == true)
            {
                query = query.Where(p => p.StockQuantity > 0);
                Console.WriteLine("🔍 Applied in-stock filter: Only products in stock");
            }

            // Apply minimum rating filter
            if (minRating.HasValue)
            {
                var productIdsWithMinRating = await _context.Reviews
                    .GroupBy(r => r.ProductId)
                    .Where(g => g.Average(r => r.Rating) >= minRating.Value)
                    .Select(g => g.Key)
                    .ToListAsync();

                query = query.Where(p => productIdsWithMinRating.Contains(p.Id));
                Console.WriteLine($"🔍 Applied minimum rating filter: Rating >= {minRating}");
            }

            // Apply newest only filter - products from the last 30 days
            if (newestOnly == true)
            {
                var thirtyDaysAgo = DateTime.UtcNow.AddDays(-30);
                query = query.Where(p => p.CreatedAt >= thirtyDaysAgo);
                Console.WriteLine("🔍 Applied newest filter: Only products created in the last 30 days");

                // Automatically sort by CreatedAt in descending order (newest first)
                // when newestOnly filter is applied, regardless of other sort options
                query = query.OrderByDescending(p => p.CreatedAt);
                Console.WriteLine("🔍 Applied automatic sorting for newest products: Newest first by creation date");
            }

            // Apply sorting
            if (!string.IsNullOrEmpty(sort))
            {
                // Normalize the sort parameter to prevent case sensitivity issues
                string sortNormalized = sort.Trim().ToLower();
                Console.WriteLine($"🔍 Normalized sort parameter: '{sortNormalized}'");

                switch (sortNormalized)
                {
                    case "priceasc":
                        query = query.OrderBy(p => p.Price);
                        Console.WriteLine("🔍 Applied sorting: Price ascending");
                        break;
                    case "pricedesc":
                        query = query.OrderByDescending(p => p.Price);
                        Console.WriteLine("🔍 Applied sorting: Price descending");
                        break;
                    case "mostviewed":
                        Console.WriteLine("🔍 Applying most viewed sorting");
                        try
                        {
                            // Get all product views
                            var allViews = await _context.ProductViews.ToListAsync();
                            Console.WriteLine($"🔍 Found {allViews.Count} total product views");

                            // Count views by product ID and convert to dictionary
                            var viewCountDict = allViews
                                .GroupBy(v => v.ProductId.ToString().ToLower())
                                .ToDictionary(
                                    g => g.Key,
                                    g => g.Count()
                                );

                            // Log top 5 most viewed products
                            var topViewedProducts = viewCountDict
                                .OrderByDescending(kv => kv.Value)
                                .Take(5)
                                .ToList();

                            Console.WriteLine("🔍 Top 5 most viewed products:");
                            foreach (var item in topViewedProducts)
                            {
                                Console.WriteLine($"   Product ID: {item.Key}, Views: {item.Value}");
                            }

                            // Get products matching filters
                            var productsForMostViewed = await query.ToListAsync();

                            // Sort products by view count
                            var sortedMostViewedProducts = productsForMostViewed
                                .OrderByDescending(p => {
                                    var idKey = p.Id.ToString().ToLower();
                                    return viewCountDict.ContainsKey(idKey) ? viewCountDict[idKey] : 0;
                                })
                                .ToList();

                            // Apply pagination in memory
                            var totalMostViewedCount = sortedMostViewedProducts.Count;
                            var paginatedMostViewedProducts = sortedMostViewedProducts
                                .Skip((page - 1) * pageSize)
                                .Take(pageSize)
                                .ToList();

                            // Return result
                            var mostViewedResult = paginatedMostViewedProducts.Select(p => new {
                                id = p.Id,
                                name = p.Name,
                                description = p.Description,
                                price = p.Price,
                                stockQuantity = p.StockQuantity,
                                categoryId = p.CategoryId,
                                category = p.Category != null ? new { id = p.Category.Id, name = p.Category.Name } : null,
                                imageUrls = p.ImageUrls ?? new string[0],
                                slug = p.Slug,
                                discount = p.Discount,
                                marque = p.Marque,
                                taille = p.Taille,
                                poids = p.Poids,
                                reference = p.Reference,
                                viewCount = viewCountDict.ContainsKey(p.Id.ToString().ToLower()) ? viewCountDict[p.Id.ToString().ToLower()] : 0,
                                characteristics = p.Characteristics.Select(c => new { c.Key, c.Value }).ToList(),
                                entreprise = p.Entreprise != null ? new { id = p.Entreprise.Id, name = p.Entreprise.Name } : null
                            }).ToList();

                            Console.WriteLine($"✅ Applied most viewed sorting to {totalMostViewedCount} products");

                            return Ok(new
                            {
                                filters = new { search, domainId, categoryId, discountedOnly, inStockOnly, minRating, newestOnly, sort },
                                products = mostViewedResult,
                                pagination = new
                                {
                                    currentPage = page,
                                    pageSize = pageSize,
                                    totalCount = totalMostViewedCount,
                                    totalPages = (int)Math.Ceiling(totalMostViewedCount / (double)pageSize)
                                }
                            });
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"❌ Error in mostViewed sorting: {ex.Message}");
                            // Fall back to default sorting if there's an error
                            query = query.OrderBy(p => p.Name);
                            Console.WriteLine("🔍 Applied fallback sorting: By name");
                        }
                        break;
                    case "recommended":
                        // Smart recommendations based on weighted formula:
                        // ViewCount (40%) + OrderCount (50%) + AverageRating (10%)
                        Console.WriteLine("🔍 Calculating smart recommendations based on views (40%), orders (50%), and ratings (10%)");

                        // 1. Get product views count
                        var productViewCounts = await _context.ProductViews
                            .GroupBy(pv => pv.ProductId)
                            .Select(g => new { ProductId = g.Key, ViewCount = g.Count() })
                            .ToDictionaryAsync(x => x.ProductId, x => x.ViewCount);
                        Console.WriteLine($"🔍 Retrieved view counts for {productViewCounts.Count} products");

                        // 2. Get product order counts (from the last 90 days for relevance)
                        var ninetyDaysAgo = DateTime.UtcNow.AddDays(-90);
                        var productOrderCounts = await _context.OrderItems
                            .Where(oi => oi.Order.CreatedAt >= ninetyDaysAgo)
                            .GroupBy(oi => oi.ProductId)
                            .Select(g => new { ProductId = g.Key, OrderCount = g.Sum(oi => oi.Quantity) })
                            .ToDictionaryAsync(x => x.ProductId, x => x.OrderCount);
                        Console.WriteLine($"🔍 Retrieved order counts for {productOrderCounts.Count} products");

                        // 3. Get product ratings
                        var productRatingDict = await _context.Reviews
                            .GroupBy(r => r.ProductId)
                            .Select(g => new { ProductId = g.Key, AverageRating = g.Average(r => r.Rating) })
                            .ToDictionaryAsync(x => x.ProductId, x => x.AverageRating);
                        Console.WriteLine($"🔍 Retrieved average ratings for {productRatingDict.Count} products");

                        // Get all products that match the filters
                        var allProducts = await query.ToListAsync();

                        // Calculate recommendation score for each product
                        // and sort by this score in descending order
                        var recommendedProducts = allProducts
                .Select(p => new
                {
                    Product = p,
                    Score = (
                                    // ViewCount (40%)
                                    (productViewCounts.ContainsKey(p.Id) ? productViewCounts[p.Id] : 0) * 0.4 +
                                    // OrderCount (50%)
                                    (productOrderCounts.ContainsKey(p.Id) ? productOrderCounts[p.Id] : 0) * 0.5 +
                                    // AverageRating (10%) - scale to 0-10 range for better weight distribution
                                    (productRatingDict.ContainsKey(p.Id) ? productRatingDict[p.Id] * 2 : 0) * 0.1
                                )
                })
                            .OrderByDescending(x => x.Score)
                            .Select(x => x.Product)
                            .ToList();

                        // Apply pagination in memory
                        var totalRecommendedCount = recommendedProducts.Count;
                        var paginatedRecommendedProducts = recommendedProducts
                            .Skip((page - 1) * pageSize)
                            .Take(pageSize)
                            .ToList();

                        // Map to response format
                        var recommendedResult = paginatedRecommendedProducts.Select(p => new
                        {
                            id = p.Id,
                            name = p.Name,
                            description = p.Description,
                            price = p.Price,
                            stockQuantity = p.StockQuantity,
                            categoryId = p.CategoryId,
                            category = p.Category != null ? new { id = p.Category.Id, name = p.Category.Name } : null,
                            imageUrls = p.ImageUrls ?? new string[0],
                            slug = p.Slug,
                            discount = p.Discount,
                            marque = p.Marque,
                            taille = p.Taille,
                            poids = p.Poids,
                            reference = p.Reference,
                            characteristics = p.Characteristics.Select(c => new { c.Key, c.Value }).ToList(),
                            entreprise = p.Entreprise != null ? new { id = p.Entreprise.Id, name = p.Entreprise.Name } : null
                        }).ToList();

                        Console.WriteLine($"✅ Applied smart recommendation sorting to {totalRecommendedCount} products");

                        return Ok(new
                        {
                            filters = new { search, domainId, categoryId, discountedOnly, inStockOnly, minRating, newestOnly, sort },
                            products = recommendedResult,
                            pagination = new
                            {
                                currentPage = page,
                                pageSize = pageSize,
                                totalCount = totalRecommendedCount,
                                totalPages = (int)Math.Ceiling(totalRecommendedCount / (double)pageSize)
                            }
                        });
                    case "newest":
                        query = query.OrderByDescending(p => p.CreatedAt);
                        Console.WriteLine("🔍 Applied sorting: Newest first");
                        break;
                    case "rating":
                        // For rating sort, we need to get the average rating for each product
                        var ratingData = await _context.Reviews
                            .GroupBy(r => r.ProductId)
                            .Select(g => new { ProductId = g.Key, AverageRating = g.Average(r => r.Rating) })
                            .ToListAsync();

                        // Convert to dictionary for faster lookup
                        var ratingDict = ratingData.ToDictionary(pr => pr.ProductId, pr => pr.AverageRating);

                        // Get products first, then sort in memory
                        var productsToSort = await query.ToListAsync();
                        productsToSort = productsToSort.OrderByDescending(p => ratingDict.ContainsKey(p.Id) ? ratingDict[p.Id] : 0).ToList();

                        // Apply pagination
                        var totalRatingCount = productsToSort.Count;
                        var paginatedRatingProducts = productsToSort
                            .Skip((page - 1) * pageSize)
                            .Take(pageSize)
                            .ToList();

                        // Return directly here since we've already executed the query
                        var sortedByRatingResult = paginatedRatingProducts.Select(p => new
                        {
                            id = p.Id,
                            name = p.Name,
                            description = p.Description,
                            price = p.Price,
                            stockQuantity = p.StockQuantity,
                            imageUrls = p.ImageUrls ?? new string[0],
                            slug = p.Slug,
                            sku = p.SKU,
                            discount = p.Discount,
                            marque = p.Marque,
                            taille = p.Taille,
                            poids = p.Poids,
                            reference = p.Reference,
                            categoryId = p.CategoryId,
                            category = p.Category != null ? new { id = p.Category.Id, name = p.Category.Name } : null,
                            entreprise = p.Entreprise != null ? new { id = p.Entreprise.Id, name = p.Entreprise.Name } : null
                        }).ToList();

                        Console.WriteLine($"✅ Found {sortedByRatingResult.Count} products matching criteria, sorted by rating");

                        return Ok(new
                        {
                            filters = new { search, domainId, categoryId, discountedOnly, inStockOnly, minRating, newestOnly, sort },
                            products = sortedByRatingResult,
                            pagination = new
                            {
                                currentPage = page,
                                pageSize = pageSize,
                                totalCount = totalRatingCount,
                                totalPages = (int)Math.Ceiling(totalRatingCount / (double)pageSize)
                            }
                        });

                    case "discount":
                        query = query.OrderByDescending(p => p.Discount);
                        Console.WriteLine("🔍 Applied sorting: Highest discount first");
                        break;
                    case "bestseller":
                        // For bestseller, use order quantities from the last 30 days
                        var thirtyDaysAgo = DateTime.UtcNow.AddDays(-30);
                        var bestSellerIds = await _context.OrderItems
                            .Where(oi => oi.Order.CreatedAt >= thirtyDaysAgo)
                            .GroupBy(oi => oi.ProductId)
                            .Select(g => new { ProductId = g.Key, TotalSold = g.Sum(oi => oi.Quantity) })
                            .OrderByDescending(x => x.TotalSold)
                            .Select(x => x.ProductId)
                .ToListAsync();

                        if (bestSellerIds.Any())
                        {
                            // Get all products that match the filters
                            var productsForBestseller = await query.ToListAsync();

                            // Order them by bestseller ranking
                            var rankedBestsellerProducts = productsForBestseller
                                .OrderByDescending(p => bestSellerIds.Contains(p.Id))
                                .ThenBy(p => bestSellerIds.IndexOf(p.Id))
                                .ToList();

                            // Apply pagination
                            var totalBestsellerCount = rankedBestsellerProducts.Count;
                            var paginatedBestsellerProducts = rankedBestsellerProducts
                                .Skip((page - 1) * pageSize)
                                .Take(pageSize)
                                .ToList();

                            // Map to response format
                            var bestSellerResult = paginatedBestsellerProducts.Select(p => new
                            {
                                id = p.Id,
                                name = p.Name,
                                description = p.Description,
                                price = p.Price,
                                stockQuantity = p.StockQuantity,
                                categoryId = p.CategoryId,
                                category = p.Category != null ? new { id = p.Category.Id, name = p.Category.Name } : null,
                                imageUrls = p.ImageUrls ?? new string[0],
                                slug = p.Slug,
                                discount = p.Discount,
                                marque = p.Marque,
                                taille = p.Taille,
                                poids = p.Poids,
                                reference = p.Reference,
                                characteristics = p.Characteristics.Select(c => new { c.Key, c.Value }).ToList(),
                                entreprise = p.Entreprise != null ? new { id = p.Entreprise.Id, name = p.Entreprise.Name } : null
                            }).ToList();

                            Console.WriteLine($"✅ Found {bestSellerResult.Count} products matching criteria, sorted by bestseller rank");

                            return Ok(new
                            {
                                filters = new { search, domainId, categoryId, discountedOnly, inStockOnly, minRating, newestOnly, sort },
                                products = bestSellerResult,
                                pagination = new
                                {
                                    currentPage = page,
                                    pageSize = pageSize,
                                    totalCount = totalBestsellerCount,
                                    totalPages = (int)Math.Ceiling(totalBestsellerCount / (double)pageSize)
                                }
                            });
                        }
                        // If no bestseller data, fall back to recommended
                        Console.WriteLine("No bestseller data found, falling back to default sorting");
                        break;

                    default:
                        // Default sorting is by name
                        query = query.OrderBy(p => p.Name);
                        Console.WriteLine("🔍 Applied default sorting: By name");
                        break;
                }
            }
            else
            {
                // Default sorting is by name if no sort parameter is provided
                query = query.OrderBy(p => p.Name);
                Console.WriteLine("🔍 Applied default sorting: By name");
            }

            // Execute query and get products
            var totalCount = await query.CountAsync();
            var products = await query
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            // Map to client format
            var result = products.Select(p => new
            {
                id = p.Id,
                name = p.Name,
                description = p.Description,
                price = p.Price,
                stockQuantity = p.StockQuantity,
                category = p.Category != null ? new { id = p.Category.Id, name = p.Category.Name } : null,
                imageUrls = p.ImageUrls ?? new string[0],
                slug = p.Slug,
                discount = p.Discount,
                marque = p.Marque,
                taille = p.Taille,
                poids = p.Poids,
                reference = p.Reference,
                entreprise = p.Entreprise != null ? new { id = p.Entreprise.Id, name = p.Entreprise.Name } : null
            }).ToList();

            return Ok(new
            {
                filters = new { search, domainId, categoryId, discountedOnly, inStockOnly, minRating, newestOnly, sort },
                products = result,
                pagination = new
                {
                    currentPage = page,
                    pageSize = pageSize,
                    totalCount = totalCount,
                    totalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
                }
            });
        }

        // ✅ GET: Products by Enterprise ID
        [HttpGet("enterprise/{enterpriseId}")]
        public async Task<IActionResult> GetProducts(Guid enterpriseId)
        {
            var products = await _context.Products
                .Where(p => p.EntrepriseId == enterpriseId)
                .Include(p => p.Characteristics)
                .AsNoTracking()
                .Select(p => new
                {
                    id = p.Id,
                    name = p.Name,
                    description = p.Description,
                    price = p.Price,
                    discount = p.Discount,
                    stockQuantity = p.StockQuantity,
                    categoryId = p.CategoryId,
                    imageUrls = p.ImageUrls ?? new string[0],
                    slug = p.Slug,
                    entrepriseId = p.EntrepriseId,
                    marque = p.Marque,
                    taille = p.Taille,
                    poids = p.Poids,
                    reference = p.Reference,
                    characteristics = p.Characteristics.Select(c => new { c.Key, c.Value }).ToList(),
                    shippingCost = p.ShippingCost,
                    vatRate = p.VatRate,
                    freeShipping = p.FreeShipping
                })
                .ToListAsync();

            return Ok(products);
        }

        // ✅ POST: Create a New Product
        [HttpPost]
        [Consumes("multipart/form-data")]
        [Authorize(Roles = "EntrepriseAdmin")]
        public async Task<IActionResult> CreateProduct([FromForm] ProductCreateDto productDto, [FromForm] List<IFormFile>? images)
        {
            try
            {
                // Get the authenticated user
                var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrEmpty(userId))
                {
                    return Unauthorized("User not authenticated");
                }

                // Verify the user is an EntrepriseAdmin
                var entrepriseAdmin = await _context.EntrepriseAdmins
                    .FirstOrDefaultAsync(ea => ea.UserId == Guid.Parse(userId));
                if (entrepriseAdmin == null)
                {
                    return Unauthorized("User is not an Entreprise Admin");
                }

                // Debug logging for ModelState and incoming form data
                _logger.LogInformation("Received product creation request. ModelState valid: {IsValid}", ModelState.IsValid);
                if (!ModelState.IsValid)
                {
                    foreach (var key in ModelState.Keys)
                    {
                        var errors = ModelState[key]?.Errors;
                        if (errors != null && errors.Count > 0)
                        {
                            foreach (var error in errors)
                            {
                                _logger.LogError("ModelState error for {Key}: {Error}", key, error.ErrorMessage);
                            }
                        }
                    }
                }
                // Log all form keys/values
                foreach (var key in Request.Form.Keys)
                {
                    _logger.LogInformation("Form key: {Key}, Value: {Value}", key, Request.Form[key]);
                }

                if (productDto == null || !ModelState.IsValid)
                    return BadRequest("❌ Invalid product data.");

                var imageUrls = await UploadImagesToCloudinary(images);

                // Create the new product
                var product = new Product
                {
                    Name = productDto.Name,
                    Description = productDto.Description,
                    Price = productDto.Price,
                    StockQuantity = productDto.StockQuantity,
                    Discount = productDto.Discount,
                    EntrepriseId = entrepriseAdmin.EntrepriseId,
                    CategoryId = productDto.CategoryId,
                    SKU = GenerateSKU(productDto.Name, entrepriseAdmin.EntrepriseId),
                    Slug = GenerateSlug(productDto.Name),
                    Marque = productDto.Marque,
                    Taille = productDto.Taille,
                    Poids = productDto.Poids ?? 0,
                    Reference = productDto.Reference ?? $"REF-{Guid.NewGuid().ToString().Substring(0, 8).ToUpper()}",
                    VatRate = productDto.VatRate,
                    ShippingCost = productDto.ShippingCost,
                    FreeShipping = productDto.FreeShipping,
                    ImageUrls = imageUrls.ToArray()
                };

                // Add product characteristics if provided
                if (productDto.Characteristics != null && productDto.Characteristics.Any())
                {
                    foreach (var charDto in productDto.Characteristics)
                    {
                        product.Characteristics.Add(new ProductCharacteristic
                        {
                            Key = charDto.Key,
                            Value = charDto.Value
                        });

                        // Track this characteristic key for the category
                        await TrackCategoryCharacteristicKey(productDto.CategoryId, charDto.Key);
                    }
                }

                _context.Products.Add(product);
                await _context.SaveChangesAsync();

                // Notify followers about the new product
                await _notificationService.CreateNewProductNotification(
                    entrepriseAdmin.EntrepriseId,
                    product.Id,
                    product.Name
                );

                return CreatedAtAction(nameof(GetProductById), new { id = product.Id }, new
                {
                    id = product.Id,
                    name = product.Name,
                    description = product.Description,
                    price = product.Price,
                    stockQuantity = product.StockQuantity,
                    imageUrls = product.ImageUrls
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating product");
                return StatusCode(500, $"Internal server error: {ex.Message}");
            }
        }

        // ✅ PUT: Update a Product
        [HttpPut("{id}")]
        [Consumes("multipart/form-data")]
        [Authorize(Roles = "EntrepriseAdmin")]
        public async Task<IActionResult> UpdateProduct(Guid id, [FromForm] ProductUpdateDto productDto, [FromForm] List<IFormFile>? images)
        {
            try
            {
                if (!ModelState.IsValid)
                    return BadRequest("❌ Invalid product data.");

                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (!Guid.TryParse(userId, out var parsedUserId))
                    return Unauthorized("❌ Invalid user identifier.");

                var entrepriseAdmin = await _context.EntrepriseAdmins
                    .FirstOrDefaultAsync(ea => ea.UserId == parsedUserId);

                if (entrepriseAdmin == null)
                    return Unauthorized("❌ You are not associated with any entreprise.");

                if (!entrepriseAdmin.IsOwner && !entrepriseAdmin.CanManageProducts)
                    return Forbid("❌ You do not have permission to manage products.");

                try
                {
                    // Find the product without tracking to avoid concurrency issues
                    var product = await _context.Products
                        .AsNoTracking()
                        .FirstOrDefaultAsync(p => p.Id == id && p.EntrepriseId == entrepriseAdmin.EntrepriseId);

                    if (product == null)
                        return NotFound("❌ Product not found or access denied.");

                    // Check if product was previously out of stock
                    bool wasOutOfStock = product.StockQuantity <= 0;
                    // Store current stock quantity to check if going out of stock
                    int oldStockQuantity = product.StockQuantity;

                    // Handle images
                    var existingImageUrls = productDto.ExistingImageUrls ?? Array.Empty<string>();
                    var newImageUrls = await UploadImagesToCloudinary(images);

                    // Delete images that are no longer in the existingImageUrls list
                    var imagesToDelete = product.ImageUrls.Except(existingImageUrls).ToArray();
                    if (imagesToDelete.Length > 0)
                    {
                        await DeleteCloudinaryImages(imagesToDelete);
                    }

                    // Update all product fields directly in the database
                    product = new Product
                    {
                        Id = id,
                        EntrepriseId = product.EntrepriseId,
                        Name = productDto.Name,
                        Description = productDto.Description,
                        Price = productDto.Price,
                        StockQuantity = productDto.StockQuantity,
                        CategoryId = productDto.CategoryId,
                        Discount = productDto.Discount,
                        Slug = GenerateSlug(productDto.Name),
                        Marque = productDto.Marque,
                        Taille = productDto.Taille,
                        Poids = productDto.Poids ?? 0,
                        Reference = productDto.Reference ?? $"REF-{Guid.NewGuid().ToString().Substring(0, 8).ToUpper()}",
                        VatRate = productDto.VatRate,
                        ShippingCost = productDto.ShippingCost,
                        FreeShipping = productDto.FreeShipping,
                        ImageUrls = existingImageUrls.Concat(newImageUrls).ToArray(),
                        SKU = product.SKU, // Preserve original SKU
                        CreatedAt = product.CreatedAt, // Preserve original creation date
                        CommissionRate = product.CommissionRate // Preserve commission rate
                    };

                    // Update the product with UpdateProduct entity, excluding characteristics
                    _context.Update(product);

                    // Handle characteristics separately to avoid concurrency issues
                    // 1. First, remove all existing characteristics for this product
                    var existingCharacteristics = await _context.ProductCharacteristics
                        .Where(pc => pc.ProductId == id)
                        .ToListAsync();

                    _context.ProductCharacteristics.RemoveRange(existingCharacteristics);

                    // Save changes after removing characteristics to ensure they are deleted
                    // even if no new characteristics are added
                    await _context.SaveChangesAsync();

                    // 2. Add the new characteristics if any
                    if (productDto.Characteristics != null && productDto.Characteristics.Any())
                    {
                        foreach (var charDto in productDto.Characteristics)
                        {
                            var newChar = new ProductCharacteristic
                            {
                                ProductId = id,
                                Key = charDto.Key,
                                Value = charDto.Value
                            };
                            _context.ProductCharacteristics.Add(newChar);

                            // Track this characteristic key for the category
                            await TrackCategoryCharacteristicKey(productDto.CategoryId, charDto.Key);
                        }

                        // Save changes again for the new characteristics
                        await _context.SaveChangesAsync();
                    }

                    // Check if product is now back in stock and notify subscribers
                    if (wasOutOfStock && product.StockQuantity > 0)
                    {
                        await NotifyProductBackInStock(product.Id);
                    }
                    // Check if product is going out of stock
                    else if (oldStockQuantity > 0 && product.StockQuantity <= 0)
                    {
                        _logger.LogInformation($"Product {product.Name} (ID: {product.Id}) is now out of stock. Resetting notification flags.");
                    }

                    // Fetch the complete product with characteristics to return
                    var updatedProduct = await _context.Products
                        .Include(p => p.Characteristics)
                        .FirstOrDefaultAsync(p => p.Id == id);

                    return Ok(updatedProduct);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error updating product");
                    return StatusCode(500, $"Internal server error: {ex.Message}");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating product");
                return StatusCode(500, $"Internal server error: {ex.Message}");
            }
        }

        // Notify subscribers when a product is back in stock
        private async Task NotifyProductBackInStock(Guid productId)
        {
            try
            {
                _logger.LogInformation($"Starting NotifyProductBackInStock for product ID: {productId}");

                // Find all subscribers who haven't been notified yet
                var subscribers = await _context.ProductAvailabilitySubscriptions
                    .Where(s => s.ProductId == productId && !s.IsNotified)
                    .Include(s => s.User)
                    .ToListAsync();

                _logger.LogInformation($"Found {subscribers.Count} subscribers for product ID: {productId}");

                if (subscribers.Count == 0)
                {
                    _logger.LogInformation($"No subscribers to notify for product ID: {productId}");
                    return; // No subscribers to notify
                }

                var product = await _context.Products
                    .FirstOrDefaultAsync(p => p.Id == productId);

                if (product == null)
                {
                    _logger.LogWarning($"Product not found with ID: {productId}");
                    return; // Product not found
                }

                _logger.LogInformation($"Sending back-in-stock notifications for product {product.Name} (ID: {productId}) to {subscribers.Count} subscribers");

                foreach (var subscription in subscribers)
                {
                    try
                    {
                        _logger.LogInformation($"Preparing to send notification to {subscription.User.Email} for product {product.Name}");

                        // Send notification email to the user
                        bool emailSent = await _emailService.SendBackInStockNotification(
                            subscription.User.Email,
                            subscription.User.FullName ?? "Customer",
                            product
                        );

                        if (emailSent)
                        {
                            // Mark as notified only if email was successfully sent
                            subscription.IsNotified = true;
                            _logger.LogInformation($"Back-in-stock notification sent to {subscription.User.Email} for product {product.Name}");
                        }
                        else
                        {
                            _logger.LogWarning($"Failed to send back-in-stock email to {subscription.User.Email} for product {product.Name}");
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError($"Error sending notification to user {subscription.User.Email}: {ex.Message}");
                        _logger.LogError($"Stack trace: {ex.StackTrace}");
                    }
                }

                await _context.SaveChangesAsync();

                _logger.LogInformation($"Processed notifications for {subscribers.Count} subscribers for product {product.Name} (ID: {productId})");
            }
            catch (Exception ex)
            {
                // Log the error but don't throw it - we don't want to disrupt the product update
                _logger.LogError($"Error in NotifyProductBackInStock for product {productId}: {ex.Message}");
                _logger.LogError($"Stack trace: {ex.StackTrace}");
            }
        }

        // ✅ DELETE: Delete Product
        [HttpDelete("{id}")]
        [Authorize(Roles = "EntrepriseAdmin")]
        public async Task<IActionResult> DeleteProduct(Guid id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userId, out var parsedUserId))
                return Unauthorized("❌ Invalid user identifier.");

            var entrepriseAdmin = await _context.EntrepriseAdmins.FirstOrDefaultAsync(ea => ea.UserId == parsedUserId);
            if (entrepriseAdmin == null)
                return Unauthorized("❌ You are not associated with any entreprise.");

            // ✅ Owners always have access, but EntrepriseAdmins need CanManageProducts
            if (!entrepriseAdmin.IsOwner && !entrepriseAdmin.CanManageProducts)
                return Forbid("❌ You do not have permission to delete products.");


            var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == id && p.EntrepriseId == entrepriseAdmin.EntrepriseId);
            if (product == null)
                return NotFound("❌ Product not found.");

            // ✅ Delete images from Cloudinary
            await DeleteCloudinaryImages(product.ImageUrls);

            _context.Products.Remove(product);
            await _context.SaveChangesAsync();
            return NoContent();
        }

        // ✅ GET: Product by ID
        [HttpGet("{id}")]
        public async Task<IActionResult> GetProductById(string id)
        {
            if (!Guid.TryParse(id, out var productId))
                return BadRequest("❌ Invalid product ID format.");

            var product = await _context.Products
                .Include(p => p.Characteristics)
                .Include(p => p.Entreprise)
                .Include(p => p.Category)
                .Include(p => p.Category.Domain)
                .FirstOrDefaultAsync(p => p.Id == productId);

            if (product == null)
                return NotFound("❌ Product not found");

            // Record product view
            try
            {
                // Get user ID if authenticated
                Guid? userId = null;
                if (User.Identity.IsAuthenticated)
                {
                    var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
                    if (Guid.TryParse(userIdClaim, out var parsedUserId))
                    {
                        userId = parsedUserId;
                    }
                }

                // Get client IP address
                string ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();

                // Create new product view record
                var productView = new ProductView
                {
                    ProductId = productId,
                    UserId = userId,
                    IPAddress = ipAddress,
                    ViewedAt = DateTime.UtcNow
                };

                _context.ProductViews.Add(productView);
                await _context.SaveChangesAsync();

                _logger.LogInformation($"Product view recorded for product {productId} by user {userId} from IP {ipAddress}");
            }
            catch (Exception ex)
            {
                // Just log the error but don't affect the response
                _logger.LogError($"Error recording product view: {ex.Message}");
            }

            return Ok(new
            {
                id = product.Id,
                name = product.Name,
                description = product.Description,
                price = product.Price,
                stockQuantity = product.StockQuantity,
                imageUrls = product.ImageUrls,
                slug = product.Slug,
                sku = product.SKU,
                discount = product.Discount,
                categoryId = product.CategoryId,
                categoryName = product.Category.Name,
                domainId = product.Category.DomainId,
                domainName = product.Category.Domain.Name,
                marque = product.Marque,
                taille = product.Taille,
                poids = product.Poids,
                reference = product.Reference,
                vatRate = product.VatRate,
                shippingCost = product.ShippingCost,
                freeShipping = product.FreeShipping,
                characteristics = product.Characteristics.Select(c => new { c.Key, c.Value }),
                entreprise = new
                {
                    id = product.Entreprise.Id,
                    name = product.Entreprise.Name
                }
            });
        }

        // ✅ POST: Get Filtered Products
        [HttpPost("filter")]
        public async Task<IActionResult> GetFilteredProducts([FromBody] FilterRequestDto filterRequest)
        {
            // Extract the parameter values from the filterRequest for easier use in this method
            string? search = filterRequest.Search;
            int? domainId = filterRequest.DomainId;
            int? categoryId = filterRequest.CategoryId;
            bool? discountedOnly = filterRequest.DiscountedOnly;
            bool? inStockOnly = filterRequest.InStockOnly;
            int? minRating = filterRequest.MinRating;
            bool? newestOnly = filterRequest.NewestOnly;
            string? sort = filterRequest.Sort;

            var query = _context.Products
                .Include(p => p.Entreprise)
                .Include(p => p.Category)
                .Include(p => p.Characteristics)
                .AsQueryable();

            // Log request for debugging
            Console.WriteLine($"🔍 Filter Request - CategoryId: {filterRequest.CategoryId}, DomainId: {filterRequest.DomainId}, " +
                             $"Search: {filterRequest.Search}, InStockOnly: {filterRequest.InStockOnly}, " +
                             $"DiscountedOnly: {filterRequest.DiscountedOnly}, MinRating: {filterRequest.MinRating}, " +
                             $"NewestOnly: {filterRequest.NewestOnly}, Sort: {filterRequest.Sort}, " +
                             $"ExcludeProductId: {filterRequest.ExcludeProductId}");

            // Exclude specific product if requested
            if (filterRequest.ExcludeProductId.HasValue)
            {
                query = query.Where(p => p.Id != filterRequest.ExcludeProductId.Value);
                Console.WriteLine($"🔍 Excluded product with ID: {filterRequest.ExcludeProductId}");
            }

            // Apply category filter
            if (filterRequest.CategoryId.HasValue)
            {
                query = query.Where(p => p.CategoryId == filterRequest.CategoryId.Value);
                Console.WriteLine($"🔍 Applied category filter: {filterRequest.CategoryId}");
            }

            // Apply domain filter
            if (filterRequest.DomainId.HasValue)
            {
                query = query.Where(p => p.Category.DomainId == filterRequest.DomainId.Value);
                Console.WriteLine($"🔍 Applied domain filter: {filterRequest.DomainId}");
            }

            // Apply search filter
            if (!string.IsNullOrWhiteSpace(filterRequest.Search))
            {
                var searchTerm = filterRequest.Search.ToLower();
                query = query.Where(p =>
                    p.Name.ToLower().Contains(searchTerm) ||
                    p.Description.ToLower().Contains(searchTerm) ||
                    (p.SKU ?? "").ToLower().Contains(searchTerm) ||
                    (p.Marque ?? "").ToLower().Contains(searchTerm) ||
                    (p.Reference ?? "").ToLower().Contains(searchTerm));

                Console.WriteLine($"🔍 Applied search filter for: {filterRequest.Search}");
            }

            // Apply price range filters
            if (filterRequest.MinPrice.HasValue)
            {
                query = query.Where(p => p.Price >= filterRequest.MinPrice.Value);
                Console.WriteLine($"🔍 Applied min price filter: {filterRequest.MinPrice}");
            }

            if (filterRequest.MaxPrice.HasValue)
            {
                query = query.Where(p => p.Price <= filterRequest.MaxPrice.Value);
                Console.WriteLine($"🔍 Applied max price filter: {filterRequest.MaxPrice}");
            }

            // Apply in-stock only filter
            if (filterRequest.InStockOnly == true)
            {
                query = query.Where(p => p.StockQuantity > 0);
                Console.WriteLine("🔍 Applied in-stock filter: Only products in stock");
            }

            // Apply discounted only filter
            if (filterRequest.DiscountedOnly == true)
            {
                query = query.Where(p => p.Discount > 0);
                Console.WriteLine("🔍 Applied discount filter: Only discounted products");
            }

            // Apply minimum rating filter
            if (filterRequest.MinRating.HasValue)
            {
                var productIdsWithMinRating = await _context.Reviews
                    .GroupBy(r => r.ProductId)
                    .Where(g => g.Average(r => r.Rating) >= filterRequest.MinRating.Value)
                    .Select(g => g.Key)
                    .ToListAsync();

                query = query.Where(p => productIdsWithMinRating.Contains(p.Id));
                Console.WriteLine($"🔍 Applied minimum rating filter: Rating >= {filterRequest.MinRating}");
            }

            // Apply newest only filter - products from the last 30 days
            if (filterRequest.NewestOnly == true)
            {
                var thirtyDaysAgo = DateTime.UtcNow.AddDays(-30);
                query = query.Where(p => p.CreatedAt >= thirtyDaysAgo);
                Console.WriteLine("🔍 Applied newest filter: Only products created in the last 30 days");

                // Automatically sort by CreatedAt in descending order (newest first)
                // when newestOnly filter is applied, regardless of other sort options
                query = query.OrderByDescending(p => p.CreatedAt);
                Console.WriteLine("🔍 Applied automatic sorting for newest products: Newest first by creation date");
            }

            // Apply custom filters
            if (filterRequest.Filters != null && filterRequest.Filters.Count > 0)
            {
                foreach (var filter in filterRequest.Filters)
                {
                    // Static filters (Product model properties)
                    if (filter.Key == "Marque")
                    {
                        query = query.Where(p => p.Marque.ToLower().Contains(filter.Value.ToLower()));
                    }
                    else if (filter.Key == "Taille")
                    {
                        query = query.Where(p => p.Taille.ToLower().Contains(filter.Value.ToLower()));
                    }
                    else if (filter.Key == "Poids")
                    {
                        if (double.TryParse(filter.Value, out double poidsValue))
                        {
                            query = query.Where(p => p.Poids == poidsValue);
                        }
                    }
                    else if (filter.Key == "Reference")
                    {
                        query = query.Where(p => p.Reference.ToLower().Contains(filter.Value.ToLower()));
                    }
                    else if (filter.Key == "Discount")
                    {
                        if (decimal.TryParse(filter.Value, out decimal discountValue))
                        {
                            query = query.Where(p => p.Discount >= discountValue);
                        }
                    }
                    else
                    {
                        // Dynamic filters (ProductCharacteristics)
                        string key = filter.Key;
                        string value = filter.Value;
                        query = query.Where(p => p.Characteristics.Any(c =>
                            c.Key == key && c.Value.ToLower().Contains(value.ToLower())));
                    }
                }
            }

            // Apply sorting based on the new sort parameter
            if (!string.IsNullOrEmpty(filterRequest.Sort))
            {
                switch (filterRequest.Sort.ToLower())
                {
                    case "priceAsc":
                        query = query.OrderBy(p => p.Price);
                        Console.WriteLine("🔍 Applied sorting: Price ascending");
                        break;
                    case "priceDesc":
                        query = query.OrderByDescending(p => p.Price);
                        Console.WriteLine("🔍 Applied sorting: Price descending");
                        break;
                    case "recommended":
                        // Smart recommendations based on weighted formula:
                        // ViewCount (40%) + OrderCount (50%) + AverageRating (10%)
                        Console.WriteLine("🔍 Calculating smart recommendations based on views (40%), orders (50%), and ratings (10%)");

                        // 1. Get product views count
                        var productViewCounts = await _context.ProductViews
                            .GroupBy(pv => pv.ProductId)
                            .Select(g => new { ProductId = g.Key, ViewCount = g.Count() })
                            .ToDictionaryAsync(x => x.ProductId, x => x.ViewCount);
                        Console.WriteLine($"🔍 Retrieved view counts for {productViewCounts.Count} products");

                        // 2. Get product order counts (from the last 90 days for relevance)
                        var ninetyDaysAgo = DateTime.UtcNow.AddDays(-90);
                        var productOrderCounts = await _context.OrderItems
                            .Where(oi => oi.Order.CreatedAt >= ninetyDaysAgo)
                            .GroupBy(oi => oi.ProductId)
                            .Select(g => new { ProductId = g.Key, OrderCount = g.Sum(oi => oi.Quantity) })
                            .ToDictionaryAsync(x => x.ProductId, x => x.OrderCount);
                        Console.WriteLine($"🔍 Retrieved order counts for {productOrderCounts.Count} products");

                        // 3. Get product ratings
                        var ratingsByProduct = await _context.Reviews
                            .GroupBy(r => r.ProductId)
                            .Select(g => new { ProductId = g.Key, AverageRating = g.Average(r => r.Rating) })
                            .ToDictionaryAsync(x => x.ProductId, x => x.AverageRating);
                        Console.WriteLine($"🔍 Retrieved average ratings for {ratingsByProduct.Count} products");

                        // Get all products that match the filters
                        var filteredProducts = await query.ToListAsync();

                        // Calculate recommendation score for each product
                        // and sort by this score in descending order
                        var recommendedProducts = filteredProducts
                            .Select(p => new
                            {
                                Product = p,
                                Score = (
                                    // ViewCount (40%)
                                    (productViewCounts.ContainsKey(p.Id) ? productViewCounts[p.Id] : 0) * 0.4 +
                                    // OrderCount (50%)
                                    (productOrderCounts.ContainsKey(p.Id) ? productOrderCounts[p.Id] : 0) * 0.5 +
                                    // AverageRating (10%) - scale to 0-10 range for better weight distribution
                                    (ratingsByProduct.ContainsKey(p.Id) ? ratingsByProduct[p.Id] * 2 : 0) * 0.1
                                )
                            })
                            .OrderByDescending(x => x.Score)
                            .Select(x => x.Product)
                            .ToList();

                        // Apply pagination in memory
                        var totalRecommendedCount = recommendedProducts.Count;
                        var paginatedRecommendedProducts = recommendedProducts
                            .Skip((filterRequest.Page - 1) * filterRequest.PageSize)
                            .Take(filterRequest.PageSize)
                            .ToList();

                        // Map to response format
                        var recommendedResult = paginatedRecommendedProducts.Select(p => new
                        {
                            id = p.Id,
                            name = p.Name,
                            description = p.Description,
                            price = p.Price,
                            stockQuantity = p.StockQuantity,
                            categoryId = p.CategoryId,
                            category = p.Category != null ? new { id = p.Category.Id, name = p.Category.Name } : null,
                            imageUrls = p.ImageUrls ?? new string[0],
                            slug = p.Slug,
                            discount = p.Discount,
                            marque = p.Marque,
                            taille = p.Taille,
                            poids = p.Poids,
                            reference = p.Reference,
                            characteristics = p.Characteristics.Select(c => new { c.Key, c.Value }).ToList(),
                            entreprise = p.Entreprise != null ? new { id = p.Entreprise.Id, name = p.Entreprise.Name } : null
                        }).ToList();

                        Console.WriteLine($"✅ Applied smart recommendation sorting to {totalRecommendedCount} products");

                        return Ok(new
                        {
                            products = recommendedResult,
                            pagination = new
                            {
                                currentPage = filterRequest.Page,
                                pageSize = filterRequest.PageSize,
                                totalCount = totalRecommendedCount,
                                totalPages = (int)Math.Ceiling(totalRecommendedCount / (double)filterRequest.PageSize)
                            }
                        });
                    case "newest":
                        query = query.OrderByDescending(p => p.CreatedAt);
                        Console.WriteLine("🔍 Applied sorting: Newest first");
                        break;
                    case "rating":
                        // Apply rating sort
                        var ratingData = await _context.Reviews
                            .GroupBy(r => r.ProductId)
                            .Select(g => new { ProductId = g.Key, AverageRating = g.Average(r => r.Rating) })
                            .ToListAsync();

                        // Convert to dictionary for faster lookup
                        var ratingDict = ratingData.ToDictionary(pr => pr.ProductId, pr => pr.AverageRating);

                        // Get products first, then sort in memory
                        var productsToSort = await query.ToListAsync();
                        productsToSort = productsToSort.OrderByDescending(p => ratingDict.ContainsKey(p.Id) ? ratingDict[p.Id] : 0).ToList();

                        // Apply pagination in memory
                        var totalRatingCount = productsToSort.Count;
                        var paginatedRatingProducts = productsToSort
                            .Skip((filterRequest.Page - 1) * filterRequest.PageSize)
                            .Take(filterRequest.PageSize)
                            .ToList();

                        // Map to response format
                        var sortedByRatingResult = paginatedRatingProducts.Select(p => new
                        {
                            id = p.Id,
                            name = p.Name,
                            description = p.Description,
                            price = p.Price,
                            stockQuantity = p.StockQuantity,
                            categoryId = p.CategoryId,
                            category = p.Category != null ? new { id = p.Category.Id, name = p.Category.Name } : null,
                            imageUrls = p.ImageUrls ?? new string[0],
                            slug = p.Slug,
                            discount = p.Discount,
                            marque = p.Marque,
                            taille = p.Taille,
                            poids = p.Poids,
                            reference = p.Reference,
                            characteristics = p.Characteristics.Select(c => new { c.Key, c.Value }).ToList(),
                            entreprise = p.Entreprise != null ? new { id = p.Entreprise.Id, name = p.Entreprise.Name } : null
                        }).ToList();

                        return Ok(new
                        {
                            products = sortedByRatingResult,
                            pagination = new
                            {
                                currentPage = filterRequest.Page,
                                pageSize = filterRequest.PageSize,
                                totalCount = totalRatingCount,
                                totalPages = (int)Math.Ceiling(totalRatingCount / (double)filterRequest.PageSize)
                            }
                        });
                    case "discount":
                        query = query.OrderByDescending(p => p.Discount);
                        Console.WriteLine("🔍 Applied sorting: Highest discount first");
                        break;
                    case "bestseller":
                        // For bestseller, use order quantities from the last 30 days
                        var thirtyDaysAgo = DateTime.UtcNow.AddDays(-30);
                        var bestSellerIds = await _context.OrderItems
                            .Where(oi => oi.Order.CreatedAt >= thirtyDaysAgo)
                            .GroupBy(oi => oi.ProductId)
                            .Select(g => new { ProductId = g.Key, TotalSold = g.Sum(oi => oi.Quantity) })
                            .OrderByDescending(x => x.TotalSold)
                            .Select(x => x.ProductId)
                            .ToListAsync();

                        if (bestSellerIds.Any())
                        {
                            // Get all products that match the filters
                            var productsForBestseller = await query.ToListAsync();

                            // Order them by bestseller ranking
                            var rankedBestsellerProducts = productsForBestseller
                                .OrderByDescending(p => bestSellerIds.Contains(p.Id))
                                .ThenBy(p => bestSellerIds.IndexOf(p.Id))
                                .ToList();

                            // Apply pagination
                            var totalBestsellerCount = rankedBestsellerProducts.Count;
                            var paginatedBestsellerProducts = rankedBestsellerProducts
                                .Skip((filterRequest.Page - 1) * filterRequest.PageSize)
                                .Take(filterRequest.PageSize)
                                .ToList();

                            // Map to response format
                            var bestSellerResult = paginatedBestsellerProducts.Select(p => new
                            {
                                id = p.Id,
                                name = p.Name,
                                description = p.Description,
                                price = p.Price,
                                stockQuantity = p.StockQuantity,
                                categoryId = p.CategoryId,
                                category = p.Category != null ? new { id = p.Category.Id, name = p.Category.Name } : null,
                                imageUrls = p.ImageUrls ?? new string[0],
                                slug = p.Slug,
                                discount = p.Discount,
                                marque = p.Marque,
                                taille = p.Taille,
                                poids = p.Poids,
                                reference = p.Reference,
                                characteristics = p.Characteristics.Select(c => new { c.Key, c.Value }).ToList(),
                                entreprise = p.Entreprise != null ? new { id = p.Entreprise.Id, name = p.Entreprise.Name } : null
                            }).ToList();

                            return Ok(new
                            {
                                products = bestSellerResult,
                                pagination = new
                                {
                                    currentPage = filterRequest.Page,
                                    pageSize = filterRequest.PageSize,
                                    totalCount = totalBestsellerCount,
                                    totalPages = (int)Math.Ceiling(totalBestsellerCount / (double)filterRequest.PageSize)
                                }
                            });
                        }
                        // If no bestseller data, fall back to recommended
                        Console.WriteLine("No bestseller data found, falling back to default sorting");
                        query = query.OrderBy(p => p.Name);
                        break;
                    case "mostviewed":
                        // For most viewed, get view counts from product views
                        var mostViewedIds = await _context.ProductViews
                            .GroupBy(pv => pv.ProductId)
                            .Select(g => new { ProductId = g.Key, ViewCount = g.Count() })
                            .OrderByDescending(x => x.ViewCount)
                            .Select(x => x.ProductId)
                            .ToListAsync();

                        if (mostViewedIds.Any())
                        {
                            // Get all products that match the filters
                            var productsForMostViewed = await query.ToListAsync();

                            // Order them by most viewed ranking
                            var rankedMostViewedProducts = productsForMostViewed
                                .OrderByDescending(p => mostViewedIds.Contains(p.Id))
                                .ThenBy(p => mostViewedIds.IndexOf(p.Id))
                                .ToList();

                            // Apply pagination in memory
                            var totalMostViewedCount = rankedMostViewedProducts.Count;
                            var paginatedMostViewedProducts = rankedMostViewedProducts
                                .Skip((filterRequest.Page - 1) * filterRequest.PageSize)
                                .Take(filterRequest.PageSize)
                                .ToList();

                            // Map to response format
                            var mostViewedResult = paginatedMostViewedProducts.Select(p => new
                            {
                                id = p.Id,
                                name = p.Name,
                                description = p.Description,
                                price = p.Price,
                                stockQuantity = p.StockQuantity,
                                categoryId = p.CategoryId,
                                category = p.Category != null ? new { id = p.Category.Id, name = p.Category.Name } : null,
                                imageUrls = p.ImageUrls ?? new string[0],
                                slug = p.Slug,
                                discount = p.Discount,
                                marque = p.Marque,
                                taille = p.Taille,
                                poids = p.Poids,
                                reference = p.Reference,
                                characteristics = p.Characteristics.Select(c => new { c.Key, c.Value }).ToList(),
                                entreprise = p.Entreprise != null ? new { id = p.Entreprise.Id, name = p.Entreprise.Name } : null
                            }).ToList();

                            return Ok(new
                            {
                                products = mostViewedResult,
                                pagination = new
                                {
                                    currentPage = filterRequest.Page,
                                    pageSize = filterRequest.PageSize,
                                    totalCount = totalMostViewedCount,
                                    totalPages = (int)Math.Ceiling(totalMostViewedCount / (double)filterRequest.PageSize)
                                }
                            });
                        }
                        // If no view data, fall back to recommended
                        Console.WriteLine("No view data found, falling back to default sorting");
                        query = query.OrderBy(p => p.Name);
                        break;
                    default:
                        query = query.OrderBy(p => p.Name);
                        Console.WriteLine("🔍 Applied default sorting: By name");
                        break;
                }
            }
            else if (!string.IsNullOrEmpty(filterRequest.SortBy))
            {
                // Use older sort parameter for backward compatibility
                if (filterRequest.SortBy.ToLower() == "price")
                {
                    if (filterRequest.SortDescending == true)
                        query = query.OrderByDescending(p => p.Price);
                    else
                        query = query.OrderBy(p => p.Price);
                }
                else if (filterRequest.SortBy.ToLower() == "name")
                {
                    if (filterRequest.SortDescending == true)
                        query = query.OrderByDescending(p => p.Name);
                    else
                        query = query.OrderBy(p => p.Name);
                }
                else if (filterRequest.SortBy.ToLower() == "newest")
                {
                    query = query.OrderByDescending(p => p.CreatedAt);
                }
                else
                {
                    // Fall through to smart recommendation sorting
                    Console.WriteLine("🔍 Unknown SortBy value, using smart recommendation sorting instead");
                }
            }
            else
            {
                // If newestOnly filter is applied and no explicit sort parameter,
                // maintain the sorting by CreatedAt that was applied with the filter
                if (filterRequest.NewestOnly != true)
                {
                    // Default to recommended sorting based on weighted formula:
                    // ViewCount (40%) + OrderCount (50%) + AverageRating (10%)
                    Console.WriteLine("🔍 Applying default smart recommendation sorting");

                    // 1. Get product views count
                    var productViewCounts = await _context.ProductViews
                        .GroupBy(pv => pv.ProductId)
                        .Select(g => new { ProductId = g.Key, ViewCount = g.Count() })
                        .ToDictionaryAsync(x => x.ProductId, x => x.ViewCount);
                    Console.WriteLine($"🔍 Retrieved view counts for {productViewCounts.Count} products");

                    // 2. Get product order counts (from the last 90 days for relevance)
                    var ninetyDaysAgo = DateTime.UtcNow.AddDays(-90);
                    var productOrderCounts = await _context.OrderItems
                        .Where(oi => oi.Order.CreatedAt >= ninetyDaysAgo)
                        .GroupBy(oi => oi.ProductId)
                        .Select(g => new { ProductId = g.Key, OrderCount = g.Sum(oi => oi.Quantity) })
                        .ToDictionaryAsync(x => x.ProductId, x => x.OrderCount);
                    Console.WriteLine($"🔍 Retrieved order counts for {productOrderCounts.Count} products");

                    // 3. Get product ratings
                    var ratingsByProduct = await _context.Reviews
                        .GroupBy(r => r.ProductId)
                        .Select(g => new { ProductId = g.Key, AverageRating = g.Average(r => r.Rating) })
                        .ToDictionaryAsync(x => x.ProductId, x => x.AverageRating);
                    Console.WriteLine($"🔍 Retrieved average ratings for {ratingsByProduct.Count} products");

                    // Get all products that match the filters
                    var allFilteredProducts = await query.ToListAsync();

                    // Calculate recommendation score for each product
                    // and sort by this score in descending order
                    var orderedProducts = allFilteredProducts
                        .Select(p => new
                        {
                            Product = p,
                            Score = (
                                // ViewCount (40%)
                                (productViewCounts.ContainsKey(p.Id) ? productViewCounts[p.Id] : 0) * 0.4 +
                                // OrderCount (50%)
                                (productOrderCounts.ContainsKey(p.Id) ? productOrderCounts[p.Id] : 0) * 0.5 +
                                // AverageRating (10%) - scale to 0-10 range for better weight distribution
                                (ratingsByProduct.ContainsKey(p.Id) ? ratingsByProduct[p.Id] * 2 : 0) * 0.1
                            )
                        })
                        .OrderByDescending(x => x.Score);

                    // Take only the product IDs in the correct order
                    var orderedProductIds = orderedProducts.Select(x => x.Product.Id).ToList();

                    // If we have sorted products, map them directly and return
                    if (orderedProductIds.Any())
                    {
                        // Map products to the same order as orderedProductIds
                        var sortedProducts = orderedProductIds
                            .Select(id => allFilteredProducts.First(p => p.Id == id))
                            .ToList();

                        // Apply pagination in memory
                        var totalRecommendedCount = sortedProducts.Count;
                        var paginatedRecommendedProducts = sortedProducts
                            .Skip((filterRequest.Page - 1) * filterRequest.PageSize)
                            .Take(filterRequest.PageSize)
                            .ToList();

                        var recommendedResult = paginatedRecommendedProducts.Select(p => new
                        {
                            id = p.Id,
                            name = p.Name,
                            description = p.Description,
                            price = p.Price,
                            stockQuantity = p.StockQuantity,
                            categoryId = p.CategoryId,
                            category = p.Category != null ? new { id = p.Category.Id, name = p.Category.Name } : null,
                            imageUrls = p.ImageUrls ?? new string[0],
                            slug = p.Slug,
                            discount = p.Discount,
                            marque = p.Marque,
                            taille = p.Taille,
                            poids = p.Poids,
                            reference = p.Reference,
                            characteristics = p.Characteristics.Select(c => new { c.Key, c.Value }).ToList(),
                            entreprise = p.Entreprise != null ? new { id = p.Entreprise.Id, name = p.Entreprise.Name } : null
                        }).ToList();

                        Console.WriteLine($"✅ Applied default smart recommendation sorting to {paginatedRecommendedProducts.Count} products");

                        return Ok(new
                        {
                            products = recommendedResult,
                            pagination = new
                            {
                                currentPage = filterRequest.Page,
                                pageSize = filterRequest.PageSize,
                                totalCount = totalRecommendedCount,
                                totalPages = (int)Math.Ceiling(totalRecommendedCount / (double)filterRequest.PageSize)
                            }
                        });
                    }
                    else
                    {
                        // Fallback to default sort by name if no products with scores
                        query = query.OrderBy(p => p.Name);
                        Console.WriteLine("🔍 No recommendation data found, fallback to default sorting: By name");
                    }
                }
                // If newestOnly is true, we've already sorted by CreatedAt 
                // descending in the filter handling section
            }

            // Apply pagination
            var totalProducts = await query.CountAsync();
            var totalPagesCount = (int)Math.Ceiling(totalProducts / (double)filterRequest.PageSize);

            var products = await query
                .Skip((filterRequest.Page - 1) * filterRequest.PageSize)
                .Take(filterRequest.PageSize)
                .Select(p => new
                {
                    id = p.Id,
                    name = p.Name,
                    description = p.Description,
                    price = p.Price,
                    stockQuantity = p.StockQuantity,
                    categoryId = p.CategoryId,
                    category = p.Category != null ? new { id = p.Category.Id, name = p.Category.Name } : null,
                    imageUrls = p.ImageUrls ?? new string[0],
                    slug = p.Slug,
                    discount = p.Discount,
                    marque = p.Marque,
                    taille = p.Taille,
                    poids = p.Poids,
                    reference = p.Reference,
                    vatRate = p.VatRate,
                    shippingCost = p.ShippingCost,
                    freeShipping = p.FreeShipping,
                    characteristics = p.Characteristics.Select(c => new { c.Key, c.Value }).ToList(),
                    entreprise = p.Entreprise != null ? new { id = p.Entreprise.Id, name = p.Entreprise.Name } : null
                })
                .ToListAsync();

            Console.WriteLine($"✅ Found {products.Count} products after applying all filters and pagination");

            return Ok(new
            {
                products,
                pagination = new
                {
                    currentPage = filterRequest.Page,
                    pageSize = filterRequest.PageSize,
                    totalCount = totalProducts,
                    totalPages = totalPagesCount
                }
            });
        }

        // Test endpoint to manually trigger back-in-stock notifications
        [HttpPost("test-notification/{productId}")]
        [Authorize(Roles = "EntrepriseAdmin")]
        public async Task<IActionResult> TestBackInStockNotification(Guid productId)
        {
            try
            {
                _logger.LogInformation($"Manually testing back-in-stock notification for product ID: {productId}");

                var product = await _context.Products.FindAsync(productId);
                if (product == null)
                {
                    _logger.LogWarning($"Product not found with ID: {productId}");
                    return NotFound(new { message = "Product not found" });
                }

                await NotifyProductBackInStock(productId);

                return Ok(new { message = "Test notification process completed. Check logs for details." });
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error in test notification: {ex.Message}");
                return StatusCode(500, new { message = "An error occurred while testing notifications" });
            }
        }

        // ✅ Utility Methods
        private string GenerateSKU(string productName, Guid entrepriseId) =>
            $"{new string(productName.Where(char.IsLetterOrDigit).Take(6).ToArray()).ToUpper()}-{entrepriseId.ToString()[..4]}-{DateTime.UtcNow.Ticks.ToString()[10..]}";

        private string GenerateSlug(string productName) => Regex.Replace(productName.ToLower().Trim(), @"\s+", "-");

        private async Task<List<string>> UploadImagesToCloudinary(List<IFormFile>? images)
        {
            var imageUrls = new List<string>();
            if (images != null)
                foreach (var image in images)
                    using (var stream = image.OpenReadStream())
                        imageUrls.Add((await _cloudinary.UploadAsync(new ImageUploadParams { File = new FileDescription(image.FileName, stream), Folder = "pfe-nexus-products" })).SecureUrl.AbsoluteUri);
            return imageUrls;
        }

        private async Task DeleteCloudinaryImages(string[] imageUrls)
        {
            if (imageUrls != null)
                foreach (var imageUrl in imageUrls)
                    await _cloudinary.DestroyAsync(new DeletionParams(imageUrl.Split('/').Last().Split('.')[0]));
        }

        // New endpoint to get product view statistics
        [HttpGet("{id}/view-stats")]
        [Authorize(Roles = "EntrepriseAdmin")]
        public async Task<IActionResult> GetProductViewStats(Guid id, [FromQuery] DateTime? startDate = null, [FromQuery] DateTime? endDate = null)
        {
            try
            {
                // Check if current user has access to this product
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (!Guid.TryParse(userId, out var parsedUserId))
                    return Unauthorized("❌ Invalid user identifier.");

                var entrepriseAdmin = await _context.EntrepriseAdmins.FirstOrDefaultAsync(ea => ea.UserId == parsedUserId);
                if (entrepriseAdmin == null)
                    return Unauthorized("❌ You are not associated with any entreprise.");

                // Check if product exists and belongs to the user's entreprise
                var product = await _context.Products
                    .FirstOrDefaultAsync(p => p.Id == id && p.EntrepriseId == entrepriseAdmin.EntrepriseId);

                if (product == null)
                    return NotFound("❌ Product not found or you don't have access to it.");

                // Initialize query for product views
                var query = _context.ProductViews.Where(pv => pv.ProductId == id);

                // Apply date filters if provided
                if (startDate.HasValue)
                {
                    query = query.Where(pv => pv.ViewedAt >= startDate.Value);
                }

                if (endDate.HasValue)
                {
                    // Make end date inclusive by adding one day and subtracting one tick
                    var inclusiveEndDate = endDate.Value.AddDays(1).AddTicks(-1);
                    query = query.Where(pv => pv.ViewedAt <= inclusiveEndDate);
                }

                // Get total view count
                int totalViews = await query.CountAsync();

                // Get unique viewers count (based on user ID and IP)
                var uniqueUserViews = await query
                    .Where(pv => pv.UserId.HasValue)
                    .Select(pv => pv.UserId)
                    .Distinct()
                    .CountAsync();

                var uniqueIpViews = await query
                    .Where(pv => !string.IsNullOrEmpty(pv.IPAddress))
                    .Select(pv => pv.IPAddress)
                    .Distinct()
                    .CountAsync();

                // Get views by day for the selected period
                var viewsByDay = await query
                    .GroupBy(pv => pv.ViewedAt.Date)
                    .Select(g => new { Date = g.Key, Count = g.Count() })
                    .OrderBy(x => x.Date)
                    .ToListAsync();

                // Get authenticated vs anonymous views
                var authenticatedViews = await query
                    .CountAsync(pv => pv.UserId.HasValue);

                var anonymousViews = totalViews - authenticatedViews;

                return Ok(new
                {
                    productId = id,
                    productName = product.Name,
                    totalViews,
                    uniqueUserViews,
                    uniqueIpViews,
                    authenticatedViews,
                    anonymousViews,
                    startDate = startDate ?? viewsByDay.FirstOrDefault()?.Date,
                    endDate = endDate ?? viewsByDay.LastOrDefault()?.Date,
                    viewsByDay = viewsByDay.Select(v => new
                    {
                        date = v.Date.ToString("yyyy-MM-dd"),
                        count = v.Count
                    })
                });
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error getting product view stats: {ex.Message}");
                return StatusCode(500, new { message = "Failed to get product view statistics" });
            }
        }

        // Helper method to track category characteristic keys
        private async Task TrackCategoryCharacteristicKey(int categoryId, string key)
        {
            try
            {
                // Check if this key already exists for this category
                var existingKey = await _context.CategoryCharacteristicKeys
                    .FirstOrDefaultAsync(k => k.CategoryId == categoryId && k.Key == key);

                if (existingKey != null)
                {
                    // Increment usage count
                    existingKey.UsageCount++;
                }
                else
                {
                    // Create new entry
                    var newKey = new CategoryCharacteristicKey
                    {
                        CategoryId = categoryId,
                        Key = key,
                        UsageCount = 1,
                        CreatedAt = DateTime.UtcNow
                    };
                    _context.CategoryCharacteristicKeys.Add(newKey);
                }

                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error tracking category characteristic key");
                // Don't rethrow - this is a non-critical operation
            }
        }
    }
}
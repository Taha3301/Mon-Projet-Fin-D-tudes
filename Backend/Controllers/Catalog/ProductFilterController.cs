using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PfeNexusApi.Controllers.Catalog
{
    [Route("api/products/filter")]
    [ApiController]
    public class ProductFilterController : ControllerBase
    {
        private readonly AppDbContext _context;

        public ProductFilterController(AppDbContext context)
        {
            _context = context;
        }

        // GET: api/products/filter/suggestions?search=term
        [HttpGet("suggestions")]
        public async Task<IActionResult> GetSearchSuggestions([FromQuery] string search, [FromQuery] int limit = 5)
        {
            try
            {
                if (string.IsNullOrEmpty(search) || search.Length < 2)
                {
                    return Ok(new List<object>());
                }

                Console.WriteLine($"GetSearchSuggestions called with search: {search}, limit: {limit}");

                var searchTerm = search.ToLower();
                
                // Get search suggestions with minimal data
                var suggestions = await _context.Products
                    .Include(p => p.Category)
                    .Include(p => p.Entreprise)
                    .Where(p => 
                        p.Name.ToLower().Contains(searchTerm) || 
                        p.Description.ToLower().Contains(searchTerm) || 
                        (p.Marque != null && p.Marque.ToLower().Contains(searchTerm)) ||
                        (p.Reference != null && p.Reference.ToLower().Contains(searchTerm))
                    )
                    .Take(limit)
                    .Select(p => new
                    {
                        p.Id,
                        p.Name,
                        p.Price,
                        p.Discount,
                        ImageUrl = p.ImageUrls != null && p.ImageUrls.Count() > 0 ? p.ImageUrls[0] : null,
                        Category = p.Category != null ? new { p.Category.Id, p.Category.Name } : null,
                        Entreprise = p.Entreprise != null ? new { p.Entreprise.Id, p.Entreprise.Name } : null
                    })
                    .ToListAsync();

                Console.WriteLine($"Found {suggestions.Count()} suggestions for search term: {search}");
                
                return Ok(suggestions);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = $"Error getting search suggestions: {ex.Message}" });
            }
        }

        // GET: api/products/filter
        [HttpGet]
        public async Task<IActionResult> FilterProducts(
            [FromQuery] int? domainId,
            [FromQuery] int? categoryId,
            [FromQuery] decimal? minPrice,
            [FromQuery] decimal? maxPrice,
            [FromQuery] string? search = null,
            [FromQuery] bool? discountedOnly = null,
            [FromQuery] bool? inStockOnly = null, 
            [FromQuery] int? minRating = null,
            [FromQuery] bool? newestOnly = null,
            [FromQuery] string? sort = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10)
        {
            try
            {
                Console.WriteLine($"FilterProducts called with domainId: {(domainId.HasValue ? domainId.Value.ToString() : "null")}, " +
                                 $"categoryId: {(categoryId.HasValue ? categoryId.Value.ToString() : "null")}, " +
                                 $"search: {(string.IsNullOrEmpty(search) ? "null" : search)}, " +
                                 $"price range: {minPrice}-{maxPrice}, " +
                                 $"discountedOnly: {discountedOnly}, inStockOnly: {inStockOnly}, " +
                                 $"minRating: {minRating}, newestOnly: {newestOnly}, sort: {sort}");

                // Start with all products
                var query = _context.Products
                    .Include(p => p.Category)
                    .Include(p => p.Characteristics)
                    .Include(p => p.Entreprise)
                    .AsQueryable();

                // Filter by domain (through categories)
                if (domainId.HasValue)
                {
                    var categoryIds = await _context.Categories
                        .Where(c => c.DomainId == domainId.Value)
                        .Select(c => c.Id)
                        .ToListAsync();

                    query = query.Where(p => categoryIds.Contains(p.CategoryId));
                }

                // Filter by category
                if (categoryId.HasValue)
                {
                    query = query.Where(p => p.CategoryId == categoryId.Value);
                }

                // Apply search filter
                if (!string.IsNullOrEmpty(search))
                {
                    var searchTerm = search.ToLower();
                    query = query.Where(p => 
                        p.Name.ToLower().Contains(searchTerm) || 
                        p.Description.ToLower().Contains(searchTerm) || 
                        (p.Marque != null && p.Marque.ToLower().Contains(searchTerm)) ||
                        (p.Reference != null && p.Reference.ToLower().Contains(searchTerm))
                    );
                }

                // Price filters
                if (minPrice.HasValue)
                {
                    query = query.Where(p => p.Price >= minPrice.Value);
                }

                if (maxPrice.HasValue)
                {
                    query = query.Where(p => p.Price <= maxPrice.Value);
                }

                // Discounted Only filter
                if (discountedOnly == true)
                {
                    query = query.Where(p => p.Discount > 0);
                }

                // In Stock Only filter
                if (inStockOnly == true)
                {
                    query = query.Where(p => p.StockQuantity > 0);
                }

                // Minimum Rating filter
                if (minRating.HasValue)
                {
                    var productIdsWithMinRating = await _context.Reviews
                        .GroupBy(r => r.ProductId)
                        .Where(g => g.Average(r => r.Rating) >= minRating.Value)
                        .Select(g => g.Key)
                        .ToListAsync();

                    query = query.Where(p => productIdsWithMinRating.Contains(p.Id));
                }

                // Newest Only filter - products from the last 30 days
                if (newestOnly == true)
                {
                    var thirtyDaysAgo = DateTime.UtcNow.AddDays(-30);
                    query = query.Where(p => p.CreatedAt >= thirtyDaysAgo);
                    
                    // Automatically sort by CreatedAt in descending order (newest first)
                    // when newestOnly filter is applied, regardless of other sort options
                    query = query.OrderByDescending(p => p.CreatedAt);
                }

                // Process dynamic filters from query string
                foreach (var param in HttpContext.Request.Query)
                {
                    string key = param.Key;
                    string value = param.Value.ToString();

                    // Skip non-filter parameters and system properties (those starting with $ or _)
                    if (key == "domainId" || key == "categoryId" || key == "minPrice" || 
                        key == "maxPrice" || key == "page" || key == "pageSize" || 
                        key == "search" || key == "discountedOnly" || key == "inStockOnly" ||
                        key == "minRating" || key == "newestOnly" || key == "sort" ||
                        key.StartsWith("$") || key.StartsWith("_"))
                    {
                        continue;
                    }

                    // Check if it's a static filter (Product property)
                    if (key == "Marque" || key == "Brand" || key == "Taille" || key == "Size" || key == "Poids" || key == "Weight" || key == "Reference")
                    {
                        switch (key)
                        {
                            case "Marque":
                            case "Brand":
                                query = query.Where(p => p.Marque == value);
                                break;
                            case "Taille":
                            case "Size":
                                query = query.Where(p => p.Taille == value);
                                break;
                            case "Poids":
                            case "Weight":
                                if (double.TryParse(value, out double poids))
                                {
                                    query = query.Where(p => p.Poids == poids);
                                }
                                break;
                            case "Reference":
                                query = query.Where(p => p.Reference == value);
                                break;
                            case "Discount":
                                if (decimal.TryParse(value, out decimal discount))
                                {
                                    query = query.Where(p => p.Discount == discount);
                                }
                                break;
                        }
                    }
                    else
                    {
                        // It's a dynamic filter (ProductCharacteristic)
                        query = query.Where(p => p.Characteristics.Any(c => c.Key == key && c.Value == value));
                    }
                }

                // Apply sorting
                if (!string.IsNullOrEmpty(sort))
                {
                    Console.WriteLine($"🔍 Sort parameter received: '{sort}'");
                    
                    // Normalize sort value to prevent case sensitivity issues
                    string sortLower = sort.ToLower().Trim();
                    Console.WriteLine($"🔍 Normalized sort value: '{sortLower}'");
                    
                    switch (sortLower)
                    {
                        case "priceasc":
                            Console.WriteLine("Sorting by price ascending");
                            query = query.OrderBy(p => p.Price);
                            break;
                        case "pricedesc":
                            Console.WriteLine("Sorting by price descending");
                            query = query.OrderByDescending(p => p.Price);
                            break;
                        case "newest":
                            Console.WriteLine("Sorting by newest");
                            query = query.OrderByDescending(p => p.CreatedAt);
                            break;
                        case "recommended":
                            // Smart recommendations based on weighted formula:
                            // ViewCount (40%) + OrderCount (50%) + AverageRating (10%)
                            
                            // 1. Get product views count
                            var productViewCounts = await _context.ProductViews
                                .GroupBy(pv => pv.ProductId)
                                .Select(g => new { ProductId = g.Key, ViewCount = g.Count() })
                                .ToDictionaryAsync(x => x.ProductId, x => x.ViewCount);
                                
                            // 2. Get product order counts (from the last 90 days for relevance)
                            var ninetyDaysAgo = DateTime.UtcNow.AddDays(-90);
                            var productOrderCounts = await _context.OrderItems
                                .Where(oi => oi.Order.CreatedAt >= ninetyDaysAgo)
                                .GroupBy(oi => oi.ProductId)
                                .Select(g => new { ProductId = g.Key, OrderCount = g.Sum(oi => oi.Quantity) })
                                .ToDictionaryAsync(x => x.ProductId, x => x.OrderCount);
                                
                            // 3. Get product ratings
                            var productRatings = await _context.Reviews
                                .GroupBy(r => r.ProductId)
                                .Select(g => new { ProductId = g.Key, AverageRating = g.Average(r => r.Rating) })
                                .ToDictionaryAsync(x => x.ProductId, x => x.AverageRating);
                                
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
                                        (productRatings.ContainsKey(p.Id) ? productRatings[p.Id] * 2 : 0) * 0.1
                                    )
                                })
                                .OrderByDescending(x => x.Score)
                                .Select(x => x.Product)
                                .ToList();
                                
                            // Get total count for pagination
                            int totalRecommended = orderedProducts.Count;
                            
                            // Apply pagination in memory
                            var paginatedRecommendedProducts = orderedProducts
                                .Skip((page - 1) * pageSize)
                                .Take(pageSize)
                                .ToList();
                                
                            // Map to response format
                            var recommendedResult = paginatedRecommendedProducts.Select(p => new
                            {
                                p.Id,
                                p.Name,
                                p.Description,
                                p.Price,
                                p.Discount,
                                p.StockQuantity,
                                p.ImageUrls,
                                p.Marque,
                                p.Taille,
                                p.Poids,
                                p.Reference,
                                p.SKU,
                                Category = new
                                {
                                    p.Category.Id,
                                    p.Category.Name
                                },
                                Entreprise = new
                                {
                                    p.Entreprise.Id,
                                    p.Entreprise.Name
                                },
                                Characteristics = p.Characteristics.Select(c => new
                                {
                                    c.Key,
                                    c.Value
                                }).ToList()
                            }).ToList();
                            
                            Console.WriteLine($"Applied smart recommendation sorting based on views (40%), orders (50%), and ratings (10%)");
                            
                            return Ok(new
                            {
                                products = recommendedResult,
                                pagination = new
                                {
                                    total = totalRecommended,
                                    page,
                                    pageSize,
                                    totalPages = (int)Math.Ceiling((double)totalRecommended / pageSize)
                                }
                            });
                        case "rating":
                            // For rating sort, we need to get the average rating for each product
                            var ratingData = await _context.Reviews
                                .GroupBy(r => r.ProductId)
                                .Select(g => new { ProductId = g.Key, AverageRating = g.Average(r => r.Rating) })
                                .ToListAsync();

                            // Convert to dictionary for faster lookup
                            var ratingDict = ratingData.ToDictionary(pr => pr.ProductId, pr => pr.AverageRating);

                            // Get products first, then sort in memory
                            var productsForRating = await query.ToListAsync();
                            productsForRating = productsForRating.OrderByDescending(p => ratingDict.ContainsKey(p.Id) ? ratingDict[p.Id] : 0).ToList();
                            
                            // Get total count for pagination
                            int totalRating = productsForRating.Count;
                            
                            // Apply pagination in memory
                            var paginatedRatingProducts = productsForRating
                                .Skip((page - 1) * pageSize)
                                .Take(pageSize)
                                .ToList();

                            // Map to response format
                            var sortedByRatingResult = paginatedRatingProducts.Select(p => new
                            {
                                p.Id,
                                p.Name,
                                p.Description,
                                p.Price,
                                p.Discount,
                                p.StockQuantity,
                                p.ImageUrls,
                                p.Marque,
                                p.Taille,
                                p.Poids,
                                p.Reference,
                                p.SKU,
                                Category = new
                                {
                                    p.Category.Id,
                                    p.Category.Name
                                },
                                Entreprise = new
                                {
                                    p.Entreprise.Id,
                                    p.Entreprise.Name
                                },
                                Characteristics = p.Characteristics.Select(c => new
                                {
                                    c.Key,
                                    c.Value
                                }).ToList()
                            }).ToList();

                            return Ok(new
                            {
                                products = sortedByRatingResult,
                                pagination = new
                                {
                                    total = totalRating,
                                    page,
                                    pageSize,
                                    totalPages = (int)Math.Ceiling((double)totalRating / pageSize)
                                }
                            });
                        case "discount":
                            Console.WriteLine("Sorting by discount");
                            query = query.OrderByDescending(p => p.Discount);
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

                                // Get total count for pagination
                                int totalBestseller = rankedBestsellerProducts.Count;
                                
                                // Apply pagination in memory
                                var paginatedBestsellerProducts = rankedBestsellerProducts
                                    .Skip((page - 1) * pageSize)
                                    .Take(pageSize)
                                    .ToList();

                                // Map to response format
                                var bestSellerResult = paginatedBestsellerProducts.Select(p => new
                                {
                                    p.Id,
                                    p.Name,
                                    p.Description,
                                    p.Price,
                                    p.Discount,
                                    p.StockQuantity,
                                    p.ImageUrls,
                                    p.Marque,
                                    p.Taille,
                                    p.Poids,
                                    p.Reference,
                                    p.SKU,
                                    Category = new
                                    {
                                        p.Category.Id,
                                        p.Category.Name
                                    },
                                    Entreprise = new
                                    {
                                        p.Entreprise.Id,
                                        p.Entreprise.Name
                                    },
                                    Characteristics = p.Characteristics.Select(c => new
                                    {
                                        c.Key,
                                        c.Value
                                    }).ToList()
                                }).ToList();

                                return Ok(new
                                {
                                    products = bestSellerResult,
                                    pagination = new
                                    {
                                        total = totalBestseller,
                                        page,
                                        pageSize,
                                        totalPages = (int)Math.Ceiling((double)totalBestseller / pageSize)
                                    }
                                });
                            }
                            // If no bestseller data, fall back to default
                            query = query.OrderBy(p => p.Name);
                            break;
                        case "mostviewed":
                            Console.WriteLine("⭐ Applying most viewed sorting");
                            try 
                            {
                                // Log raw database content for debugging
                                Console.WriteLine("========== DEBUG: MOST VIEWED SORTING ==========");
                                Console.WriteLine("Debugging ProductViews table contents:");
                                var allViews = await _context.ProductViews.ToListAsync();
                                Console.WriteLine($"Total view records in database: {allViews.Count}");
                                
                                // Debug output all product views for analysis
                                Console.WriteLine("All ProductView records:");
                                foreach (var view in allViews)
                                {
                                    Console.WriteLine($"View ID: {view.Id}, Product ID: {view.ProductId}, Viewed At: {view.ViewedAt}");
                                }
                                
                                // Count views by product ID directly from raw data
                                var viewsByProduct = allViews
                                    .GroupBy(v => v.ProductId.ToString().ToLower())
                                    .Select(g => new { 
                                        ProductIdString = g.Key, 
                                        ProductId = Guid.Parse(g.Key), 
                                        Count = g.Count() 
                                    })
                                    .OrderByDescending(x => x.Count)
                                    .ToList();
                                    
                                Console.WriteLine("Top 5 products by raw view count:");
                                foreach (var view in viewsByProduct.Take(5))
                                {
                                    Console.WriteLine($"Product {view.ProductId}: {view.Count} views");
                                }
                                
                                // Get all products matching filters
                                var productsToSort = await query.ToListAsync();
                                Console.WriteLine($"Products matching filters: {productsToSort.Count}");
                                
                                // Debug output all products with their IDs for comparison
                                Console.WriteLine("All products with IDs:");
                                foreach (var product in productsToSort)
                                {
                                    Console.WriteLine($"Product ID: {product.Id}, Name: {product.Name}");
                                }
                                
                                // Build dictionary from raw data
                                var viewCountDictionary = new Dictionary<string, int>();
                                foreach (var item in viewsByProduct)
                                {
                                    viewCountDictionary[item.ProductIdString] = item.Count;
                                }
                                
                                // Sort products by view count
                                var sortedProducts = productsToSort
                                    .OrderByDescending(p => {
                                        var productIdString = p.Id.ToString().ToLower();
                                        var hasViews = viewCountDictionary.ContainsKey(productIdString);
                                        var viewCount = hasViews ? viewCountDictionary[productIdString] : 0;
                                        
                                        // Debug output during sorting
                                        Console.WriteLine($"Sorting product {p.Name} (ID: {p.Id}): HasViews={hasViews}, ViewCount={viewCount}");
                                        
                                        return viewCount;
                                    })
                                    .ToList();
                                
                                // Log the sorted results
                                Console.WriteLine("Top 5 products after sorting:");
                                foreach (var product in sortedProducts.Take(5))
                                {
                                    var productIdString = product.Id.ToString().ToLower();
                                    var viewCount = viewCountDictionary.ContainsKey(productIdString) ? viewCountDictionary[productIdString] : 0;
                                    Console.WriteLine($"ID: {product.Id}, Name: {product.Name}, Views: {viewCount}");
                                }
                                
                                // Get total count for pagination
                                int totalItems = sortedProducts.Count;
                                
                                // Apply pagination
                                var paginatedProducts = sortedProducts
                                    .Skip((page - 1) * pageSize)
                                    .Take(pageSize)
                                    .ToList();
                                
                                // Map to response format
                                var result = paginatedProducts.Select(p => new
                                {
                                    p.Id,
                                    p.Name,
                                    p.Description,
                                    p.Price,
                                    p.Discount,
                                    p.StockQuantity,
                                    p.ImageUrls,
                                    p.Marque,
                                    p.Taille,
                                    p.Poids,
                                    p.Reference,
                                    p.SKU,
                                    ViewCount = viewCountDictionary.ContainsKey(p.Id.ToString().ToLower()) ? viewCountDictionary[p.Id.ToString().ToLower()] : 0,
                                    Category = new
                                    {
                                        p.Category.Id,
                                        p.Category.Name
                                    },
                                    Entreprise = new
                                    {
                                        p.Entreprise.Id,
                                        p.Entreprise.Name
                                    },
                                    Characteristics = p.Characteristics.Select(c => new
                                    {
                                        c.Key,
                                        c.Value
                                    }).ToList()
                                }).ToList();
                                
                                Console.WriteLine("========== END DEBUG ==========");
                                
                                return Ok(new
                                {
                                    products = result,
                                    pagination = new
                                    {
                                        total = totalItems,
                                        page,
                                        pageSize,
                                        totalPages = (int)Math.Ceiling((double)totalItems / pageSize)
                                    }
                                });
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"Error in mostViewed sorting: {ex.Message}");
                                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                                // Fall back to default sorting
                                query = query.OrderBy(p => p.Name);
                            }
                            break;
                        default:
                            Console.WriteLine($"⚠️ Unknown sort option: '{sortLower}', falling back to default sort by name");
                            query = query.OrderBy(p => p.Name);
                            break;
                    }
                }
                else
                {
                    // If newestOnly filter is applied and no explicit sort parameter,
                    // maintain the sorting by CreatedAt that was applied with the filter
                    if (newestOnly != true)
                    {
                        // Default to recommended sorting based on weighted formula:
                        // ViewCount (40%) + OrderCount (50%) + AverageRating (10%)
                        Console.WriteLine("Applying default smart recommendation sorting");
                        
                        // 1. Get product views count
                        var productViewCounts = await _context.ProductViews
                            .GroupBy(pv => pv.ProductId)
                            .Select(g => new { ProductId = g.Key, ViewCount = g.Count() })
                            .ToDictionaryAsync(x => x.ProductId, x => x.ViewCount);
                                
                        // 2. Get product order counts (from the last 90 days for relevance)
                        var ninetyDaysAgo = DateTime.UtcNow.AddDays(-90);
                        var productOrderCounts = await _context.OrderItems
                            .Where(oi => oi.Order.CreatedAt >= ninetyDaysAgo)
                            .GroupBy(oi => oi.ProductId)
                            .Select(g => new { ProductId = g.Key, OrderCount = g.Sum(oi => oi.Quantity) })
                            .ToDictionaryAsync(x => x.ProductId, x => x.OrderCount);
                                
                        // 3. Get product ratings
                        var productRatings = await _context.Reviews
                            .GroupBy(r => r.ProductId)
                            .Select(g => new { ProductId = g.Key, AverageRating = g.Average(r => r.Rating) })
                            .ToDictionaryAsync(x => x.ProductId, x => x.AverageRating);
                                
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
                                    (productRatings.ContainsKey(p.Id) ? productRatings[p.Id] * 2 : 0) * 0.1
                                )
                            })
                            .OrderByDescending(x => x.Score);

                        // Take only the product IDs in the correct order to use for ordering the query
                        var orderedProductIds = orderedProducts.Select(x => x.Product.Id).ToList();

                        // Use a custom ordering based on the position in the orderedProductIds list
                        if (orderedProductIds.Any())
                        {
                            // Create an expression to order by the index in orderedProductIds
                            // This keeps the database query working
                            query = query.OrderBy(p => orderedProductIds.Contains(p.Id) ? 
                                orderedProductIds.IndexOf(p.Id) : int.MaxValue);
                        }
                        else
                        {
                            // Fallback to default sort by name if no products with scores 
                            query = query.OrderBy(p => p.Name);
                        }
                    }
                    // If newestOnly is true, we've already sorted by CreatedAt 
                    // descending in the filter handling section
                }

                // Get total count for pagination
                int totalCount = await query.CountAsync();
                Console.WriteLine($"Found {totalCount} products after applying all filters");

                // Apply pagination
                var products = await query
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(p => new
                    {
                        p.Id,
                        p.Name,
                        p.Description,
                        p.Price,
                        p.Discount,
                        p.StockQuantity,
                        p.ImageUrls,
                        p.Marque,
                        p.Taille,
                        p.Poids,
                        p.Reference,
                        p.SKU,
                        Category = new
                        {
                            p.Category.Id,
                            p.Category.Name
                        },
                        Entreprise = new
                        {
                            p.Entreprise.Id,
                            p.Entreprise.Name
                        },
                        Characteristics = p.Characteristics.Select(c => new
                        {
                            c.Key,
                            c.Value
                        }).ToList()
                    })
                    .ToListAsync();

                return Ok(new
                {
                    products,
                    pagination = new
                    {
                        total = totalCount,
                        page,
                        pageSize,
                        totalPages = (int)Math.Ceiling((double)totalCount / pageSize)
                    }
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = $"Error filtering products: {ex.Message}" });
            }
        }
    }
} 
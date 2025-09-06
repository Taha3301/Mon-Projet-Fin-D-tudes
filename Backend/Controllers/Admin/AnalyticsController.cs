// ✅ FINAL CORRECTED VERSION
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PfeNexusApi.Controllers.Admin
{
    [ApiController]
    [Route("api/admin/analytics")]
    [Authorize(Roles = "Admin")]
    public class AnalyticsController : ControllerBase
    {
        private readonly AppDbContext _context;

        public AnalyticsController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet("top-kpis")]
        public async Task<IActionResult> GetTopKpis()
        {
            try
            {
                var totalQuantitySold = await _context.OrderItems.SumAsync(oi => (int?)oi.Quantity) ?? 0;
                var totalRevenue = await _context.Orders.Where(o => o.IsPaid).SumAsync(o => (decimal?)o.TotalAmount) ?? 0;
                var totalProductsSold = await _context.OrderItems.Select(oi => oi.ProductId).Distinct().CountAsync();
                var uniqueVisitors = await _context.Users.CountAsync(u => u.Role == "Client");
                var totalStockQuantity = await _context.Products.SumAsync(p => (int?)p.StockQuantity) ?? 0;
                var totalProducts = await _context.Products.CountAsync();

                var now = DateTime.UtcNow;
                var startOfWeek = now.AddDays(-(int)now.DayOfWeek);
                var startOfLastWeek = startOfWeek.AddDays(-7);

                var currentWeekSales = await _context.Orders
                    .Where(o => o.IsPaid && o.CreatedAt >= startOfWeek)
                    .SelectMany(o => o.OrderItems)
                    .SumAsync(oi => (int?)oi.Quantity) ?? 0;

                var lastWeekSales = await _context.Orders
                    .Where(o => o.IsPaid && o.CreatedAt >= startOfLastWeek && o.CreatedAt < startOfWeek)
                    .SelectMany(o => o.OrderItems)
                    .SumAsync(oi => (int?)oi.Quantity) ?? 0;

                return Ok(new
                {
                    totalQuantitySold,
                    totalRevenue,
                    totalProductsSold,
                    uniqueVisitors,
                    totalStockQuantity,
                    totalProducts,
                    currentWeekSales,
                    lastWeekSales
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error GetTopKpis: {ex.Message}");
                return StatusCode(500, "An error occurred while fetching KPIs.");
            }
        }

        [HttpGet("sales-by-category")]
        public async Task<IActionResult> GetSalesByCategory()
        {
            try
            {
                var salesByCategory = await _context.OrderItems
                    .Include(oi => oi.Product)
                    .ThenInclude(p => p.Category)
                    .Where(oi => oi.Product.CategoryId != null)
                    .GroupBy(oi => new { oi.Product.Category.Id, oi.Product.Category.Name })
                    .Select(g => new
                    {
                        categoryId = g.Key.Id,
                        categoryName = g.Key.Name,
                        totalSales = g.Sum(x => x.Quantity * x.UnitPrice)
                    })
                    .OrderByDescending(x => x.totalSales)
                    .ToListAsync();

                return Ok(salesByCategory);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error GetSalesByCategory: {ex.Message}");
                return StatusCode(500, "An error occurred while fetching sales by category.");
            }
        }

        [HttpGet("top-rated-products")]
        public async Task<IActionResult> GetTopRatedProducts(int page = 1, int pageSize = 6)
        {
            try
            {
                page = Math.Max(1, page);
                pageSize = Math.Clamp(pageSize, 1, 20);

                var query = _context.Products
                    .Select(p => new
                    {
                        productId = p.Id,
                        productName = p.Name,
                        price = p.Price,
                        imageUrl = p.ImageUrls.FirstOrDefault(),
                        averageRating = p.Reviews.Any() ? p.Reviews.Average(r => r.Rating) : 0,
                        reviewCount = p.Reviews.Count,
                        stockQuantity = p.StockQuantity
                    })
                    .OrderByDescending(p => p.averageRating)
                    .ThenByDescending(p => p.reviewCount);

                var totalCount = await query.CountAsync();

                var data = await query
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .ToListAsync();

                return Ok(new
                {
                    data,
                    pagination = new
                    {
                        currentPage = page,
                        pageSize,
                        totalItems = totalCount,
                        totalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
                    }
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error GetTopRatedProducts: {ex.Message}");
                return StatusCode(500, "An error occurred while fetching top rated products.");
            }
        }

        [HttpGet("recent-sales")]
        public async Task<IActionResult> GetRecentSales(int page = 1, int pageSize = 6)
        {
            try
            {
                page = Math.Max(1, page);
                pageSize = Math.Clamp(pageSize, 1, 20);

                var query = _context.OrderItems
                    .Include(oi => oi.Product)
                    .Include(oi => oi.Order)
                    .ThenInclude(o => o.User)
                    .Where(oi => oi.Order.IsPaid)
                    .OrderByDescending(oi => oi.Order.CreatedAt)
                    .Select(oi => new
                    {
                        productId = oi.ProductId,
                        productName = oi.Product.Name,
                        quantity = oi.Quantity,
                        price = oi.UnitPrice,
                        saleDate = oi.Order.CreatedAt,
                        customer = oi.Order.User.FullName,
                        status = oi.Product.StockQuantity > 0 ? "INSTOCK" : "OUTOFSTOCK"
                    });

                var totalCount = await query.CountAsync();

                var data = await query
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .ToListAsync();

                return Ok(new
                {
                    data,
                    pagination = new
                    {
                        currentPage = page,
                        pageSize,
                        totalItems = totalCount,
                        totalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
                    }
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error GetRecentSales: {ex.Message}");
                return StatusCode(500, "An error occurred while fetching recent sales.");
            }
        }
    }
}

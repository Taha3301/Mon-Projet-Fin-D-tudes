using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.DTO;
using PfeNexusApi.DTOs;
using PfeNexusApi.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace PfeNexusApi.Controllers.Client
{
    [Authorize]
    [Route("api/[controller]")]
    [ApiController]
    public class OrderItemController : ControllerBase
    {
        private readonly AppDbContext _context;

        public OrderItemController(AppDbContext context)
        {
            _context = context;
        }

        // ✅ GET: api/orderitem
        [Authorize(Roles = "Admin")]
        [HttpGet]
        public async Task<ActionResult<IEnumerable<OrderItemDTO>>> GetOrderItems()
        {
            var orderItems = await _context.OrderItems
                .Include(oi => oi.Order)
                .Include(oi => oi.Product)
                .Select(oi => new OrderItemDTO
                {
                    OrderItemId = oi.OrderItemId,
                    OrderId = oi.OrderId,
                    ProductId = oi.ProductId,
                    Quantity = oi.Quantity,
                    UnitPrice = oi.UnitPrice,
                    ProductName = oi.Product.Name // Add this field in DTO
                })

                .ToListAsync();

            return Ok(orderItems);
        }

        // ✅ GET: api/orderitem/{id}
        [Authorize(Roles = "Admin")]
        [HttpGet("{id}")]
        public async Task<ActionResult<OrderItemDTO>> GetOrderItem(Guid id)
        {
            var orderItem = await _context.OrderItems
                .Include(oi => oi.Order)
                .Include(oi => oi.Product)
                .Where(oi => oi.OrderItemId == id)
                .FirstOrDefaultAsync();

            if (orderItem == null)
            {
                return NotFound();
            }

            return Ok(new OrderItemDTO
            {
                OrderItemId = orderItem.OrderItemId,
                OrderId = orderItem.OrderId,
                ProductId = orderItem.ProductId,
                Quantity = orderItem.Quantity,
                UnitPrice = orderItem.UnitPrice
            });
        }


        [Authorize(Roles = "EntrepriseAdmin")]
        [HttpGet("entreprise")]
        public async Task<ActionResult<IEnumerable<OrderItemDTO>>> GetOrderItemsForEntreprise()
        {
            if (!Request.Headers.TryGetValue("X-API-KEY", out var apiKeyHeader))
                return Unauthorized("Missing API key.");

            var apiKey = apiKeyHeader.ToString();
            var user = await _context.Users.FirstOrDefaultAsync(u => u.ApiKey == apiKey);
            if (user == null || user.ApiKeyExpirationDate < DateTime.UtcNow)
                return Unauthorized("Invalid or expired API key.");

            var entrepriseAdmin = await _context.EntrepriseAdmins
                .Include(ea => ea.Entreprise)
                .FirstOrDefaultAsync(ea => ea.UserId == user.Id);

            if (entrepriseAdmin == null)
                return Forbid("Not linked to any entreprise.");

            var orderItems = await _context.OrderItems
                .Include(oi => oi.Product)
                .Where(oi => oi.Product.EntrepriseId == entrepriseAdmin.EntrepriseId)
                .Select(oi => new OrderItemDTO
                {
                    OrderItemId = oi.OrderItemId,
                    OrderId = oi.OrderId,
                    ProductId = oi.ProductId,
                    Quantity = oi.Quantity,
                    UnitPrice = oi.UnitPrice,
                    ProductName = oi.Product.Name
                })
                .ToListAsync();

            return Ok(orderItems);
        }

        // ✅ GET: api/sales
        [Authorize(Roles = "Admin")]
        [HttpGet("/api/sales")]
        public async Task<ActionResult<ProductSalesDTO>> GetTotalSales()
        {
            var orderItems = await _context.OrderItems.ToListAsync();

            var totalQuantitySold = orderItems.Sum(i => i.Quantity);
            var totalRevenue = orderItems.Sum(i => i.Quantity * i.UnitPrice);
            var totalProductsSold = orderItems.Select(i => i.ProductId).Distinct().Count();

            var result = new ProductSalesDTO
            {
                TotalQuantitySold = totalQuantitySold,
                TotalRevenue = totalRevenue,
                TotalProductsSold = totalProductsSold
            };

            return Ok(result);
        }
    }
}

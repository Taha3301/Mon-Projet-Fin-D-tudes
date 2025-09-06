using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PfeNexusApi.Services
{
    public class NotificationService
    {
        private readonly AppDbContext _context;

        public NotificationService(AppDbContext context)
        {
            _context = context;
        }

        public async Task CreateNewProductNotification(Guid entrepriseId, Guid productId, string productName)
        {
            try
            {
                // Get the enterprise
                var entreprise = await _context.Entreprises
                    .FirstOrDefaultAsync(e => e.Id == entrepriseId);

                if (entreprise == null)
                {
                    return;
                }

                // Get all users who follow this enterprise
                var followers = await _context.EntrepriseFollowers
                    .Where(ef => ef.EntrepriseId == entrepriseId)
                    .Select(ef => ef.UserId)
                    .ToListAsync();

                if (!followers.Any())
                {
                    return;
                }

                // Create notifications for each follower
                var notifications = followers.Select(userId => new UserNotification
                {
                    UserId = userId,
                    Type = "new_product",
                    Message = $"{entreprise.Name}: {productName}",
                    EntrepriseId = entrepriseId,
                    ProductId = productId,
                    CreatedAt = DateTime.UtcNow,
                    IsRead = false
                }).ToList();

                await _context.UserNotifications.AddRangeAsync(notifications);
                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                // Log error
                Console.WriteLine($"Error creating product notifications: {ex.Message}");
            }
        }
    }
} 
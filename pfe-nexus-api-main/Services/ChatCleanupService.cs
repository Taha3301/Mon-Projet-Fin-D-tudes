using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Models;

namespace PfeNexusApi.Services
{
    public class ChatCleanupService : BackgroundService
    {
        private readonly ILogger<ChatCleanupService> _logger;
        private readonly IServiceProvider _serviceProvider;

        public ChatCleanupService(
            ILogger<ChatCleanupService> logger,
            IServiceProvider serviceProvider)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await CleanupOldMessages();
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error occurred while cleaning up old messages");
                }

                // Run once per day
                await Task.Delay(TimeSpan.FromDays(1), stoppingToken);
            }
        }

        private async Task CleanupOldMessages()
        {
            using var scope = _serviceProvider.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var cutoffDate = DateTime.UtcNow.AddDays(-7);
            var oldMessages = await dbContext.ChatMessages
                .Where(m => m.Timestamp < cutoffDate)
                .ToListAsync();

            if (oldMessages.Any())
            {
                _logger.LogInformation("Deleting {Count} messages older than {Date}", 
                    oldMessages.Count, 
                    cutoffDate.ToString("yyyy-MM-dd"));

                dbContext.ChatMessages.RemoveRange(oldMessages);
                await dbContext.SaveChangesAsync();
            }
            else
            {
                _logger.LogInformation("No messages found older than {Date} to clean up", 
                    cutoffDate.ToString("yyyy-MM-dd"));
            }
        }
    }
} 
using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace PfeNexusApi.Services
{
    public interface ILoggingService
    {
        Task LogUserActivity(Guid userId, string activity, string details);
        Task LogSystemEvent(string eventType, string details, LogLevel level = LogLevel.Information);
        Task LogError(Exception ex, string context);
    }

    public class LoggingService : ILoggingService
    {
        private readonly ILogger<LoggingService> _logger;

        public LoggingService(ILogger<LoggingService> logger)
        {
            _logger = logger;
        }

        public async Task LogUserActivity(Guid userId, string activity, string details)
        {
            var logMessage = $"User {userId} performed {activity}. Details: {details}";
            _logger.LogInformation(logMessage);
            await Task.CompletedTask;
        }

        public async Task LogSystemEvent(string eventType, string details, LogLevel level = LogLevel.Information)
        {
            var logMessage = $"System Event: {eventType}. Details: {details}";
            _logger.Log(level, logMessage);
            await Task.CompletedTask;
        }

        public async Task LogError(Exception ex, string context)
        {
            var logMessage = $"Error in {context}: {ex.Message}";
            _logger.LogError(ex, logMessage);
            await Task.CompletedTask;
        }
    }
}
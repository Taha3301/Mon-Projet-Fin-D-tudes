using System;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Models;

namespace PfeNexusApi.Services
{
    public class ApiKeyService
    {
        private readonly AppDbContext _dbContext;

        public ApiKeyService(AppDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public string GenerateApiKey()
        {
            var key = new byte[32];
            using (var generator = RandomNumberGenerator.Create())
            {
                generator.GetBytes(key);
                return Convert.ToBase64String(key);
            }
        }

        public async Task<bool> ValidateApiKeyAsync(string apiKey)
        {
            var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.ApiKey == apiKey);
            if (user == null) return false;

            // Check if API key is expired
            if (user.ApiKeyExpirationDate < DateTime.UtcNow)
            {
                return false;
            }

            return true;
        }

        public async Task<string> CreateOrUpdateApiKeyForUserAsync(Guid userId)
        {
            var user = await _dbContext.Users.FindAsync(userId);
            if (user == null)
            {
                throw new InvalidOperationException("User not found");
            }

            // Generate new API key
            user.ApiKey = GenerateApiKey();
            user.ApiKeyExpirationDate = DateTime.UtcNow.AddHours(12); // Set expiration to 12 hours

            // Clean up expired API keys for this user
            var oldApiKeys = await _dbContext.Users
                .Where(u => u.Id == userId && u.ApiKeyExpirationDate < DateTime.UtcNow)
                .ToListAsync();

            foreach (var oldUser in oldApiKeys)
            {
                oldUser.ApiKey = string.Empty;
                oldUser.ApiKeyExpirationDate = DateTime.MinValue;
            }

            await _dbContext.SaveChangesAsync();
            return user.ApiKey;
        }

        public async Task<(bool isValid, Guid? userId, string role)> ValidateApiKeyAndGetUserIdAsync(string apiKey)
        {
            var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.ApiKey == apiKey);
            if (user == null || user.ApiKeyExpirationDate < DateTime.UtcNow)
            {
                return (false, null, null);
            }

            return (true, user.Id, user.Role);
        }

        public async Task<(bool isValid, Guid? userId, string? role)> GetUserByApiKeyAsync(string apiKey)
        {
            var user = await _dbContext.Users
                .FirstOrDefaultAsync(u => u.ApiKey == apiKey);

            if (user == null)
            {
                return (false, null, null);
            }

            return (true, user.Id, user.Role);
        }
    }
}
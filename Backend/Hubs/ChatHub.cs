using System;
using System.Threading.Tasks;
using System.Linq;
using System.Collections.Generic;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using PfeNexusApi.Data;
using PfeNexusApi.Models;
using PfeNexusApi.Services;
using System.Data.Common;
using Npgsql;
using Microsoft.Extensions.Logging;

namespace PfeNexusApi.Hubs
{
    public class ChatHub : Hub
    {
        private readonly AppDbContext _context;
        private readonly ApiKeyService _apiKeyService;
        private readonly ILogger<ChatHub> _logger;

        public ChatHub(AppDbContext context, ApiKeyService apiKeyService, ILogger<ChatHub> logger)
        {
            _context = context;
            _apiKeyService = apiKeyService;
            _logger = logger;
        }

        /// <summary>
        /// Helper method to authenticate users and extract API key
        /// </summary>
        private async Task<(Guid? userId, string role)> AuthenticateAsync()
        {
            var context = Context.GetHttpContext();
            if (context == null)
            {
                _logger.LogError("[AuthenticateAsync] ❌ HttpContext is null");
                throw new HubException("HttpContext is null");
            }

            // Get API key from access_token query parameter
            var apiKey = context.Request.Query["access_token"].FirstOrDefault();
            _logger.LogInformation($"[AuthenticateAsync] 📥 Incoming SignalR API Key: {apiKey}");

            if (string.IsNullOrEmpty(apiKey))
            {
                _logger.LogError("[AuthenticateAsync] ❌ API key is missing");
                throw new HubException("Connection error: API key is required");
            }

            var (isValid, userId, role) = await _apiKeyService.GetUserByApiKeyAsync(apiKey);
            if (!isValid || userId == null)
            {
                _logger.LogError($"[AuthenticateAsync] ❌ Invalid API key: {apiKey}");
                throw new HubException("Connection error: Invalid API key");
            }

            _logger.LogInformation($"[AuthenticateAsync] ✅ User authenticated - ID: {userId}, Role: {role}");
            return (userId, role);
        }

        public override async Task OnConnectedAsync()
        {
            try
            {
                var (userId, role) = await AuthenticateAsync();

                // Add to appropriate groups based on role
                if (role == "EntrepriseAdmin")
                {
                    var enterprise = await _context.Entreprises
                        .FirstOrDefaultAsync(e => e.EntrepriseAdmins.Any(a => a.UserId == userId));
                    
                    if (enterprise != null)
                    {
                        await Groups.AddToGroupAsync(Context.ConnectionId, $"Enterprise_{enterprise.Id}");
                        _logger.LogInformation($"[OnConnectedAsync] ✅ Added to enterprise group: Enterprise_{enterprise.Id}");
                    }
                    else
                    {
                        _logger.LogWarning($"[OnConnectedAsync] ⚠️ No enterprise found for admin: {userId}");
                    }
                }
                else
                {
                    await Groups.AddToGroupAsync(Context.ConnectionId, $"User_{userId}");
                    _logger.LogInformation($"[OnConnectedAsync] ✅ Added to user group: User_{userId}");
                }

                await base.OnConnectedAsync();
                _logger.LogInformation($"[OnConnectedAsync] ✅ Connection established - ConnectionId: {Context.ConnectionId}");
            }
            catch (Exception ex)
            {
                _logger.LogError($"[OnConnectedAsync] ❌ Error: {ex.Message}");
                _logger.LogError($"[OnConnectedAsync] Stack trace: {ex.StackTrace}");
                throw new HubException($"Connection error: {ex.Message}");
            }
        }

        public async Task MarkMessageAsDelivered(string messageId)
        {
            try
            {
                var (userId, role) = await AuthenticateAsync();
                if (!userId.HasValue)
                    throw new HubException("Unauthorized");

                var message = await _context.ChatMessages.FindAsync(Guid.Parse(messageId));
                if (message == null)
                    throw new HubException("Message not found");

                if (message.ReceiverId != userId)
                    throw new HubException("You are not authorized to mark this message as delivered");

                // Notify the sender that the message was delivered
                await Clients.User(message.SenderId.ToString())
                    .SendAsync("MessageDelivered", messageId, DateTime.UtcNow);

                _logger.LogInformation($"[MarkMessageAsDelivered] ✅ Message {messageId} marked as delivered");
            }
            catch (Exception ex)
            {
                _logger.LogError($"[MarkMessageAsDelivered] ❌ Error: {ex.Message}");
                throw;
            }
        }

        public async Task MarkMessageAsSeen(string messageId)
        {
            try
            {
                var (userId, role) = await AuthenticateAsync();
                if (!userId.HasValue)
                {
                    _logger.LogError("[MarkMessageAsSeen] ❌ Unauthorized - no user ID");
                    throw new HubException("Unauthorized");
                }

                _logger.LogInformation($"[MarkMessageAsSeen] 👤 User {userId} attempting to mark message {messageId} as seen");

                var message = await _context.ChatMessages.FindAsync(Guid.Parse(messageId));
                if (message == null)
                {
                    _logger.LogError($"[MarkMessageAsSeen] ❌ Message not found: {messageId}");
                    throw new HubException("Message not found");
                }

                _logger.LogInformation($"[MarkMessageAsSeen] 📨 Message details - SenderId: {message.SenderId}, ReceiverId: {message.ReceiverId}");

                if (message.ReceiverId != userId)
                {
                    _logger.LogError($"[MarkMessageAsSeen] ❌ Unauthorized - User {userId} attempted to mark message for receiver {message.ReceiverId}");
                    throw new HubException("You are not authorized to mark this message as seen");
                }

                // Notify the sender that the message was seen with the current timestamp
                var currentTime = DateTime.UtcNow;
                _logger.LogInformation($"[MarkMessageAsSeen] 📤 Notifying sender {message.SenderId} about seen message {messageId} at {currentTime}");
                await Clients.User(message.SenderId.ToString())
                    .SendAsync("MessageSeen", messageId, currentTime.ToString("o")); // Use ISO 8601 format

                _logger.LogInformation($"[MarkMessageAsSeen] ✅ Message {messageId} marked as seen by {userId}");
            }
            catch (Exception ex)
            {
                _logger.LogError($"[MarkMessageAsSeen] ❌ Error: {ex.Message}");
                _logger.LogError($"[MarkMessageAsSeen] Stack trace: {ex.StackTrace}");
                throw;
            }
        }

        public async Task MarkAllAsSeen(string chatId)
        {
            try
            {
                var (userId, role) = await AuthenticateAsync();
                if (!userId.HasValue)
                    throw new HubException("Unauthorized");

                var messages = await _context.ChatMessages
                    .Where(m => 
                        (m.SenderId.ToString() == chatId && m.ReceiverId == userId) ||
                        (m.ReceiverId.ToString() == chatId && m.SenderId == userId))
                    .Where(m => m.ReceiverId == userId)
                    .ToListAsync();

                var now = DateTime.UtcNow;
                foreach (var message in messages)
                {
                    // Notify the sender that the message was seen
                    await Clients.User(message.SenderId.ToString())
                        .SendAsync("MessageSeen", message.Id, now);
                }

                _logger.LogInformation($"[MarkAllAsSeen] ✅ Marked {messages.Count} messages as seen for chat {chatId}");
            }
            catch (Exception ex)
            {
                _logger.LogError($"[MarkAllAsSeen] ❌ Error: {ex.Message}");
                throw;
            }
        }

        public async Task MarkConversationAsDeleted(string chatId)
        {
            try
            {
                var (userId, role) = await AuthenticateAsync();
                if (!userId.HasValue)
                {
                    _logger.LogError("[MarkConversationAsDeleted] ❌ Unauthorized - no user ID");
                    throw new HubException("Unauthorized");
                }

                _logger.LogInformation($"[MarkConversationAsDeleted] 👤 User {userId} attempting to mark conversation with {chatId} as deleted");

                // Parse the chatId to a Guid
                if (!Guid.TryParse(chatId, out Guid chatGuid))
                {
                    _logger.LogError($"[MarkConversationAsDeleted] ❌ Invalid chat ID format: {chatId}");
                    await Clients.Caller.SendAsync("ConversationDeletionStatus", chatId, false, 0, "Invalid chat ID format");
                    return;
                }

                _logger.LogInformation($"[MarkConversationAsDeleted] 🔍 Looking for messages related to user {userId}");

                // Try all possible ways to find messages related to this conversation
                List<ChatMessage> messages;
                
                // First approach: Direct query with the chatGuid as userId
                var directMessages = await _context.ChatMessages
                    .Where(m => 
                        ((m.SenderId == chatGuid && m.ReceiverId == userId) || 
                         (m.ReceiverId == chatGuid && m.SenderId == userId)))
                    .ToListAsync();
                
                _logger.LogInformation($"[MarkConversationAsDeleted] 📊 Found {directMessages.Count} messages with direct user ID approach");
                
                // Second approach: Find enterprise by this ID
                var enterpriseMessages = new List<ChatMessage>();
                var enterprise = await _context.Entreprises.FindAsync(chatGuid);
                if (enterprise != null) 
                {
                    _logger.LogInformation($"[MarkConversationAsDeleted] 🏢 ChatId {chatId} is an enterprise ID");
                    enterpriseMessages = await _context.ChatMessages
                        .Where(m => m.EntrepriseId == chatGuid && 
                                (m.SenderId == userId || m.ReceiverId == userId))
                        .ToListAsync();
                    
                    _logger.LogInformation($"[MarkConversationAsDeleted] 📊 Found {enterpriseMessages.Count} messages by enterprise ID");
                }

                // Third approach: Use the chatGuid as enterprise ID and find all messages for this user
                var allUserEnterpriseMessages = new List<ChatMessage>();
                if (role == "EntrepriseAdmin")
                {
                    var userEnterprise = await _context.Entreprises
                        .FirstOrDefaultAsync(e => e.EntrepriseAdmins.Any(a => a.UserId == userId));
                    
                    if (userEnterprise != null)
                    {
                        _logger.LogInformation($"[MarkConversationAsDeleted] 🏢 User {userId} is admin of enterprise {userEnterprise.Id}");
                        allUserEnterpriseMessages = await _context.ChatMessages
                            .Where(m => m.EntrepriseId == userEnterprise.Id && 
                                    ((m.SenderId == userId && m.ReceiverId == chatGuid) || 
                                     (m.SenderId == chatGuid && m.ReceiverId == userId)))
                            .ToListAsync();
                        
                        _logger.LogInformation($"[MarkConversationAsDeleted] 📊 Found {allUserEnterpriseMessages.Count} messages by user enterprise");
                    }
                }
                
                // Combine all messages - use enterprise messages if direct messages are empty
                if (directMessages.Any())
                {
                    messages = directMessages;
                    _logger.LogInformation("[MarkConversationAsDeleted] 📊 Using direct messages");
                }
                else if (enterpriseMessages.Any())
                {
                    messages = enterpriseMessages;
                    _logger.LogInformation("[MarkConversationAsDeleted] 📊 Using enterprise messages");
                }
                else if (allUserEnterpriseMessages.Any())
                {
                    messages = allUserEnterpriseMessages;
                    _logger.LogInformation("[MarkConversationAsDeleted] 📊 Using user enterprise messages");
                }
                else
                {
                    _logger.LogWarning($"[MarkConversationAsDeleted] ⚠️ No messages found for chat {chatId} with user {userId}");
                    await Clients.Caller.SendAsync("ConversationDeletionStatus", chatId, true, 0, "No messages found to delete");
                    return;
                }

                _logger.LogInformation($"[MarkConversationAsDeleted] 🔍 Found {messages.Count} total messages to check for deletion");
                
                // Filter messages that are not already deleted
                var messagesToDelete = messages.Where(m => !m.IsDeleted).ToList();
                
                if (messagesToDelete.Count == 0)
                {
                    _logger.LogWarning($"[MarkConversationAsDeleted] ⚠️ All {messages.Count} messages are already marked as deleted");
                    await Clients.Caller.SendAsync("ConversationDeletionStatus", chatId, true, 0, "All messages already marked as deleted");
                    return;
                }
                
                _logger.LogInformation($"[MarkConversationAsDeleted] 🔍 Found {messagesToDelete.Count} messages to mark as deleted");
                
                // Mark messages as deleted
                int count = 0;
                foreach (var message in messagesToDelete)
                {
                    _logger.LogDebug($"[MarkConversationAsDeleted] 🗑️ Marking message {message.Id} (SenderId: {message.SenderId}, ReceiverId: {message.ReceiverId}) as deleted");
                    message.IsDeleted = true;
                    count++;
                }

                await _context.SaveChangesAsync();

                // Notify the caller about the successful deletion
                await Clients.Caller.SendAsync("ConversationDeletionStatus", chatId, true, count, $"Successfully marked {count} messages as deleted");

                // Notify the other party that the conversation was deleted (if applicable)
                if (directMessages.Any())
                {
                    await Clients.User(chatId)
                        .SendAsync("ConversationMarkedAsDeleted", userId.ToString());
                }

                _logger.LogInformation($"[MarkConversationAsDeleted] ✅ Marked {count} messages as deleted for conversation between {userId} and {chatId}");
            }
            catch (Exception ex)
            {
                _logger.LogError($"[MarkConversationAsDeleted] ❌ Error: {ex.Message}");
                _logger.LogError($"[MarkConversationAsDeleted] Stack trace: {ex.StackTrace}");
                await Clients.Caller.SendAsync("ConversationDeletionStatus", chatId, false, 0, $"Error: {ex.Message}");
                throw;
            }
        }

        private async Task<bool> SaveChatMessageAsync(ChatMessage chatMessage)
        {
            try
            {
                _context.ChatMessages.Add(chatMessage);
                await _context.SaveChangesAsync();
                _logger.LogInformation($"[SaveChatMessageAsync] ✅ Message saved to database: {chatMessage.Id}");
                return true;
            }
            catch (DbUpdateException dbEx)
            {
                _logger.LogError($"[SaveChatMessageAsync] 🔥 DbUpdateException saving message: {dbEx.Message}");
                
                if (dbEx.InnerException is PostgresException pgEx)
                {
                    _logger.LogError($"[SaveChatMessageAsync] 🔥 Postgres Error: {pgEx.MessageText}");
                    _logger.LogError($"[SaveChatMessageAsync] 🔥 Detail: {pgEx.Detail}");
                    _logger.LogError($"[SaveChatMessageAsync] 🔥 Hint: {pgEx.Hint}");
                    _logger.LogError($"[SaveChatMessageAsync] 🔥 Constraint: {pgEx.ConstraintName}");
                    _logger.LogError($"[SaveChatMessageAsync] 🔥 Column: {pgEx.ColumnName}");
                    _logger.LogError($"[SaveChatMessageAsync] 🔥 Table: {pgEx.TableName}");
                }
                else if (dbEx.InnerException != null)
                {
                    _logger.LogError($"[SaveChatMessageAsync] 🔥 Inner Exception: {dbEx.InnerException.Message}");
                    _logger.LogError($"[SaveChatMessageAsync] 🔥 Stack Trace: {dbEx.InnerException.StackTrace}");
                }

                throw new HubException($"Failed to save message: {dbEx.InnerException?.Message ?? dbEx.Message}");
            }
            catch (Exception ex)
            {
                _logger.LogError($"[SaveChatMessageAsync] 🔥 General Exception saving message: {ex.Message}");
                _logger.LogError($"[SaveChatMessageAsync] 🔥 Stack Trace: {ex.StackTrace}");
                throw new HubException($"Failed to save message: {ex.Message}");
            }
        }

        // Define a class to hold the message data received from the client
        public class MessageRequest
        {
            public string Message { get; set; }
            public string ReceiverId { get; set; }
            public string ProductId { get; set; }
            public string ProductName { get; set; }
            public string ProductSlug { get; set; }
            public bool IsProductChat { get; set; }
        }

        // Updated SendMessage method to accept an object parameter
        public async Task SendMessageWithProduct(MessageRequest request)
        {
            try
            {
                _logger.LogInformation($"[SendMessageWithProduct] 📨 Received message request: Message='{request.Message}', ReceiverId={request.ReceiverId}");
                _logger.LogInformation($"[SendMessageWithProduct] 📦 Product info: ProductId={request.ProductId}, ProductName={request.ProductName}, ProductSlug={request.ProductSlug}, IsProductChat={request.IsProductChat}");
                
                // Parse the product ID if it exists
                Guid? productId = null;
                if (!string.IsNullOrEmpty(request.ProductId))
                {
                    if (Guid.TryParse(request.ProductId, out Guid parsedProductId))
                    {
                        productId = parsedProductId;
                        _logger.LogInformation($"[SendMessageWithProduct] ✅ Successfully parsed product ID: {productId}");
                    }
                    else
                    {
                        _logger.LogWarning($"[SendMessageWithProduct] ⚠️ Invalid product ID format: {request.ProductId}");
                        // Try to extract UUID format
                        var uuidMatch = System.Text.RegularExpressions.Regex.Match(request.ProductId, @"([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                        if (uuidMatch.Success)
                        {
                            if (Guid.TryParse(uuidMatch.Groups[1].Value, out parsedProductId))
                            {
                                productId = parsedProductId;
                                _logger.LogInformation($"[SendMessageWithProduct] ✅ Extracted valid UUID from malformed product ID: {productId}");
                            }
                        }
                    }
                }
                
                var (userId, role) = await AuthenticateAsync();

                var user = await _context.Users.FindAsync(userId);
                if (user == null)
                {
                    _logger.LogError($"[SendMessageWithProduct] ❌ User not found: {userId}");
                    throw new HubException("User not found");
                }
                
                _logger.LogInformation($"[SendMessageWithProduct] ✅ User found: {user.FullName}");

                if (role == "EntrepriseAdmin")
                {
                    var enterprise = await _context.Entreprises
                        .FirstOrDefaultAsync(e => e.EntrepriseAdmins.Any(a => a.UserId == userId));

                    if (enterprise == null)
                    {
                        _logger.LogError($"[SendMessageWithProduct] ❌ Enterprise not found for admin: {userId}");
                        throw new HubException("Enterprise not found");
                    }
                    
                    _logger.LogInformation($"[SendMessageWithProduct] ✅ Enterprise found: {enterprise.Id}");

                    // Validate that receiver exists
                    Guid receiverGuid;
                    try
                    {
                        receiverGuid = Guid.Parse(request.ReceiverId);
                    }
                    catch (FormatException)
                    {
                        _logger.LogError($"[SendMessageWithProduct] ❌ Invalid receiver ID format: {request.ReceiverId}");
                        throw new HubException("Invalid receiver ID format");
                    }

                    var receiver = await _context.Users.FindAsync(receiverGuid);
                    if (receiver == null)
                    {
                        _logger.LogError($"[SendMessageWithProduct] ❌ Receiver not found: {request.ReceiverId}");
                        throw new HubException("Recipient user not found");
                    }

                    // Create the chat message with product information
                    var chatMessage = new ChatMessage
                    {
                        Message = request.Message,
                        SenderId = userId.Value,
                        SenderName = user.FullName ?? "Support",  // Add SenderName to database record
                        SenderRole = role,  // Explicitly set the sender's role to help with message attribution
                        ReceiverId = receiverGuid,
                        EntrepriseId = enterprise.Id,
                        ProductId = productId,
                        Timestamp = DateTime.UtcNow
                    };

                    await SaveChatMessageAsync(chatMessage);
                    _logger.LogInformation($"[SendMessageWithProduct] ✅ Message saved with product ID: {productId}");

                    // Check if we need to ensure we have the product info
                    string productName = request.ProductName;
                    string productSlug = request.ProductSlug;
                    
                    // If product ID is present but no name/slug, try to get them from the database
                    if (productId.HasValue && (string.IsNullOrEmpty(productName) || string.IsNullOrEmpty(productSlug)))
                    {
                        var product = await _context.Products.FindAsync(productId);
                        if (product != null)
                        {
                            productName = product.Name;
                            productSlug = product.Slug;
                            _logger.LogInformation($"[SendMessageWithProduct] ✅ Retrieved product info from database: {productName} ({productSlug})");
                        }
                    }

                    // For admin sending messages to client
                    var messageData = new
                    {
                        Id = chatMessage.Id,
                        Message = request.Message,
                        SenderId = userId.ToString(),
                        SenderName = user.FullName ?? "Support",  // Ensure we always have a name
                        SenderRole = role,  // Include role in message data for correct display
                        ReceiverId = receiver.Id.ToString(),
                        Timestamp = chatMessage.Timestamp,
                        ProductId = productId?.ToString(),
                        ProductName = productName,
                        ProductSlug = productSlug,
                        EntrepriseId = enterprise.Id.ToString()
                    };

                    await Clients.User(receiver.Id.ToString()).SendAsync("ReceiveMessage", messageData);
                    _logger.LogInformation($"[SendMessageWithProduct] ✅ Message sent to client: {receiver.Id}");
                    
                    // Send a copy to the sender to update their UI
                    await Clients.Caller.SendAsync("ReceiveMessage", messageData);
                }
                else
                {
                    // For regular users sending messages to enterprises
                    var enterprise = await _context.Entreprises.FindAsync(Guid.Parse(request.ReceiverId));
                    if (enterprise == null)
                    {
                        _logger.LogError($"[SendMessageWithProduct] ❌ Enterprise not found: {request.ReceiverId}");
                        throw new HubException("Enterprise not found");
                    }

                    _logger.LogInformation($"[SendMessageWithProduct] ✅ Found enterprise: {enterprise.Name}");

                    // Find the enterprise admin users
                    var enterpriseAdmins = await _context.EntrepriseAdmins
                        .Include(a => a.User)
                        .Where(a => a.EntrepriseId == enterprise.Id)
                        .ToListAsync();

                    if (!enterpriseAdmins.Any())
                    {
                        _logger.LogWarning($"[SendMessageWithProduct] ⚠️ No admins found for enterprise: {enterprise.Id}");
                        throw new HubException("No admins found for the enterprise");
                    }

                    // Get the first admin to use as the receiver (important for foreign key constraint)
                    var firstAdmin = enterpriseAdmins.First().User;
                    _logger.LogInformation($"[SendMessageWithProduct] ✅ Using admin {firstAdmin.Id} as message receiver");

                    // Create message with product information - using admin's ID as receiver instead of enterprise ID
                    var chatMessage = new ChatMessage
                    {
                        Message = request.Message,
                        SenderId = userId.Value,
                        SenderName = user.FullName ?? "Client",  // Add SenderName to database record
                        SenderRole = role,  // Explicitly set the sender's role to ensure proper message attribution
                        ReceiverId = firstAdmin.Id, // Use the admin's ID instead of enterprise ID
                        EntrepriseId = enterprise.Id,
                        ProductId = productId,  // Use the parsed product ID
                        Timestamp = DateTime.UtcNow
                    };

                    await SaveChatMessageAsync(chatMessage);
                    _logger.LogInformation($"[SendMessageWithProduct] ✅ Message saved with product ID: {productId}");

                    // Check if we need to ensure we have the product info
                    string productName = request.ProductName;
                    string productSlug = request.ProductSlug;
                    
                    // If product ID is present but no name/slug, try to get them from the database
                    if (productId.HasValue && (string.IsNullOrEmpty(productName) || string.IsNullOrEmpty(productSlug)))
                    {
                        var product = await _context.Products.FindAsync(productId);
                        if (product != null)
                        {
                            productName = product.Name;
                            productSlug = product.Slug;
                            _logger.LogInformation($"[SendMessageWithProduct] ✅ Retrieved product info from database: {productName} ({productSlug})");
                        }
                    }

                    // Prepare the message data to send
                    var messageData = new
                    {
                        Id = chatMessage.Id,
                        Message = request.Message,
                        SenderId = userId.ToString(),
                        SenderName = user.FullName ?? "Client",  // Ensure we always have a name
                        SenderRole = role,  // Include role in message data for correct attribution
                        ReceiverId = firstAdmin.Id.ToString(),
                        Timestamp = chatMessage.Timestamp,
                        ProductId = productId?.ToString(),
                        ProductName = productName,
                        ProductSlug = productSlug,
                        EntrepriseId = enterprise.Id.ToString()
                    };

                    // Send to enterprise group
                    await Clients.Group($"Enterprise_{enterprise.Id}").SendAsync("ReceiveMessage", messageData);
                    _logger.LogInformation($"[SendMessageWithProduct] ✅ Message sent to enterprise group: Enterprise_{enterprise.Id}");
                    
                    // Also send back to the sender for UI update
                    await Clients.Caller.SendAsync("ReceiveMessage", messageData);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError($"[SendMessageWithProduct] ❌ Error: {ex.Message}");
                _logger.LogError($"[SendMessageWithProduct] ❌ Stack trace: {ex.StackTrace}");
                await Clients.Caller.SendAsync("ReceiveError", ex.Message);
                throw;
            }
        }
        
        // Keep the old method for backwards compatibility
        public async Task SendMessage(string message, string receiverId, Guid? productId = null)
        {
            await SendMessageWithProduct(new MessageRequest
            {
                Message = message,
                ReceiverId = receiverId,
                ProductId = productId?.ToString(),
                IsProductChat = productId.HasValue
            });
        }

        /// <summary>
        /// Marks a message as seen by the current user
        /// </summary>
        /// <param name="messageId">The ID of the message to mark as seen</param>
        /// <returns>A task that represents the asynchronous operation</returns>
        public async Task MarkAsSeen(string messageId)
        {
            try
            {
                _logger.LogInformation($"[MarkAsSeen] 📬 Marking message as seen: {messageId}");
                
                // Get the current user
                var (userId, role) = await AuthenticateAsync();
                if (userId == null)
                {
                    await Clients.Caller.SendAsync("ReceiveError", "You must be authenticated to mark messages as seen");
                    return;
                }

                // Parse messageId to Guid
                if (!Guid.TryParse(messageId, out Guid messageGuid))
                {
                    _logger.LogError($"[MarkAsSeen] ❌ Invalid message ID format: {messageId}");
                    await Clients.Caller.SendAsync("ReceiveError", "Invalid message ID format");
                    return;
                }

                // Find the message
                var message = await _context.ChatMessages.FindAsync(messageGuid);
                if (message == null)
                {
                    _logger.LogWarning($"[MarkAsSeen] ⚠️ Message not found: {messageId}");
                    await Clients.Caller.SendAsync("ReceiveError", "Message not found");
                    return;
                }

                bool canMarkAsSeen = false;

                if (role == "EntrepriseAdmin")
                {
                    // For admins: check if message belongs to their enterprise
                    var enterprise = await _context.Entreprises
                        .FirstOrDefaultAsync(e => e.EntrepriseAdmins.Any(a => a.UserId == userId));
                    
                    if (enterprise != null && message.EntrepriseId == enterprise.Id)
                    {
                        canMarkAsSeen = true;
                    }
                }
                else
                {
                    // For regular users: can only mark if they are the recipient
                    canMarkAsSeen = message.ReceiverId == userId;
                }

                if (!canMarkAsSeen)
                {
                    _logger.LogWarning($"[MarkAsSeen] ⚠️ User {userId} not authorized to mark message {messageId} as seen");
                    await Clients.Caller.SendAsync("ReceiveError", "You are not authorized to mark this message as seen");
                    return;
                }

                // Notify the sender that the message has been seen
                _logger.LogInformation($"[MarkAsSeen] ✅ Message {messageId} marked as seen by {userId} (Role: {role})");
                await Clients.User(message.SenderId.ToString()).SendAsync("MessageSeen", messageId);
            }
            catch (Exception ex)
            {
                _logger.LogError($"[MarkAsSeen] ❌ Error: {ex.Message}");
                _logger.LogError($"[MarkAsSeen] Stack trace: {ex.StackTrace}");
                await Clients.Caller.SendAsync("ReceiveError", "An error occurred while marking the message as seen");
            }
        }

        /// <summary>
        /// Simple ping method to keep the connection alive
        /// </summary>
        /// <returns>A task that completes when the ping is acknowledged</returns>
        public Task KeepAlive()
        {
            return Task.CompletedTask;
        }

        public async Task<IEnumerable<object>> GetActiveChats()
        {
            try
            {
                var (userId, role) = await AuthenticateAsync();

                if (role == "EntrepriseAdmin")
                {
                    var enterprise = await _context.Entreprises
                        .FirstOrDefaultAsync(e => e.EntrepriseAdmins.Any(a => a.UserId == userId));

                    if (enterprise == null)
                    {
                        _logger.LogWarning($"[GetActiveChats] ⚠️ No enterprise found for admin: {userId}");
                        return Enumerable.Empty<object>();
                    }

                    // Get only client IDs (not admin IDs) who have sent messages to or received messages from this enterprise
                    // This will exclude admin-to-admin chats from the active chats list
                    var clientIds = await _context.ChatMessages
                        .Where(m => m.EntrepriseId == enterprise.Id)
                        // Join with Users to get their roles
                        .Include(m => m.Sender)
                        .Include(m => m.Receiver)
                        // Only select messages where one party is a client (not an admin)
                        .Where(m => (m.Sender != null && m.Sender.Role == "Client") ||
                                   (m.Receiver != null && m.Receiver.Role == "Client"))
                        // Get the client ID (either sender or receiver)
                        .Select(m => (m.Sender != null && m.Sender.Role == "Client") ? m.SenderId : m.ReceiverId)
                        .Distinct()
                        .ToListAsync();
                    
                    _logger.LogInformation($"[GetActiveChats] 🔄 Filtered to only show client chats, found {clientIds.Count} clients");
                        
                    _logger.LogInformation($"[GetActiveChats] 🔍 Found {clientIds.Count} unique clients for enterprise {enterprise.Id}");

                    var activeChats = new List<object>();

                    foreach (var clientId in clientIds)
                    {
                        var user = await _context.Users.FindAsync(clientId);
                        if (user == null) continue;

                        // Get the latest message for this client to show a preview
                        var lastMessage = await _context.ChatMessages
                            .Where(m => m.EntrepriseId == enterprise.Id && 
                                  ((m.SenderId == userId && m.ReceiverId == clientId) || 
                                   (m.SenderId == clientId && m.ReceiverId == userId)))
                            .OrderByDescending(m => m.Timestamp)
                            .FirstOrDefaultAsync();

                        var unreadCount = await _context.ChatMessages
                            .CountAsync(m => m.EntrepriseId == enterprise.Id && 
                                       m.SenderId == clientId && 
                                       m.ReceiverId == userId);

                        // Check if this client has product-related chats
                        var productChatMessage = await _context.ChatMessages
                            .Where(m => m.EntrepriseId == enterprise.Id &&
                                   ((m.SenderId == userId && m.ReceiverId == clientId) ||
                                    (m.SenderId == clientId && m.ReceiverId == userId)) &&
                                   m.ProductId != null)
                            .OrderByDescending(m => m.Timestamp)
                            .FirstOrDefaultAsync();

                        // Include product information if available
                        string productName = null;
                        string productSlug = null;
                        string productId = null;

                        if (productChatMessage?.ProductId != null)
                        {
                            var product = await _context.Products.FindAsync(productChatMessage.ProductId);
                            if (product != null)
                            {
                                productId = product.Id.ToString();
                                productName = product.Name;
                                productSlug = product.Slug;
                                _logger.LogInformation($"[GetActiveChats] ✅ Found product info for chat with client {clientId}: {productName}");
                            }
                        }

                        activeChats.Add(new
                        {
                            ClientId = clientId.ToString(),
                            ClientName = user.FullName,
                            LastMessage = lastMessage?.Message,
                            LastMessageTime = lastMessage?.Timestamp,
                            UnreadCount = unreadCount,
                            ProductId = productId,
                            ProductName = productName,
                            ProductSlug = productSlug
                        });
                    }

                    _logger.LogInformation($"[GetActiveChats] ✅ Found {activeChats.Count} active chats for enterprise {enterprise.Id}");
                    return activeChats;
                }
                else
                {
                    // For regular users, get all their chats with different enterprises
                    var user = await _context.Users.FindAsync(userId);
                    if (user == null)
                    {
                        _logger.LogWarning($"[GetActiveChats] ⚠️ User not found: {userId}");
                        return Enumerable.Empty<object>();
                    }

                    // Find all enterprises the user has chatted with
                    var enterpriseIds = await _context.ChatMessages
                        .Where(m => m.SenderId == userId || m.ReceiverId == userId)
                        .Select(m => m.EntrepriseId)
                        .Distinct()
                        .ToListAsync();

                    if (!enterpriseIds.Any())
                    {
                        _logger.LogWarning($"[GetActiveChats] ⚠️ No chat history found for user: {userId}");
                        return Enumerable.Empty<object>();
                    }

                    var activeChats = new List<object>();

                    foreach (var enterpriseId in enterpriseIds)
                    {
                        var enterprise = await _context.Entreprises
                            .Include(e => e.EntrepriseAdmins)
                            .ThenInclude(ea => ea.User)
                            .FirstOrDefaultAsync(e => e.Id == enterpriseId);

                        if (enterprise == null || !enterprise.EntrepriseAdmins.Any())
                        {
                            continue;
                        }

                        var admin = enterprise.EntrepriseAdmins.FirstOrDefault()?.User;
                        if (admin == null)
                        {
                            continue;
                        }

                        // Get the latest message for this enterprise to show a preview
                        var lastMessage = await _context.ChatMessages
                            .Where(m => m.EntrepriseId == enterpriseId && 
                                      (m.SenderId == userId || m.ReceiverId == userId))
                            .OrderByDescending(m => m.Timestamp)
                            .FirstOrDefaultAsync();

                        var unreadCount = await _context.ChatMessages
                            .CountAsync(m => m.EntrepriseId == enterpriseId &&
                                          m.ReceiverId == userId);

                        // Check if this chat has product-related messages
                        var productChatMessage = await _context.ChatMessages
                            .Where(m => m.EntrepriseId == enterpriseId &&
                                   (m.SenderId == userId || m.ReceiverId == userId) &&
                                   m.ProductId != null)
                            .OrderByDescending(m => m.Timestamp)
                            .FirstOrDefaultAsync();

                        // Include product information if available
                        string productName = null;
                        string productSlug = null;
                        string productId = null;

                        if (productChatMessage?.ProductId != null)
                        {
                            var product = await _context.Products.FindAsync(productChatMessage.ProductId);
                            if (product != null)
                            {
                                productId = product.Id.ToString();
                                productName = product.Name;
                                productSlug = product.Slug;
                                _logger.LogInformation($"[GetActiveChats] ✅ Found product info for chat with enterprise {enterpriseId}: {productName}");
                            }
                        }

                        activeChats.Add(new
                        {
                            ClientId = admin.Id.ToString(),
                            ClientName = enterprise.Name, // Use enterprise name instead of admin name
                            EntrepriseId = enterprise.Id.ToString(),
                            LastMessage = lastMessage?.Message,
                            LastMessageTime = lastMessage?.Timestamp,
                            UnreadCount = unreadCount,
                            ProductId = productId,
                            ProductName = productName,
                            ProductSlug = productSlug
                        });
                    }

                    _logger.LogInformation($"[GetActiveChats] ✅ Found {activeChats.Count} active chats for user {userId}");
                    return activeChats;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError($"[GetActiveChats] ❌ Error: {ex.Message}");
                _logger.LogError($"[GetActiveChats] Stack trace: {ex.StackTrace}");
                throw new HubException($"Failed to get active chats: {ex.Message}");
            }
        }

        public async Task<List<object>> GetChatHistory(string clientId)
        {
            try
            {
                _logger.LogInformation($"[GetChatHistory] 📜 Getting chat history for client: {clientId}");
                
                var (userId, role) = await AuthenticateAsync();

                if (role == "EntrepriseAdmin")
                {
                    var enterprise = await _context.Entreprises
                        .FirstOrDefaultAsync(e => e.EntrepriseAdmins.Any(a => a.UserId == userId));

                    if (enterprise == null)
                    {
                        _logger.LogWarning($"[GetChatHistory] ⚠️ No enterprise found for admin: {userId}");
                        return new List<object>();
                    }

                    var messages = await _context.ChatMessages
                        .Include(m => m.Sender)
                        .Include(m => m.Receiver)  // Also include receiver for role information
                        .Where(m => m.EntrepriseId == enterprise.Id &&
                                  (m.SenderId.ToString() == clientId || m.ReceiverId.ToString() == clientId) &&
                                  !m.IsDeleted)
                        .OrderBy(m => m.Timestamp)
                        .ToListAsync();
                
                    _logger.LogInformation($"[GetChatHistory] 🔍 Found {messages.Count} messages between client {clientId} and enterprise {enterprise.Id}");

                    // Mark messages as seen
                    var unreadMessages = messages.Where(m => m.SenderId.ToString() == clientId);

                    // Remove the foreach loop that sets IsSeen
                    // We'll just notify about seen messages without changing the database
                    foreach (var message in unreadMessages)
                    {
                        // Notify the sender that their message was seen
                        await Clients.User(message.SenderId.ToString())
                            .SendAsync("MessageSeen", message.Id.ToString());
                    }

                    // Enhance messages with product information
                    var enhancedMessages = new List<object>();
                    foreach (var message in messages)
                    {
                        // Check if this message has product info
                        string productName = null;
                        string productSlug = null;
                        
                        if (message.ProductId.HasValue)
                        {
                            var product = await _context.Products.FindAsync(message.ProductId.Value);
                            if (product != null)
                            {
                                productName = product.Name;
                                productSlug = product.Slug;
                            }
                        }
                        
                        enhancedMessages.Add(new
                        {
                            Id = message.Id.ToString(),
                            Message = message.Message,
                            SenderId = message.SenderId.ToString(),
                            SenderName = message.Sender?.FullName ?? "Unknown",
                            SenderRole = message.Sender?.Role ?? "User", // Add sender role for admin attribution
                            ReceiverId = message.ReceiverId.ToString(),
                            Timestamp = message.Timestamp,
                            IsSeen = message.IsSeen,
                            ProductId = message.ProductId?.ToString(),
                            ProductName = productName,
                            ProductSlug = productSlug,
                            EntrepriseId = message.EntrepriseId.ToString()
                        });
                    }

                    _logger.LogInformation($"[GetChatHistory] ✅ Retrieved {messages.Count} messages for client {clientId}");
                    return enhancedMessages;
                }
                else
                {
                    // For regular users, find chat history with enterprise by clientId
                    // The clientId could be either the enterprise ID or the admin's user ID
                    
                    var messages = new List<ChatMessage>();
                    
                    // Try to parse the clientId as Guid
                    if (!Guid.TryParse(clientId, out Guid clientGuid))
                    {
                        _logger.LogWarning($"[GetChatHistory] ⚠️ Invalid client ID format: {clientId}");
                        return new List<object>();
                    }
                    
                    // First try: Check if the clientId is an enterprise ID
                    var enterprise = await _context.Entreprises.FindAsync(clientGuid);
                    if (enterprise != null)
                    {
                        _logger.LogInformation($"[GetChatHistory] ✅ Found enterprise by ID: {clientGuid}");
                        
                        messages = await _context.ChatMessages
                            .Include(m => m.Sender)
                            .Where(m => m.EntrepriseId == clientGuid && 
                                      (m.SenderId == userId || m.ReceiverId == userId) &&
                                      !m.IsDeleted)
                            .OrderBy(m => m.Timestamp)
                            .ToListAsync();
                    }
                    else
                    {
                        // Second try: Check if clientId is an admin's user ID
                        var enterpriseAdmin = await _context.EntrepriseAdmins
                            .FirstOrDefaultAsync(a => a.UserId == clientGuid);
                            
                        if (enterpriseAdmin != null)
                        {
                            _logger.LogInformation($"[GetChatHistory] ✅ Found enterprise via admin: {enterpriseAdmin.EntrepriseId}");
                            
                            messages = await _context.ChatMessages
                                .Include(m => m.Sender)
                                .Where(m => m.EntrepriseId == enterpriseAdmin.EntrepriseId && 
                                          (m.SenderId == userId || m.ReceiverId == userId) &&
                                          !m.IsDeleted)
                                .OrderBy(m => m.Timestamp)
                                .ToListAsync();
                        }
                        else
                        {
                            _logger.LogWarning($"[GetChatHistory] ⚠️ Could not find enterprise or admin with ID: {clientId}");
                            return new List<object>();
                        }
                    }
                    
                    // Mark messages as seen
                    var unreadMessages = messages.Where(m => m.SenderId.ToString() == clientId);

                    // Remove the foreach loop that sets IsSeen
                    // We'll just notify about seen messages without changing the database
                    foreach (var message in unreadMessages)
                    {
                        // Notify the sender that their message was seen
                        await Clients.User(message.SenderId.ToString())
                            .SendAsync("MessageSeen", message.Id.ToString());
                    }

                    // Enhance messages with product information
                    var enhancedMessages = new List<object>();
                    foreach (var message in messages)
                    {
                        // Check if this message has product info
                        string productName = null;
                        string productSlug = null;
                        
                        if (message.ProductId.HasValue)
                        {
                            var product = await _context.Products.FindAsync(message.ProductId.Value);
                            if (product != null)
                            {
                                productName = product.Name;
                                productSlug = product.Slug;
                            }
                        }
                        
                        enhancedMessages.Add(new
                        {
                            Id = message.Id.ToString(),
                            Message = message.Message,
                            SenderId = message.SenderId.ToString(),
                            SenderName = message.Sender?.FullName ?? "Unknown",
                            SenderRole = message.Sender?.Role ?? "User", // Add sender role for admin attribution
                            ReceiverId = message.ReceiverId.ToString(),
                            Timestamp = message.Timestamp,
                            IsSeen = message.IsSeen,
                            ProductId = message.ProductId?.ToString(),
                            ProductName = productName,
                            ProductSlug = productSlug,
                            EntrepriseId = message.EntrepriseId.ToString()
                        });
                    }

                    _logger.LogInformation($"[GetChatHistory] ✅ Retrieved {messages.Count} messages for user {userId}");
                    return enhancedMessages;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError($"[GetChatHistory] ❌ Error: {ex.Message}");
                _logger.LogError($"[GetChatHistory] Stack trace: {ex.StackTrace}");
                throw new HubException($"Failed to get chat history: {ex.Message}");
            }
        }
    }
} 
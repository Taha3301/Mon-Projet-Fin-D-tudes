using System;

namespace PfeNexusApi.Models
{
    public class ActiveChat
    {
        public string ClientId { get; set; }
        public string ClientName { get; set; }
        public string LastMessage { get; set; }
        public DateTime LastMessageTime { get; set; }
        public int UnreadCount { get; set; }
    }
} 
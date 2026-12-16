using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using PatientManagementSystem.Services;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace PatientManagementSystem.Hubs
{
    [Authorize]
    public class ChatHub : Hub
    {
        private readonly IChatService _chatService;
        private readonly ILogger<ChatHub> _logger;

        public ChatHub(IChatService chatService, ILogger<ChatHub> logger)
        {
            _chatService = chatService;
            _logger = logger;
        }

        public async Task SendMessage(string receiverId, string content)
        {
            var senderIdClaim = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(senderIdClaim) || !Guid.TryParse(senderIdClaim, out var senderId))
                throw new HubException("Unauthorized sender.");

            if (!Guid.TryParse(receiverId, out var receiverIdGuid))
                throw new HubException("Invalid receiver ID.");

            if (string.IsNullOrWhiteSpace(content) || content.Length > 4000)
                throw new HubException("Message content must be between 1 and 4000 characters.");

            try
            {
                var message = await _chatService.SaveMessageAsync(senderId, receiverIdGuid, content.Trim());
                var firstName = Context.User?.FindFirst(ClaimTypes.GivenName)?.Value ?? string.Empty;
                var lastName = Context.User?.FindFirst(ClaimTypes.Surname)?.Value ?? string.Empty;
                var senderName = $"{firstName} {lastName}".Trim();
                if (string.IsNullOrEmpty(senderName))
                {
                    senderName = "Someone";
                }

                await Clients.User(receiverId).SendAsync("ReceiveMessage", new
                {
                    id = message.Id,
                    senderId = message.SenderId,
                    senderName = senderName,
                    receiverId = message.ReceiverId,
                    content = message.Content,
                    sentAt = message.SentAt,
                    isRead = message.IsRead
                });
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.LogWarning(ex, "Unauthorized chat attempt from {SenderId} to {ReceiverId}", senderId, receiverIdGuid);
                throw new HubException("You are not authorized to message this user.");
            }
            catch (ArgumentException ex)
            {
                throw new HubException(ex.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending chat message from {SenderId} to {ReceiverId}", senderId, receiverIdGuid);
                throw new HubException("Failed to send message.");
            }
        }
    }
}

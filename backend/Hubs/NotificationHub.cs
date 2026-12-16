using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace PatientManagementSystem.Hubs
{
    [Authorize]
    public class NotificationHub : Hub
    {
        [Authorize(Roles = "Admin,Doctor,Nurse")]
        public async Task SendNotification(string userId, string message)
        {
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(message))
                return;

            await Clients.User(userId).SendAsync("ReceiveNotification", message);
        }

        [Authorize(Roles = "Admin")]
        public async Task BroadcastNotification(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            await Clients.All.SendAsync("ReceiveBroadcast", message);
        }
    }
}

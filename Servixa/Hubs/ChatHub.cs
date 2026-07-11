using Microsoft.AspNetCore.SignalR;

namespace Servixa.Hubs
{
    public class ChatHub : Hub
    {
        public async Task JoinUserGroup(int userId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, "user-" + userId);
        }
    }
}
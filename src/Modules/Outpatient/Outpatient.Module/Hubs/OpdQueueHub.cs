using HospitalErp.Modules.Outpatient.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace HospitalErp.Modules.Outpatient.Module.Hubs;

[Authorize]
public sealed class OpdQueueHub : Hub
{
    public static string BoardGroup(Guid branchId, Guid departmentId) => $"opd-board:{branchId:N}:{departmentId:N}";

    public async Task JoinDepartmentBoard(Guid branchId, Guid departmentId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, BoardGroup(branchId, departmentId));
    }

    public async Task LeaveDepartmentBoard(Guid branchId, Guid departmentId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, BoardGroup(branchId, departmentId));
    }
}

public interface IOpdQueueBroadcaster
{
    Task BroadcastQueueUpdatedAsync(OpdQueueTokenDto token, CancellationToken ct = default);
    Task BroadcastTokenCalledAsync(OpdQueueTokenDto token, CancellationToken ct = default);
}

public sealed class SignalROpdQueueBroadcaster : IOpdQueueBroadcaster
{
    private readonly IHubContext<OpdQueueHub> _hubContext;

    public SignalROpdQueueBroadcaster(IHubContext<OpdQueueHub> hubContext) => _hubContext = hubContext;

    public Task BroadcastQueueUpdatedAsync(OpdQueueTokenDto token, CancellationToken ct = default)
    {
        var group = OpdQueueHub.BoardGroup(token.BranchId, token.DepartmentId);
        return _hubContext.Clients.Group(group).SendAsync("QueueUpdated", token, ct);
    }

    public Task BroadcastTokenCalledAsync(OpdQueueTokenDto token, CancellationToken ct = default)
    {
        var group = OpdQueueHub.BoardGroup(token.BranchId, token.DepartmentId);
        return _hubContext.Clients.Group(group).SendAsync("TokenCalled", token, ct);
    }
}

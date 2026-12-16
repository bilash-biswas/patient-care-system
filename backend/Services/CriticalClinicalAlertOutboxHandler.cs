using System.Text.Json;
using HospitalErp.Modules.Laboratory.Contracts;
using HospitalErp.Modules.Radiology.Contracts;
using HospitalErp.SharedKernel.Domain;
using Microsoft.AspNetCore.SignalR;
using PatientManagementSystem.Hubs;

namespace PatientManagementSystem.Services;

public sealed class CriticalLabAlertOutboxHandler : IOutboxEventHandler
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };
    private readonly IHubContext<NotificationHub> _hubContext;
    private readonly ILogger<CriticalLabAlertOutboxHandler> _logger;

    public CriticalLabAlertOutboxHandler(IHubContext<NotificationHub> hubContext, ILogger<CriticalLabAlertOutboxHandler> logger)
    {
        _hubContext = hubContext;
        _logger = logger;
    }

    public string EventType => nameof(CriticalLabValueDomainEvent);

    public async Task HandleAsync(string payloadJson, CancellationToken ct = default)
    {
        var evt = JsonSerializer.Deserialize<CriticalLabValueDomainEvent>(payloadJson, JsonOpts);
        if (evt == null) return;

        var alertMsg = $"CRITICAL LAB [{evt.Flag}]: {evt.TestName} ({evt.TestCode}) = {evt.ValueDisplay} for Patient {evt.PatientId:N}";
        _logger.LogWarning("{AlertMessage}", alertMsg);
        await _hubContext.Clients.All.SendAsync("ReceiveBroadcast", alertMsg, ct);
    }
}

public sealed class CriticalRadiologyAlertOutboxHandler : IOutboxEventHandler
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };
    private readonly IHubContext<NotificationHub> _hubContext;
    private readonly ILogger<CriticalRadiologyAlertOutboxHandler> _logger;

    public CriticalRadiologyAlertOutboxHandler(IHubContext<NotificationHub> hubContext, ILogger<CriticalRadiologyAlertOutboxHandler> logger)
    {
        _hubContext = hubContext;
        _logger = logger;
    }

    public string EventType => nameof(CriticalRadiologyFindingDomainEvent);

    public async Task HandleAsync(string payloadJson, CancellationToken ct = default)
    {
        var evt = JsonSerializer.Deserialize<CriticalRadiologyFindingDomainEvent>(payloadJson, JsonOpts);
        if (evt == null) return;

        var alertMsg = $"CRITICAL RADIOLOGY ({evt.OrderNumber}): {evt.ProcedureName} — {evt.Impression}";
        _logger.LogWarning("{AlertMessage}", alertMsg);
        await _hubContext.Clients.All.SendAsync("ReceiveBroadcast", alertMsg, ct);
    }
}

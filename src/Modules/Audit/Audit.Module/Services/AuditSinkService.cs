using HospitalErp.Modules.Audit.Contracts;
using HospitalErp.Modules.Audit.Module.Data;
using HospitalErp.SharedKernel.Domain;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HospitalErp.Modules.Audit.Module.Services;

public sealed class AuditSinkService : IAuditSink, IPhiAccessLogger, IOutboxProcessor
{
    private readonly AuditDbContext _db;
    private readonly IEnumerable<IOutboxEventHandler> _handlers;
    private readonly ILogger<AuditSinkService> _logger;

    public AuditSinkService(
        AuditDbContext db,
        ILogger<AuditSinkService> logger,
        IEnumerable<IOutboxEventHandler>? handlers = null)
    {
        _db = db;
        _logger = logger;
        _handlers = handlers ?? Enumerable.Empty<IOutboxEventHandler>();
    }

    public async Task WriteAuditEntriesAsync(IReadOnlyList<AuditRecordPayload> entries, CancellationToken ct = default)
    {
        if (entries.Count == 0) return;

        var rows = entries.Select(e => new AuditLog
        {
            ActorUserId = e.ActorUserId,
            OrganizationId = e.OrganizationId,
            BranchId = e.BranchId,
            ModuleName = e.ModuleName,
            EntityName = e.EntityName,
            EntityId = e.EntityId,
            Action = e.Action,
            OldValuesJson = e.OldValuesJson,
            NewValuesJson = e.NewValuesJson,
            IpAddress = e.IpAddress,
            CorrelationId = e.CorrelationId,
            OccurredAtUtc = e.OccurredAtUtc
        });

        await _db.AuditLogs.AddRangeAsync(rows, ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task WriteOutboxEventsAsync(IReadOnlyList<OutboxEventPayload> events, CancellationToken ct = default)
    {
        if (events.Count == 0) return;

        var rows = events.Select(e => new OutboxMessage
        {
            EventId = e.EventId,
            EventType = e.EventType,
            PayloadJson = e.PayloadJson,
            OccurredAtUtc = e.OccurredAtUtc
        });

        await _db.OutboxMessages.AddRangeAsync(rows, ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<Guid> LogAccessAsync(PhiAccessLogRequest request, CancellationToken ct = default)
    {
        var entry = new PhiAccessLog
        {
            ActorUserId = request.ActorUserId,
            OrganizationId = request.OrganizationId,
            BranchId = request.BranchId,
            PatientId = request.PatientId,
            ResourceType = request.ResourceType,
            ResourceId = request.ResourceId,
            AccessType = request.AccessType,
            IsBreakGlass = request.IsBreakGlass,
            Reason = request.Reason,
            IpAddress = request.IpAddress,
            CorrelationId = request.CorrelationId ?? Guid.CreateVersion7().ToString("N"),
            AccessedAtUtc = DateTime.UtcNow
        };

        _db.PhiAccessLogs.Add(entry);
        await _db.SaveChangesAsync(ct);

        if (entry.IsBreakGlass)
        {
            _logger.LogWarning(
                "BREAK-GLASS PHI ACCESS invoked by Actor {ActorUserId} for PatientId {PatientId} (Resource: {ResourceType}, AuditId: {AuditId})",
                entry.ActorUserId, entry.PatientId, entry.ResourceType, entry.Id);
        }

        return entry.Id;
    }

    public async Task<int> ProcessPendingBatchAsync(int batchSize = 50, CancellationToken ct = default)
    {
        var pending = await _db.OutboxMessages
            .Where(m => m.ProcessedAtUtc == null && m.RetryCount < 5)
            .OrderBy(m => m.OccurredAtUtc)
            .Take(Math.Clamp(batchSize, 1, 200))
            .ToListAsync(ct);

        if (pending.Count == 0) return 0;

        foreach (var message in pending)
        {
            try
            {
                var matchingHandlers = _handlers
                    .Where(h => string.Equals(h.EventType, message.EventType, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                foreach (var handler in matchingHandlers)
                {
                    await handler.HandleAsync(message.PayloadJson, ct);
                }

                _logger.LogInformation(
                    "Outbox event dispatched: {EventType} ({EventId}) -> {HandlerCount} handler(s)",
                    message.EventType, message.EventId, matchingHandlers.Count);

                message.ProcessedAtUtc = DateTime.UtcNow;
                message.Error = null;
            }
            catch (Exception ex)
            {
                message.RetryCount++;
                message.Error = ex.Message[..Math.Min(ex.Message.Length, 1000)];
                _logger.LogError(ex, "Failed processing outbox message {OutboxId} ({EventType})", message.Id, message.EventType);
            }
        }

        await _db.SaveChangesAsync(ct);
        return pending.Count;
    }
}

public static class AuditModuleRegistration
{
    public static IServiceCollection AddAuditModule(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<AuditDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", AuditDbContext.Schema)));

        services.AddScoped<AuditSinkService>();
        services.AddScoped<IAuditSink>(sp => sp.GetRequiredService<AuditSinkService>());
        services.AddScoped<IPhiAccessLogger>(sp => sp.GetRequiredService<AuditSinkService>());
        services.AddScoped<IOutboxProcessor>(sp => sp.GetRequiredService<AuditSinkService>());
        return services;
    }
}

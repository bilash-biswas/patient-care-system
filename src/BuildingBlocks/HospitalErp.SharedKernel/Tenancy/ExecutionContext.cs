namespace HospitalErp.SharedKernel.Tenancy;

/// <summary>
/// Resolves the current authenticated actor, active organization, and active hospital branch.
/// </summary>
public interface IExecutionContext
{
    Guid? UserId { get; }
    Guid OrganizationId { get; }
    Guid? BranchId { get; }
    string? Role { get; }
    string? IpAddress { get; }
    string CorrelationId { get; }
    bool IsAuthenticated { get; }
    bool BypassBranchFilter { get; }
}

/// <summary>
/// Allows infrastructure/seeders/cross-branch clinical queries to explicitly scope or bypass branch filters.
/// </summary>
public interface IAuditSink
{
    Task WriteAuditEntriesAsync(IReadOnlyList<AuditRecordPayload> entries, CancellationToken ct = default);
    Task WriteOutboxEventsAsync(IReadOnlyList<OutboxEventPayload> events, CancellationToken ct = default);
}

public sealed record AuditRecordPayload(
    Guid? ActorUserId,
    Guid? OrganizationId,
    Guid? BranchId,
    string ModuleName,
    string EntityName,
    string EntityId,
    string Action,
    string? OldValuesJson,
    string? NewValuesJson,
    string? IpAddress,
    string CorrelationId,
    DateTime OccurredAtUtc);

public sealed record OutboxEventPayload(
    Guid EventId,
    string EventType,
    string PayloadJson,
    DateTime OccurredAtUtc);

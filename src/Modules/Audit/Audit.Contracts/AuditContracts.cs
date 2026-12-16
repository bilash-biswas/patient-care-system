namespace HospitalErp.Modules.Audit.Contracts;

public interface IPhiAccessLogger
{
    Task<Guid> LogAccessAsync(PhiAccessLogRequest request, CancellationToken ct = default);
}

public interface IOutboxProcessor
{
    Task<int> ProcessPendingBatchAsync(int batchSize = 50, CancellationToken ct = default);
}

public sealed record PhiAccessLogRequest(
    Guid? ActorUserId,
    Guid OrganizationId,
    Guid? BranchId,
    Guid PatientId,
    string ResourceType,
    string? ResourceId,
    string AccessType, // VIEW, EXPORT, PRINT, BREAK_GLASS
    bool IsBreakGlass = false,
    string? Reason = null,
    string? IpAddress = null,
    string? CorrelationId = null);

public sealed record AuditLogDto(
    Guid Id,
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

public sealed record PhiAccessLogDto(
    Guid Id,
    Guid? ActorUserId,
    Guid OrganizationId,
    Guid? BranchId,
    Guid PatientId,
    string ResourceType,
    string? ResourceId,
    string AccessType,
    bool IsBreakGlass,
    string? Reason,
    string? IpAddress,
    DateTime AccessedAtUtc);

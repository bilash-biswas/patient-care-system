using System.ComponentModel.DataAnnotations;
using HospitalErp.Modules.Audit.Contracts;
using HospitalErp.Modules.Audit.Module.Data;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalErp.Modules.Audit.Module.Controllers;

[ApiController]
[Route("api/v1/audit")]
public sealed class AuditV1Controller : ControllerBase
{
    private readonly AuditDbContext _db;
    private readonly IPhiAccessLogger _phiLogger;
    private readonly IExecutionContext _executionContext;

    public AuditV1Controller(AuditDbContext db, IPhiAccessLogger phiLogger, IExecutionContext executionContext)
    {
        _db = db;
        _phiLogger = phiLogger;
        _executionContext = executionContext;
    }

    [HttpGet("logs")]
    [HasPermission(Permissions.Audit.LogsRead)]
    public async Task<IActionResult> GetAuditLogs(
        [FromQuery] string? module = null,
        [FromQuery] string? entityName = null,
        [FromQuery] string? entityId = null,
        [FromQuery] Guid? actorUserId = null,
        [FromQuery] DateTime? fromUtc = null,
        [FromQuery] DateTime? toUtc = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.AuditLogs.AsNoTracking().AsQueryable();

        if (!_executionContext.BypassBranchFilter && _executionContext.BranchId.HasValue)
            query = query.Where(x => x.BranchId == _executionContext.BranchId.Value);

        if (!string.IsNullOrWhiteSpace(module))
            query = query.Where(x => x.ModuleName == module);

        if (!string.IsNullOrWhiteSpace(entityName))
            query = query.Where(x => x.EntityName == entityName);

        if (!string.IsNullOrWhiteSpace(entityId))
            query = query.Where(x => x.EntityId == entityId);

        if (actorUserId.HasValue)
            query = query.Where(x => x.ActorUserId == actorUserId.Value);

        if (fromUtc.HasValue)
            query = query.Where(x => x.OccurredAtUtc >= DateTime.SpecifyKind(fromUtc.Value, DateTimeKind.Utc));

        if (toUtc.HasValue)
            query = query.Where(x => x.OccurredAtUtc <= DateTime.SpecifyKind(toUtc.Value, DateTimeKind.Utc));

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.OccurredAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new AuditLogDto(
                x.Id, x.ActorUserId, x.OrganizationId, x.BranchId,
                x.ModuleName, x.EntityName, x.EntityId, x.Action,
                x.OldValuesJson, x.NewValuesJson, x.IpAddress, x.CorrelationId, x.OccurredAtUtc))
            .ToListAsync(ct);

        return Ok(new { success = true, data = new PagedResult<AuditLogDto>(items, page, pageSize, total) });
    }

    [HttpGet("phi-access")]
    [HasPermission(Permissions.Audit.PhiAccessRead)]
    public async Task<IActionResult> GetPhiAccessLogs(
        [FromQuery] Guid? patientId = null,
        [FromQuery] bool? isBreakGlass = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.PhiAccessLogs.AsNoTracking().AsQueryable();

        if (patientId.HasValue)
            query = query.Where(x => x.PatientId == patientId.Value);

        if (isBreakGlass.HasValue)
            query = query.Where(x => x.IsBreakGlass == isBreakGlass.Value);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.AccessedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new PhiAccessLogDto(
                x.Id, x.ActorUserId, x.OrganizationId, x.BranchId, x.PatientId,
                x.ResourceType, x.ResourceId, x.AccessType, x.IsBreakGlass, x.Reason, x.IpAddress, x.AccessedAtUtc))
            .ToListAsync(ct);

        return Ok(new { success = true, data = new PagedResult<PhiAccessLogDto>(items, page, pageSize, total) });
    }

    [HttpPost("break-glass")]
    [HasPermission(Permissions.Audit.BreakGlassInvoke)]
    public async Task<IActionResult> InvokeBreakGlass([FromBody] BreakGlassRequestDto dto, CancellationToken ct = default)
    {
        var auditId = await _phiLogger.LogAccessAsync(new PhiAccessLogRequest(
            ActorUserId: _executionContext.UserId,
            OrganizationId: _executionContext.OrganizationId,
            BranchId: _executionContext.BranchId,
            PatientId: dto.PatientId,
            ResourceType: dto.ResourceType.Trim(),
            ResourceId: dto.ResourceId,
            AccessType: "BREAK_GLASS",
            IsBreakGlass: true,
            Reason: dto.Reason.Trim(),
            IpAddress: _executionContext.IpAddress,
            CorrelationId: _executionContext.CorrelationId), ct);

        return Ok(new { success = true, data = new { auditId, recordedAtUtc = DateTime.UtcNow } });
    }
}

public sealed class BreakGlassRequestDto
{
    [Required]
    public Guid PatientId { get; set; }

    [Required]
    [MaxLength(80)]
    public string ResourceType { get; set; } = "PatientChart";

    [MaxLength(120)]
    public string? ResourceId { get; set; }

    [Required]
    [StringLength(500, MinimumLength = 10)]
    public string Reason { get; set; } = string.Empty;
}

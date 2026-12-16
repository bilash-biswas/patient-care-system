using System.ComponentModel.DataAnnotations;
using HospitalErp.Modules.Audit.Contracts;
using HospitalErp.Modules.Emergency.Module.Data;
using HospitalErp.Modules.Emergency.Module.Services;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalErp.Modules.Emergency.Module.Controllers;

[ApiController]
[Route("api/v1/er")]
public sealed class ErV1Controller : ControllerBase
{
    private readonly ErModuleDbContext _db;
    private readonly ErWorkflowService _workflow;
    private readonly IBranchQueryApi _branchQueryApi;
    private readonly IPhiAccessLogger _phiLogger;
    private readonly IExecutionContext _executionContext;

    public ErV1Controller(
        ErModuleDbContext db,
        ErWorkflowService workflow,
        IBranchQueryApi branchQueryApi,
        IPhiAccessLogger phiLogger,
        IExecutionContext executionContext)
    {
        _db = db;
        _workflow = workflow;
        _branchQueryApi = branchQueryApi;
        _phiLogger = phiLogger;
        _executionContext = executionContext;
    }

    [HttpGet("board")]
    [HasPermission(Permissions.Emergency.VisitRead)]
    public async Task<IActionResult> GetTrackingBoard(CancellationToken ct = default)
    {
        var board = await _workflow.GetTrackingBoardAsync(_executionContext.BranchId, ct);
        return Ok(new { success = true, data = board });
    }

    [HttpPost("visits")]
    [HasPermission(Permissions.Emergency.VisitRegister)]
    public async Task<IActionResult> RegisterArrival([FromBody] RegisterErArrivalRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var res = await _workflow.RegisterArrivalAsync(new RegisterErArrivalCommand(
            _executionContext.OrganizationId, branchId, dto.PatientId, dto.TemporaryAlias,
            dto.EncounterId, dto.DepartmentId, dto.ArrivalMode, dto.ChiefComplaint, dto.AssignedBay), ct);

        if (res.IsFailure)
            return BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });

        return CreatedAtAction(nameof(GetVisitById), new { id = res.Value!.Id }, new { success = true, data = res.Value });
    }

    [HttpGet("visits/{id:guid}")]
    [HasPermission(Permissions.Emergency.VisitRead)]
    public async Task<IActionResult> GetVisitById(Guid id, CancellationToken ct = default)
    {
        var visit = await _db.ErVisits.AsNoTracking()
            .Include(v => v.TriageAssessments)
            .FirstOrDefaultAsync(v => v.Id == id, ct);

        if (visit == null) return NotFound(new { success = false, message = "ER visit not found." });

        if (visit.PatientId.HasValue)
        {
            await _phiLogger.LogAccessAsync(new PhiAccessLogRequest(
                ActorUserId: _executionContext.UserId,
                OrganizationId: _executionContext.OrganizationId,
                BranchId: visit.BranchId,
                PatientId: visit.PatientId.Value,
                ResourceType: "ErVisit",
                ResourceId: visit.Id.ToString(),
                AccessType: "VIEW",
                IpAddress: _executionContext.IpAddress,
                CorrelationId: _executionContext.CorrelationId), ct);
        }

        return Ok(new { success = true, data = ErWorkflowService.MapVisit(visit) });
    }

    [HttpPatch("visits/{id:guid}/identify")]
    [HasPermission(Permissions.Emergency.VisitRegister)]
    public async Task<IActionResult> LinkIdentifiedPatient(Guid id, [FromBody] IdentifyErPatientRequest dto, CancellationToken ct = default)
    {
        var res = await _workflow.LinkIdentifiedPatientAsync(id, dto.PatientId, ct: ct);
        if (res.IsFailure)
            return BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }

    [HttpPost("visits/{id:guid}/triage")]
    [HasPermission(Permissions.Emergency.TriageAssign)]
    public async Task<IActionResult> RecordTriage(Guid id, [FromBody] RecordErTriageRequest dto, CancellationToken ct = default)
    {
        var res = await _workflow.RecordTriageAsync(new RecordErTriageCommand(
            id, dto.EsiLevel, dto.ChiefComplaint, dto.AssignedBay, dto.AttendingDoctorId,
            dto.AirwayStatus, dto.BreathingStatus, dto.CirculationStatus, dto.GcsScore,
            dto.TempC, dto.HeartRateBpm, dto.BpSystolic, dto.BpDiastolic, dto.Spo2Pct,
            dto.PainScore, _executionContext.UserId), ct);

        if (res.IsFailure)
            return BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }

    [HttpPost("visits/{id:guid}/disposition")]
    [HasPermission(Permissions.Emergency.DispositionExecute)]
    public async Task<IActionResult> ExecuteDisposition(Guid id, [FromBody] ExecuteErDispositionRequest dto, CancellationToken ct = default)
    {
        var res = await _workflow.ExecuteDispositionAsync(new ExecuteErDispositionCommand(
            id, dto.Disposition, dto.TargetBedId, dto.AdmittingDoctorId, dto.AdmittingDiagnosis, _executionContext.UserId), ct);

        if (res.IsFailure)
            return res.Error?.Code is "bed_unavailable" or "already_completed"
                ? Conflict(new { success = false, code = res.Error.Code, message = res.Error.Message })
                : BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }
}

public sealed record RegisterErArrivalRequest(
    Guid? BranchId,
    Guid? PatientId,
    [MaxLength(100)] string? TemporaryAlias,
    Guid? EncounterId,
    Guid? DepartmentId,
    string ArrivalMode = "WALK_IN",
    [Required, MaxLength(500)] string ChiefComplaint = "",
    [MaxLength(40)] string? AssignedBay = null);

public sealed record IdentifyErPatientRequest([Required] Guid PatientId);

public sealed record RecordErTriageRequest(
    [Range(1, 5)] int EsiLevel,
    [MaxLength(500)] string? ChiefComplaint = null,
    [MaxLength(40)] string? AssignedBay = null,
    Guid? AttendingDoctorId = null,
    [MaxLength(100)] string? AirwayStatus = null,
    [MaxLength(100)] string? BreathingStatus = null,
    [MaxLength(100)] string? CirculationStatus = null,
    [Range(3, 15)] int? GcsScore = null,
    decimal? TempC = null,
    int? HeartRateBpm = null,
    int? BpSystolic = null,
    int? BpDiastolic = null,
    decimal? Spo2Pct = null,
    [Range(0, 10)] int? PainScore = null);

public sealed record ExecuteErDispositionRequest(
    [Required] string Disposition,
    Guid? TargetBedId = null,
    Guid? AdmittingDoctorId = null,
    [MaxLength(500)] string? AdmittingDiagnosis = null);

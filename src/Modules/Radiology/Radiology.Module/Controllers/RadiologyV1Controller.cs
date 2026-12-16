using System.ComponentModel.DataAnnotations;
using HospitalErp.Infrastructure.Documents;
using HospitalErp.Modules.Audit.Contracts;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Modules.Radiology.Contracts;
using HospitalErp.Modules.Radiology.Module.Data;
using HospitalErp.Modules.Radiology.Module.Domain;
using HospitalErp.Modules.Radiology.Module.Services;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalErp.Modules.Radiology.Module.Controllers;

[ApiController]
[Route("api/v1/radiology")]
public sealed class RadiologyV1Controller : ControllerBase
{
    private readonly RadiologyModuleDbContext _db;
    private readonly RadiologyWorkflowService _workflow;
    private readonly IBranchQueryApi _branchQueryApi;
    private readonly IPatientQueryApi _patientQueryApi;
    private readonly IPhiAccessLogger _phiLogger;
    private readonly IErpPdfGenerator _pdfGenerator;
    private readonly IExecutionContext _executionContext;

    public RadiologyV1Controller(
        RadiologyModuleDbContext db,
        RadiologyWorkflowService workflow,
        IBranchQueryApi branchQueryApi,
        IPatientQueryApi patientQueryApi,
        IPhiAccessLogger phiLogger,
        IErpPdfGenerator pdfGenerator,
        IExecutionContext executionContext)
    {
        _db = db;
        _workflow = workflow;
        _branchQueryApi = branchQueryApi;
        _patientQueryApi = patientQueryApi;
        _phiLogger = phiLogger;
        _pdfGenerator = pdfGenerator;
        _executionContext = executionContext;
    }

    [HttpGet("catalog")]
    [HasPermission(Permissions.Radiology.OrderRead)]
    public async Task<IActionResult> GetCatalog([FromQuery] string? modality = null, CancellationToken ct = default)
    {
        var query = _db.Procedures.AsNoTracking()
            .Where(p => p.OrganizationId == _executionContext.OrganizationId && p.IsActive);

        if (!string.IsNullOrWhiteSpace(modality))
            query = query.Where(p => p.Modality == modality.Trim().ToUpperInvariant());

        var rows = await query.OrderBy(p => p.Modality).ThenBy(p => p.ProcedureCode).ToListAsync(ct);
        return Ok(new { success = true, data = rows.Select(RadiologyWorkflowService.MapProcedure).ToList() });
    }

    [HttpPost("catalog")]
    [HasPermission(Permissions.Radiology.CatalogManage)]
    public async Task<IActionResult> UpsertProcedure([FromBody] UpsertRadiologyProcedureRequest dto, CancellationToken ct = default)
    {
        var code = dto.ProcedureCode.Trim().ToUpperInvariant();
        var proc = await _db.Procedures.FirstOrDefaultAsync(
            p => p.OrganizationId == _executionContext.OrganizationId && p.ProcedureCode == code, ct);

        if (proc == null)
        {
            proc = new RadiologyProcedure
            {
                OrganizationId = _executionContext.OrganizationId,
                ProcedureCode = code,
                Name = dto.Name.Trim(),
                Modality = dto.Modality.Trim().ToUpperInvariant(),
                BodyPart = dto.BodyPart.Trim().ToUpperInvariant(),
                CptCode = dto.CptCode?.Trim(),
                DefaultPrice = dto.DefaultPrice,
                TurnaroundHours = Math.Max(1, dto.TurnaroundHours),
                IsActive = true
            };
            _db.Procedures.Add(proc);
        }
        else
        {
            proc.Name = dto.Name.Trim();
            proc.Modality = dto.Modality.Trim().ToUpperInvariant();
            proc.BodyPart = dto.BodyPart.Trim().ToUpperInvariant();
            proc.CptCode = dto.CptCode?.Trim();
            proc.DefaultPrice = dto.DefaultPrice;
            proc.TurnaroundHours = Math.Max(1, dto.TurnaroundHours);
            proc.IsActive = true;
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true, data = RadiologyWorkflowService.MapProcedure(proc) });
    }

    [HttpGet("orders")]
    [HasPermission(Permissions.Radiology.OrderRead)]
    public async Task<IActionResult> GetOrders(
        [FromQuery] Guid? patientId = null,
        [FromQuery] string? status = null,
        [FromQuery] string? modality = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Orders.AsNoTracking()
            .Include(o => o.Study)
            .Include(o => o.Reports)
            .AsQueryable();

        if (patientId.HasValue) query = query.Where(o => o.PatientId == patientId.Value);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(o => o.Status == status.Trim().ToUpperInvariant());
        if (!string.IsNullOrWhiteSpace(modality)) query = query.Where(o => o.Modality == modality.Trim().ToUpperInvariant());

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(o => o.OrderedAtUtc)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return Ok(new
        {
            success = true,
            data = new PagedResult<RadiologyOrderDto>(rows.Select(RadiologyWorkflowService.MapOrder).ToList(), page, pageSize, total)
        });
    }

    [HttpPost("orders")]
    [HasPermission(Permissions.Clinical.OrderCreate)]
    public async Task<IActionResult> CreateOrder([FromBody] CreateRadiologyOrderRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var doctorId = dto.OrderingDoctorId ?? _executionContext.UserId ?? Guid.Empty;

        var res = await _workflow.CreateOrderAsync(new CreateRadiologyOrderCommand(
            _executionContext.OrganizationId, branchId, dto.PatientId, dto.EncounterId,
            doctorId, dto.DepartmentId, dto.ProcedureId, dto.Priority, dto.ClinicalIndication, dto.ScheduledAtUtc), ct);

        if (res.IsFailure)
            return BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });

        return CreatedAtAction(nameof(GetOrderById), new { id = res.Value!.Id }, new { success = true, data = res.Value });
    }

    [HttpGet("orders/{id:guid}")]
    [HasPermission(Permissions.Radiology.OrderRead)]
    public async Task<IActionResult> GetOrderById(Guid id, CancellationToken ct = default)
    {
        var order = await _db.Orders.AsNoTracking()
            .Include(o => o.Study)
            .Include(o => o.Reports)
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        if (order == null) return NotFound(new { success = false, message = "Radiology order not found." });

        await _phiLogger.LogAccessAsync(new PhiAccessLogRequest(
            ActorUserId: _executionContext.UserId,
            OrganizationId: _executionContext.OrganizationId,
            BranchId: order.BranchId,
            PatientId: order.PatientId,
            ResourceType: "RadiologyOrder",
            ResourceId: order.Id.ToString(),
            AccessType: "VIEW",
            IpAddress: _executionContext.IpAddress,
            CorrelationId: _executionContext.CorrelationId), ct);

        return Ok(new { success = true, data = RadiologyWorkflowService.MapOrder(order) });
    }

    [HttpPost("orders/{id:guid}/study")]
    [HasPermission(Permissions.Radiology.StudyAcquire)]
    public async Task<IActionResult> AttachDicomStudy(Guid id, [FromBody] AttachDicomStudyRequest dto, CancellationToken ct = default)
    {
        var res = await _workflow.AttachDicomStudyAsync(new AttachDicomStudyCommand(
            id, dto.StudyInstanceUid, dto.OrthancStudyId, dto.Modality,
            dto.SeriesCount, dto.InstanceCount, _executionContext.UserId), ct);

        if (res.IsFailure)
            return BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }

    [HttpPut("orders/{id:guid}/report")]
    [HasPermission(Permissions.Radiology.ReportDraft)]
    public async Task<IActionResult> SaveDraftReport(Guid id, [FromBody] SaveRadiologyReportRequest dto, CancellationToken ct = default)
    {
        var radiologistId = _executionContext.UserId ?? Guid.Empty;
        var res = await _workflow.SaveDraftReportAsync(id, dto.Findings, dto.Impression, dto.IsCriticalFinding, radiologistId, ct);
        if (res.IsFailure)
            return res.Error?.Code == "report_finalized"
                ? Conflict(new { success = false, code = res.Error.Code, message = res.Error.Message })
                : NotFound(new { success = false, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }

    [HttpPost("orders/{id:guid}/report/finalize")]
    [HasPermission(Permissions.Radiology.ReportFinalize)]
    public async Task<IActionResult> FinalizeReport(Guid id, CancellationToken ct = default)
    {
        var radiologistId = _executionContext.UserId ?? Guid.Empty;
        var res = await _workflow.FinalizeReportAsync(id, radiologistId, ct);
        if (res.IsFailure)
            return res.Error?.Code == "already_finalized"
                ? Conflict(new { success = false, code = res.Error.Code, message = res.Error.Message })
                : BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }

    [HttpPost("orders/{id:guid}/report/addendum")]
    [HasPermission(Permissions.Radiology.ReportFinalize)]
    public async Task<IActionResult> AddReportAddendum(Guid id, [FromBody] AddRadiologyAddendumRequest dto, CancellationToken ct = default)
    {
        var radiologistId = _executionContext.UserId ?? Guid.Empty;
        var res = await _workflow.AddReportAddendumAsync(
            id, dto.Findings, dto.Impression, dto.IsCriticalFinding, dto.AddendumReason, radiologistId, ct);

        if (res.IsFailure)
            return BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }

    [HttpGet("orders/{id:guid}/report.pdf")]
    [HasPermission(Permissions.Radiology.ReportRead)]
    public async Task<IActionResult> DownloadRadiologyReportPdf(Guid id, CancellationToken ct = default)
    {
        var order = await _db.Orders.AsNoTracking()
            .Include(o => o.Study)
            .Include(o => o.Reports)
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        if (order == null) return NotFound(new { success = false, message = "Radiology order not found." });
        var report = order.Reports.FirstOrDefault(r => r.IsCurrent);
        if (report == null) return BadRequest(new { success = false, message = "No radiology report available yet." });

        var patient = await _patientQueryApi.GetByIdAsync(order.PatientId, ct);
        var branch = await _branchQueryApi.GetBranchByIdAsync(order.BranchId, ct);

        await _phiLogger.LogAccessAsync(new PhiAccessLogRequest(
            ActorUserId: _executionContext.UserId,
            OrganizationId: _executionContext.OrganizationId,
            BranchId: order.BranchId,
            PatientId: order.PatientId,
            ResourceType: "RadiologyReport",
            ResourceId: order.Id.ToString(),
            AccessType: "PRINT",
            IpAddress: _executionContext.IpAddress,
            CorrelationId: _executionContext.CorrelationId), ct);

        var pdfBytes = _pdfGenerator.RenderRadiologyReportPdf(new RadiologyReportPdfModel(
            HospitalName: "PatientCare Hospital Group",
            BranchName: branch?.Name ?? "Main Hospital",
            OrderNumber: order.OrderNumber,
            AccessionNumber: order.AccessionNumber,
            StudyInstanceUid: order.Study?.StudyInstanceUid,
            Modality: order.Modality,
            ProcedureName: order.ProcedureName,
            PatientName: patient != null ? $"{patient.FirstName} {patient.LastName}" : "Patient",
            PatientMrn: patient?.Mrn ?? "-",
            OrderedAtUtc: order.OrderedAtUtc,
            FinalizedAtUtc: report.FinalizedAtUtc,
            ClinicalIndication: order.ClinicalIndication,
            Findings: report.Findings,
            Impression: report.Impression,
            IsCriticalFinding: report.IsCriticalFinding,
            RadiologistLabel: $"Radiologist {(report.FinalizedByRadiologistId ?? report.AuthorRadiologistId).ToString()[..8]}"));

        return File(pdfBytes, "application/pdf", $"{order.OrderNumber}-radiology-report.pdf");
    }
}

public sealed record UpsertRadiologyProcedureRequest(
    [Required, MaxLength(40)] string ProcedureCode,
    [Required, MaxLength(200)] string Name,
    string Modality = "DX",
    [Required, MaxLength(80)] string BodyPart = "CHEST",
    [MaxLength(20)] string? CptCode = null,
    [Range(0, 1000000)] decimal DefaultPrice = 65m,
    int TurnaroundHours = 6);

public sealed record CreateRadiologyOrderRequest(
    Guid? BranchId,
    [Required] Guid PatientId,
    Guid? EncounterId,
    Guid? OrderingDoctorId,
    Guid? DepartmentId,
    [Required] Guid ProcedureId,
    string Priority = "ROUTINE",
    [MaxLength(500)] string? ClinicalIndication = null,
    DateTime? ScheduledAtUtc = null);

public sealed record AttachDicomStudyRequest(
    [Required, MaxLength(128)] string StudyInstanceUid,
    [MaxLength(128)] string? OrthancStudyId = null,
    string? Modality = null,
    int SeriesCount = 1,
    int InstanceCount = 1);

public sealed record SaveRadiologyReportRequest(
    [Required, MinLength(3)] string Findings,
    [Required, MinLength(3)] string Impression,
    bool IsCriticalFinding = false);

public sealed record AddRadiologyAddendumRequest(
    [Required, MinLength(3)] string Findings,
    [Required, MinLength(3)] string Impression,
    bool IsCriticalFinding,
    [Required, MinLength(3), MaxLength(500)] string AddendumReason);

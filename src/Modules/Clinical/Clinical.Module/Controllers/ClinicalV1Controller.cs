using System.ComponentModel.DataAnnotations;
using HospitalErp.Infrastructure.Documents;
using HospitalErp.Modules.Audit.Contracts;
using HospitalErp.Modules.Clinical.Contracts;
using HospitalErp.Modules.Clinical.Module.Data;
using HospitalErp.Modules.Clinical.Module.Services;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalErp.Modules.Clinical.Module.Controllers;

[ApiController]
[Route("api/v1/clinical")]
public sealed class ClinicalV1Controller : ControllerBase
{
    private readonly ClinicalModuleDbContext _db;
    private readonly ClinicalWorkflowService _workflow;
    private readonly IBranchQueryApi _branchQueryApi;
    private readonly IPatientQueryApi _patientQueryApi;
    private readonly IPhiAccessLogger _phiLogger;
    private readonly IErpPdfGenerator _pdfGenerator;
    private readonly IExecutionContext _executionContext;

    public ClinicalV1Controller(
        ClinicalModuleDbContext db,
        ClinicalWorkflowService workflow,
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

    [HttpGet("encounters")]
    [HasPermission(Permissions.Clinical.EncounterRead)]
    public async Task<IActionResult> GetEncounters(
        [FromQuery] Guid? patientId = null,
        [FromQuery] Guid? doctorId = null,
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Encounters.AsNoTracking().AsQueryable();
        if (patientId.HasValue) query = query.Where(e => e.PatientId == patientId.Value);
        if (doctorId.HasValue) query = query.Where(e => e.AttendingDoctorId == doctorId.Value);
        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim().ToUpperInvariant();
            query = query.Where(e => e.Status == st);
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(e => e.StartedAtUtc)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(e => ClinicalWorkflowService.MapSummary(e))
            .ToListAsync(ct);

        return Ok(new { success = true, data = new PagedResult<EncounterSummaryDto>(items, page, pageSize, total) });
    }

    [HttpPost("encounters")]
    [HasPermission(Permissions.Clinical.EncounterWrite)]
    public async Task<IActionResult> OpenEncounter([FromBody] OpenEncounterRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var result = await _workflow.OpenEncounterAsync(new OpenEncounterCommand(
            OrganizationId: _executionContext.OrganizationId,
            BranchId: branchId,
            PatientId: dto.PatientId,
            AppointmentId: dto.AppointmentId,
            AdmissionId: dto.AdmissionId,
            DepartmentId: dto.DepartmentId,
            AttendingDoctorId: dto.AttendingDoctorId,
            EncounterType: dto.EncounterType), ct);

        if (result.IsFailure)
            return BadRequest(new { success = false, code = result.Error?.Code, message = result.Error?.Message });

        return CreatedAtAction(nameof(GetEncounterById), new { id = result.Value!.Id }, new { success = true, data = result.Value });
    }

    [HttpGet("encounters/{id:guid}")]
    [HasPermission(Permissions.Clinical.EncounterRead)]
    public async Task<IActionResult> GetEncounterById(Guid id, CancellationToken ct = default)
    {
        var enc = await _db.Encounters.AsNoTracking()
            .Include(e => e.Vitals)
            .Include(e => e.Notes).ThenInclude(n => n.Addenda)
            .Include(e => e.Diagnoses)
            .Include(e => e.Prescriptions).ThenInclude(p => p.Items)
            .FirstOrDefaultAsync(e => e.Id == id, ct);

        if (enc == null) return NotFound(new { success = false, message = "Encounter not found." });

        await _phiLogger.LogAccessAsync(new PhiAccessLogRequest(
            ActorUserId: _executionContext.UserId,
            OrganizationId: _executionContext.OrganizationId,
            BranchId: enc.BranchId,
            PatientId: enc.PatientId,
            ResourceType: "Encounter",
            ResourceId: enc.Id.ToString(),
            AccessType: "VIEW",
            IpAddress: _executionContext.IpAddress,
            CorrelationId: _executionContext.CorrelationId), ct);

        var codes = enc.Diagnoses.Select(d => d.Icd10Code).Distinct().ToList();
        var icdMap = await _db.Icd10Codes.AsNoTracking()
            .Where(c => codes.Contains(c.Code))
            .ToDictionaryAsync(c => c.Code, c => c.Description, ct);

        var detail = new EncounterDetailDto(
            ClinicalWorkflowService.MapSummary(enc),
            enc.Vitals.OrderByDescending(v => v.RecordedAtUtc).Select(ClinicalWorkflowService.MapVitals).ToList(),
            enc.Notes.OrderByDescending(n => n.CreatedAtUtc).Select(ClinicalWorkflowService.MapNote).ToList(),
            enc.Diagnoses.Select(d => new EncounterDiagnosisDto(
                d.Id, d.EncounterId, d.Icd10Code, icdMap.GetValueOrDefault(d.Icd10Code), d.DiagnosisType, d.ClinicalNotes)).ToList(),
            enc.Prescriptions.OrderByDescending(p => p.IssuedAtUtc).Select(ClinicalWorkflowService.MapPrescription).ToList());

        return Ok(new { success = true, data = detail });
    }

    [HttpPost("encounters/{id:guid}/vitals")]
    [HasPermission(Permissions.Clinical.VitalsWrite)]
    public async Task<IActionResult> RecordVitals(Guid id, [FromBody] RecordVitalsRequest dto, CancellationToken ct = default)
    {
        var branchId = _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var result = await _workflow.RecordVitalsAsync(new RecordVitalsCommand(
            _executionContext.OrganizationId, branchId, id, _executionContext.UserId,
            dto.HeightCm, dto.WeightKg, dto.TempC, dto.HeartRateBpm, dto.RespRate,
            dto.BpSystolic, dto.BpDiastolic, dto.Spo2Pct, dto.PainScore, dto.TriageLevel), ct);

        if (result.IsFailure)
            return NotFound(new { success = false, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpPost("encounters/{id:guid}/notes")]
    [HasPermission(Permissions.Clinical.EncounterWrite)]
    public async Task<IActionResult> CreateNote(Guid id, [FromBody] CreateClinicalNoteRequest dto, CancellationToken ct = default)
    {
        var branchId = _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var authorId = dto.AuthorDoctorId ?? _executionContext.UserId ?? Guid.Empty;
        var result = await _workflow.CreateNoteAsync(
            _executionContext.OrganizationId, branchId, id, authorId,
            dto.NoteType, dto.Subjective, dto.Objective, dto.Assessment, dto.Plan, ct);

        if (result.IsFailure)
            return NotFound(new { success = false, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpPut("notes/{noteId:guid}")]
    [HasPermission(Permissions.Clinical.EncounterWrite)]
    public async Task<IActionResult> UpdateNote(Guid noteId, [FromBody] UpdateClinicalNoteRequest dto, CancellationToken ct = default)
    {
        var result = await _workflow.UpdateNoteAsync(noteId, dto.Subjective, dto.Objective, dto.Assessment, dto.Plan, ct);
        if (result.IsFailure)
            return result.Error?.Code == "note_signed"
                ? Conflict(new { success = false, code = result.Error.Code, message = result.Error.Message })
                : NotFound(new { success = false, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpPost("notes/{noteId:guid}/sign")]
    [HasPermission(Permissions.Clinical.NoteSign)]
    public async Task<IActionResult> SignNote(Guid noteId, [FromBody] SignNoteRequest? dto = null, CancellationToken ct = default)
    {
        var signerId = dto?.StaffId ?? _executionContext.UserId ?? Guid.Empty;
        var result = await _workflow.SignNoteAsync(noteId, signerId, ct);
        if (result.IsFailure)
            return result.Error?.Code == "already_signed"
                ? Conflict(new { success = false, code = result.Error.Code, message = result.Error.Message })
                : NotFound(new { success = false, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpPost("notes/{noteId:guid}/addenda")]
    [HasPermission(Permissions.Clinical.EncounterWrite)]
    public async Task<IActionResult> AddAddendum(Guid noteId, [FromBody] AddAddendumRequest dto, CancellationToken ct = default)
    {
        var authorUserId = _executionContext.UserId ?? Guid.Empty;
        var result = await _workflow.AddAddendumAsync(noteId, authorUserId, dto.AddendumText, ct);
        if (result.IsFailure)
            return NotFound(new { success = false, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpGet("icd10")]
    [HasPermission(Permissions.Clinical.EncounterRead)]
    public async Task<IActionResult> SearchIcd10([FromQuery] string? q = null, CancellationToken ct = default)
    {
        var query = _db.Icd10Codes.AsNoTracking().Where(c => c.IsActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(c =>
                EF.Functions.ILike(c.Code, $"%{term}%") ||
                EF.Functions.ILike(c.Description, $"%{term}%") ||
                EF.Functions.ILike(c.Category, $"%{term}%"));
        }

        var items = await query.OrderBy(c => c.Code).Take(50)
            .Select(c => new Icd10CodeDto(c.Code, c.Description, c.Category))
            .ToListAsync(ct);

        return Ok(new { success = true, data = items });
    }

    [HttpPost("encounters/{id:guid}/diagnoses")]
    [HasPermission(Permissions.Clinical.EncounterWrite)]
    public async Task<IActionResult> AddDiagnosis(Guid id, [FromBody] AddDiagnosisRequest dto, CancellationToken ct = default)
    {
        var result = await _workflow.AddDiagnosisAsync(id, dto.Icd10Code, dto.DiagnosisType, dto.ClinicalNotes, ct);
        if (result.IsFailure)
            return result.Error?.Code == "not_found"
                ? NotFound(new { success = false, message = result.Error.Message })
                : BadRequest(new { success = false, code = result.Error?.Code, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpGet("prescriptions")]
    [HasPermission(Permissions.Clinical.EncounterRead)]
    public async Task<IActionResult> GetPrescriptions(
        [FromQuery] Guid? patientId = null,
        [FromQuery] Guid? encounterId = null,
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Prescriptions.AsNoTracking().Include(p => p.Items).AsQueryable();
        if (patientId.HasValue) query = query.Where(p => p.PatientId == patientId.Value);
        if (encounterId.HasValue) query = query.Where(p => p.EncounterId == encounterId.Value);
        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim().ToUpperInvariant();
            query = query.Where(p => p.Status == st);
        }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(p => p.IssuedAtUtc)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return Ok(new
        {
            success = true,
            data = new PagedResult<ClinicalPrescriptionDto>(rows.Select(ClinicalWorkflowService.MapPrescription).ToList(), page, pageSize, total)
        });
    }

    [HttpPost("prescriptions")]
    [HasPermission(Permissions.Clinical.OrderCreate)]
    public async Task<IActionResult> IssuePrescription([FromBody] IssuePrescriptionRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var doctorId = dto.PrescribingDoctorId ?? _executionContext.UserId ?? Guid.Empty;
        var result = await _workflow.IssuePrescriptionAsync(new IssuePrescriptionCommand(
            _executionContext.OrganizationId, branchId, dto.EncounterId, doctorId, dto.Notes, dto.Items), ct);

        if (result.IsFailure)
            return result.Error?.Code == "not_found"
                ? NotFound(new { success = false, message = result.Error.Message })
                : BadRequest(new { success = false, code = result.Error?.Code, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpGet("prescriptions/{id:guid}/pdf")]
    [HasPermission(Permissions.Clinical.EncounterRead)]
    public async Task<IActionResult> DownloadPrescriptionPdf(Guid id, CancellationToken ct = default)
    {
        var rx = await _db.Prescriptions.AsNoTracking()
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == id, ct);

        if (rx == null) return NotFound(new { success = false, message = "Prescription not found." });

        var patient = await _patientQueryApi.GetByIdAsync(rx.PatientId, ct);
        var branch = await _branchQueryApi.GetBranchByIdAsync(rx.BranchId, ct);

        await _phiLogger.LogAccessAsync(new PhiAccessLogRequest(
            ActorUserId: _executionContext.UserId,
            OrganizationId: _executionContext.OrganizationId,
            BranchId: rx.BranchId,
            PatientId: rx.PatientId,
            ResourceType: "Prescription",
            ResourceId: rx.Id.ToString(),
            AccessType: "PRINT",
            IpAddress: _executionContext.IpAddress,
            CorrelationId: _executionContext.CorrelationId), ct);

        var pdfBytes = _pdfGenerator.RenderPrescriptionPdf(new PrescriptionPdfModel(
            HospitalName: "PatientCare Hospital Group",
            BranchName: branch?.Name ?? "Main Hospital",
            PrescriptionNumber: rx.PrescriptionNumber,
            IssuedAtUtc: rx.IssuedAtUtc,
            PatientName: patient != null ? $"{patient.FirstName} {patient.LastName}" : "Patient",
            PatientMrn: patient?.Mrn ?? "-",
            DoctorName: $"Dr. {rx.PrescribingDoctorId.ToString()[..8]}",
            Items: rx.Items.Select(i => new PrescriptionPdfItem(
                i.MedicationName, i.Dosage, i.Route, i.Frequency, i.DurationDays, i.QuantityPrescribed, i.Instructions)).ToList(),
            ClinicalNotes: rx.Notes));

        return File(pdfBytes, "application/pdf", $"{rx.PrescriptionNumber}.pdf");
    }
}

public sealed record OpenEncounterRequest(
    Guid? BranchId,
    [Required] Guid PatientId,
    Guid? AppointmentId,
    Guid? AdmissionId,
    [Required] Guid DepartmentId,
    [Required] Guid AttendingDoctorId,
    string EncounterType = "OPD");

public sealed record RecordVitalsRequest(
    decimal? HeightCm,
    decimal? WeightKg,
    decimal? TempC,
    int? HeartRateBpm,
    int? RespRate,
    int? BpSystolic,
    int? BpDiastolic,
    decimal? Spo2Pct,
    [Range(0, 10)] int? PainScore,
    [Range(1, 5)] int? TriageLevel);

public sealed record CreateClinicalNoteRequest(
    Guid? AuthorDoctorId,
    string NoteType = "SOAP",
    string? Subjective = null,
    string? Objective = null,
    string? Assessment = null,
    string? Plan = null);

public sealed record UpdateClinicalNoteRequest(
    string? Subjective,
    string? Objective,
    string? Assessment,
    string? Plan);

public sealed record SignNoteRequest(Guid? StaffId);

public sealed record AddAddendumRequest([Required, MinLength(2)] string AddendumText);

public sealed record AddDiagnosisRequest(
    [Required, MaxLength(16)] string Icd10Code,
    string DiagnosisType = "PRIMARY",
    [MaxLength(500)] string? ClinicalNotes = null);

public sealed record IssuePrescriptionRequest(
    Guid? BranchId,
    [Required] Guid EncounterId,
    Guid? PrescribingDoctorId,
    [MaxLength(1000)] string? Notes,
    [Required, MinLength(1)] List<CreatePrescriptionItemInput> Items);

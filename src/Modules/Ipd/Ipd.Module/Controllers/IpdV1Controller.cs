using System.ComponentModel.DataAnnotations;
using HospitalErp.Infrastructure.Documents;
using HospitalErp.Modules.Audit.Contracts;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Modules.Ipd.Contracts;
using HospitalErp.Modules.Ipd.Module.Data;
using HospitalErp.Modules.Ipd.Module.Domain;
using HospitalErp.Modules.Ipd.Module.Services;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalErp.Modules.Ipd.Module.Controllers;

[ApiController]
[Route("api/v1/ipd")]
public sealed class IpdV1Controller : ControllerBase
{
    private readonly IpdModuleDbContext _db;
    private readonly IpdWorkflowService _workflow;
    private readonly IBranchQueryApi _branchQueryApi;
    private readonly IPatientQueryApi _patientQueryApi;
    private readonly IPhiAccessLogger _phiLogger;
    private readonly IErpPdfGenerator _pdfGenerator;
    private readonly IExecutionContext _executionContext;

    public IpdV1Controller(
        IpdModuleDbContext db,
        IpdWorkflowService workflow,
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

    [HttpGet("wards")]
    [HasPermission(Permissions.Ipd.WardRead)]
    public async Task<IActionResult> GetWards(CancellationToken ct = default)
    {
        var wards = await _db.Wards.AsNoTracking()
            .Include(w => w.Beds)
            .Where(w => w.IsActive)
            .OrderBy(w => w.Code)
            .ToListAsync(ct);

        return Ok(new { success = true, data = wards.Select(IpdWorkflowService.MapWard).ToList() });
    }

    [HttpPost("wards")]
    [HasPermission(Permissions.Ipd.WardManage)]
    public async Task<IActionResult> CreateWard([FromBody] CreateWardRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var code = dto.Code.Trim().ToUpperInvariant();
        if (await _db.Wards.AnyAsync(w => w.BranchId == branchId && w.Code == code, ct))
            return Conflict(new { success = false, message = $"Ward code '{code}' already exists on this branch." });

        var ward = new Ward
        {
            OrganizationId = _executionContext.OrganizationId,
            BranchId = branchId,
            Code = code,
            Name = dto.Name.Trim(),
            WardType = dto.WardType.Trim().ToUpperInvariant(),
            FloorLabel = dto.FloorLabel?.Trim(),
            DefaultDailyRate = dto.DefaultDailyRate,
            ChargeMasterCode = dto.ChargeMasterCode?.Trim(),
            IsActive = true
        };
        _db.Wards.Add(ward);
        await _db.SaveChangesAsync(ct);

        return Ok(new { success = true, data = IpdWorkflowService.MapWard(ward) });
    }

    [HttpPost("wards/{wardId:guid}/beds")]
    [HasPermission(Permissions.Ipd.WardManage)]
    public async Task<IActionResult> AddBed(Guid wardId, [FromBody] CreateBedRequest dto, CancellationToken ct = default)
    {
        var ward = await _db.Wards.FirstOrDefaultAsync(w => w.Id == wardId, ct);
        if (ward == null) return NotFound(new { success = false, message = "Ward not found." });

        var bedNo = dto.BedNumber.Trim().ToUpperInvariant();
        if (await _db.Beds.AnyAsync(b => b.WardId == wardId && b.BedNumber == bedNo, ct))
            return Conflict(new { success = false, message = $"Bed '{bedNo}' already exists in ward '{ward.Code}'." });

        var bed = new Bed
        {
            OrganizationId = ward.OrganizationId,
            BranchId = ward.BranchId,
            WardId = ward.Id,
            BedNumber = bedNo,
            BedType = dto.BedType.Trim().ToUpperInvariant(),
            DailyRateOverride = dto.DailyRateOverride,
            Status = "AVAILABLE"
        };
        _db.Beds.Add(bed);
        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true, data = IpdWorkflowService.MapBed(bed, ward) });
    }

    [HttpPatch("beds/{bedId:guid}/status")]
    [HasPermission(Permissions.Ipd.BedTransfer)]
    public async Task<IActionResult> UpdateBedStatus(Guid bedId, [FromBody] UpdateBedStatusRequest dto, CancellationToken ct = default)
    {
        var res = await _workflow.UpdateBedStatusAsync(bedId, dto.Status, ct);
        if (res.IsFailure)
            return res.Error?.Code == "not_found"
                ? NotFound(new { success = false, message = res.Error.Message })
                : Conflict(new { success = false, code = res.Error?.Code, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }

    [HttpGet("census")]
    [HasPermission(Permissions.Ipd.WardRead)]
    public async Task<IActionResult> GetCensus(CancellationToken ct = default)
    {
        var census = await _workflow.GetCensusAsync(_executionContext.BranchId, ct);
        return Ok(new { success = true, data = census });
    }

    [HttpGet("admissions")]
    [HasPermission(Permissions.Ipd.AdmissionRead)]
    public async Task<IActionResult> GetAdmissions(
        [FromQuery] string? status = null,
        [FromQuery] Guid? patientId = null,
        [FromQuery] Guid? wardId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Admissions.AsNoTracking()
            .Include(a => a.CurrentWard)
            .Include(a => a.CurrentBed)
            .Include(a => a.DischargeSummary)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(a => a.Status == status.Trim().ToUpperInvariant());
        if (patientId.HasValue) query = query.Where(a => a.PatientId == patientId.Value);
        if (wardId.HasValue) query = query.Where(a => a.CurrentWardId == wardId.Value);

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(a => a.AdmittedAtUtc)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return Ok(new
        {
            success = true,
            data = new PagedResult<AdmissionDto>(rows.Select(IpdWorkflowService.MapAdmission).ToList(), page, pageSize, total)
        });
    }

    [HttpPost("admissions")]
    [HasPermission(Permissions.Ipd.AdmissionCreate)]
    public async Task<IActionResult> AdmitPatient([FromBody] CreateAdmissionRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var result = await _workflow.AdmitPatientAsync(new AdmitPatientCommand(
            _executionContext.OrganizationId, branchId, dto.PatientId, dto.BedId,
            dto.AdmittingDoctorId, dto.AttendingDoctorId, dto.EncounterId, dto.ErVisitId,
            dto.DepartmentId, dto.AdmissionType, dto.AdmittingDiagnosis, _executionContext.UserId), ct);

        if (result.IsFailure)
            return result.Error?.Code is "bed_unavailable" or "patient_already_admitted"
                ? Conflict(new { success = false, code = result.Error.Code, message = result.Error.Message })
                : BadRequest(new { success = false, code = result.Error?.Code, message = result.Error?.Message });

        return CreatedAtAction(nameof(GetAdmissionById), new { id = result.Value!.Id }, new { success = true, data = result.Value });
    }

    [HttpGet("admissions/{id:guid}")]
    [HasPermission(Permissions.Ipd.AdmissionRead)]
    public async Task<IActionResult> GetAdmissionById(Guid id, CancellationToken ct = default)
    {
        var adm = await _workflow.GetAdmissionByIdAsync(id, ct);
        if (adm == null) return NotFound(new { success = false, message = "Admission not found." });

        await _phiLogger.LogAccessAsync(new PhiAccessLogRequest(
            ActorUserId: _executionContext.UserId,
            OrganizationId: _executionContext.OrganizationId,
            BranchId: adm.BranchId,
            PatientId: adm.PatientId,
            ResourceType: "Admission",
            ResourceId: adm.Id.ToString(),
            AccessType: "VIEW",
            IpAddress: _executionContext.IpAddress,
            CorrelationId: _executionContext.CorrelationId), ct);

        return Ok(new { success = true, data = adm });
    }

    [HttpPost("admissions/{id:guid}/transfer")]
    [HasPermission(Permissions.Ipd.BedTransfer)]
    public async Task<IActionResult> TransferBed(Guid id, [FromBody] TransferBedRequest dto, CancellationToken ct = default)
    {
        var res = await _workflow.TransferBedAsync(id, dto.TargetBedId, dto.Reason, _executionContext.UserId, ct);
        if (res.IsFailure)
            return res.Error?.Code == "bed_unavailable"
                ? Conflict(new { success = false, code = res.Error.Code, message = res.Error.Message })
                : BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }

    [HttpPost("admissions/{id:guid}/mar")]
    [HasPermission(Permissions.Ipd.MarAdminister)]
    public async Task<IActionResult> RecordMar(Guid id, [FromBody] RecordMarRequest dto, CancellationToken ct = default)
    {
        var branchId = _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var res = await _workflow.RecordMarAsync(new RecordMarCommand(
            _executionContext.OrganizationId, branchId, id, dto.PrescriptionId,
            dto.MedicationName, dto.Dosage, dto.Route, dto.ScheduledTimeUtc ?? DateTime.UtcNow,
            dto.Status, _executionContext.UserId, dto.ClinicalNotes), ct);

        if (res.IsFailure)
            return BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }

    [HttpPost("admissions/{id:guid}/nursing-notes")]
    [HasPermission(Permissions.Ipd.NursingNoteWrite)]
    public async Task<IActionResult> AddNursingNote(Guid id, [FromBody] CreateNursingNoteRequest dto, CancellationToken ct = default)
    {
        var nurseId = _executionContext.UserId ?? Guid.Empty;
        var res = await _workflow.AddNursingNoteAsync(id, nurseId, dto.Shift, dto.Category, dto.NoteText, ct);
        if (res.IsFailure)
            return NotFound(new { success = false, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }

    [HttpPost("admissions/{id:guid}/discharge")]
    [HasPermission(Permissions.Ipd.DischargeExecute)]
    public async Task<IActionResult> DischargePatient(Guid id, [FromBody] DischargePatientRequest dto, CancellationToken ct = default)
    {
        var doctorId = dto.SignedByDoctorId ?? _executionContext.UserId ?? Guid.Empty;
        var res = await _workflow.DischargePatientAsync(new DischargePatientCommand(
            id, doctorId, dto.Disposition, dto.FinalDiagnosis, dto.HospitalCourseSummary,
            dto.DischargeMedications, dto.FollowUpInstructions), ct);

        if (res.IsFailure)
            return res.Error?.Code == "already_discharged"
                ? Conflict(new { success = false, code = res.Error.Code, message = res.Error.Message })
                : NotFound(new { success = false, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }

    [HttpGet("admissions/{id:guid}/discharge-summary.pdf")]
    [HasPermission(Permissions.Ipd.AdmissionRead)]
    public async Task<IActionResult> DownloadDischargeSummaryPdf(Guid id, CancellationToken ct = default)
    {
        var adm = await _workflow.GetAdmissionByIdAsync(id, ct);
        if (adm == null) return NotFound(new { success = false, message = "Admission not found." });
        if (adm.DischargeSummary == null)
            return BadRequest(new { success = false, message = "Patient has not been discharged yet." });

        var patient = await _patientQueryApi.GetByIdAsync(adm.PatientId, ct);
        var branch = await _branchQueryApi.GetBranchByIdAsync(adm.BranchId, ct);

        await _phiLogger.LogAccessAsync(new PhiAccessLogRequest(
            ActorUserId: _executionContext.UserId,
            OrganizationId: _executionContext.OrganizationId,
            BranchId: adm.BranchId,
            PatientId: adm.PatientId,
            ResourceType: "DischargeSummary",
            ResourceId: adm.Id.ToString(),
            AccessType: "PRINT",
            IpAddress: _executionContext.IpAddress,
            CorrelationId: _executionContext.CorrelationId), ct);

        var pdfBytes = _pdfGenerator.RenderDischargeSummaryPdf(new DischargeSummaryPdfModel(
            HospitalName: "PatientCare Hospital Group",
            BranchName: branch?.Name ?? "Main Hospital",
            AdmissionNumber: adm.AdmissionNumber,
            PatientName: patient != null ? $"{patient.FirstName} {patient.LastName}" : "Patient",
            PatientMrn: patient?.Mrn ?? "-",
            AttendingDoctor: $"Dr. {adm.AttendingDoctorId.ToString()[..8]}",
            WardAndBed: $"{adm.CurrentWardName ?? "Ward"} / {adm.CurrentBedNumber ?? "-"}",
            AdmittedAtUtc: adm.AdmittedAtUtc,
            DischargedAtUtc: adm.DischargedAtUtc ?? adm.DischargeSummary.SignedAtUtc,
            DischargeDisposition: adm.DischargeSummary.Disposition,
            FinalDiagnosis: adm.DischargeSummary.FinalDiagnosis,
            HospitalCourseSummary: adm.DischargeSummary.HospitalCourseSummary,
            DischargeMedications: adm.DischargeSummary.DischargeMedications,
            FollowUpInstructions: adm.DischargeSummary.FollowUpInstructions));

        return File(pdfBytes, "application/pdf", $"{adm.AdmissionNumber}-discharge-summary.pdf");
    }
}

public sealed record CreateWardRequest(
    Guid? BranchId,
    [Required, MaxLength(30)] string Code,
    [Required, MaxLength(150)] string Name,
    string WardType = "GENERAL",
    [MaxLength(50)] string? FloorLabel = null,
    [Range(0, 1000000)] decimal DefaultDailyRate = 120m,
    [MaxLength(40)] string? ChargeMasterCode = null);

public sealed record CreateBedRequest(
    [Required, MaxLength(30)] string BedNumber,
    string BedType = "STANDARD",
    decimal? DailyRateOverride = null);

public sealed record UpdateBedStatusRequest([Required] string Status);

public sealed record CreateAdmissionRequest(
    Guid? BranchId,
    [Required] Guid PatientId,
    [Required] Guid BedId,
    [Required] Guid AdmittingDoctorId,
    Guid? AttendingDoctorId = null,
    Guid? EncounterId = null,
    Guid? ErVisitId = null,
    Guid? DepartmentId = null,
    string AdmissionType = "ELECTIVE",
    [Required, MaxLength(500)] string AdmittingDiagnosis = "");

public sealed record TransferBedRequest(
    [Required] Guid TargetBedId,
    [MaxLength(300)] string Reason = "Clinical transfer");

public sealed record RecordMarRequest(
    Guid? PrescriptionId,
    [Required, MaxLength(200)] string MedicationName,
    [Required, MaxLength(80)] string Dosage,
    string Route = "ORAL",
    DateTime? ScheduledTimeUtc = null,
    string Status = "GIVEN",
    [MaxLength(500)] string? ClinicalNotes = null);

public sealed record CreateNursingNoteRequest(
    string Shift = "MORNING",
    string Category = "ASSESSMENT",
    [Required, MinLength(2)] string NoteText = "");

public sealed record DischargePatientRequest(
    Guid? SignedByDoctorId,
    string Disposition = "HOME",
    [Required, MaxLength(500)] string FinalDiagnosis = "",
    [Required, MinLength(5)] string HospitalCourseSummary = "",
    string? DischargeMedications = null,
    string? FollowUpInstructions = null);

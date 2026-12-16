using System.ComponentModel.DataAnnotations;
using HospitalErp.Infrastructure.Documents;
using HospitalErp.Modules.Audit.Contracts;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Modules.Laboratory.Contracts;
using HospitalErp.Modules.Laboratory.Module.Data;
using HospitalErp.Modules.Laboratory.Module.Domain;
using HospitalErp.Modules.Laboratory.Module.Services;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalErp.Modules.Laboratory.Module.Controllers;

[ApiController]
[Route("api/v1/lab")]
public sealed class LabV1Controller : ControllerBase
{
    private readonly LabModuleDbContext _db;
    private readonly LabWorkflowService _workflow;
    private readonly IBranchQueryApi _branchQueryApi;
    private readonly IPatientQueryApi _patientQueryApi;
    private readonly IPhiAccessLogger _phiLogger;
    private readonly IErpPdfGenerator _pdfGenerator;
    private readonly IExecutionContext _executionContext;

    public LabV1Controller(
        LabModuleDbContext db,
        LabWorkflowService workflow,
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
    [HasPermission(Permissions.Laboratory.OrderRead)]
    public async Task<IActionResult> GetCatalog([FromQuery] string? department = null, CancellationToken ct = default)
    {
        var query = _db.TestCatalog.AsNoTracking()
            .Include(t => t.ReferenceRanges)
            .Where(t => t.OrganizationId == _executionContext.OrganizationId && t.IsActive);

        if (!string.IsNullOrWhiteSpace(department))
        {
            var dept = department.Trim().ToUpperInvariant();
            query = query.Where(t => t.Department == dept);
        }

        var rows = await query.OrderBy(t => t.Department).ThenBy(t => t.TestCode).ToListAsync(ct);
        return Ok(new { success = true, data = rows.Select(LabWorkflowService.MapCatalog).ToList() });
    }

    [HttpPost("catalog")]
    [HasPermission(Permissions.Laboratory.CatalogManage)]
    public async Task<IActionResult> UpsertCatalogItem([FromBody] UpsertLabCatalogRequest dto, CancellationToken ct = default)
    {
        var code = dto.TestCode.Trim().ToUpperInvariant();
        var item = await _db.TestCatalog.Include(t => t.ReferenceRanges)
            .FirstOrDefaultAsync(t => t.OrganizationId == _executionContext.OrganizationId && t.TestCode == code, ct);

        if (item == null)
        {
            item = new LabTestCatalogItem
            {
                OrganizationId = _executionContext.OrganizationId,
                TestCode = code,
                Name = dto.Name.Trim(),
                Department = dto.Department.Trim().ToUpperInvariant(),
                SampleType = dto.SampleType.Trim().ToUpperInvariant(),
                LoincCode = dto.LoincCode?.Trim(),
                ChargeMasterCode = dto.ChargeMasterCode?.Trim(),
                DefaultPrice = dto.DefaultPrice,
                TurnaroundHours = Math.Max(1, dto.TurnaroundHours),
                Unit = dto.Unit.Trim(),
                IsActive = true
            };
            _db.TestCatalog.Add(item);
        }
        else
        {
            item.Name = dto.Name.Trim();
            item.Department = dto.Department.Trim().ToUpperInvariant();
            item.SampleType = dto.SampleType.Trim().ToUpperInvariant();
            item.LoincCode = dto.LoincCode?.Trim();
            item.ChargeMasterCode = dto.ChargeMasterCode?.Trim();
            item.DefaultPrice = dto.DefaultPrice;
            item.TurnaroundHours = Math.Max(1, dto.TurnaroundHours);
            item.Unit = dto.Unit.Trim();
            item.IsActive = true;
        }

        if (dto.ReferenceRanges != null)
        {
            foreach (var r in dto.ReferenceRanges)
            {
                item.ReferenceRanges.Add(new LabReferenceRange
                {
                    LabTestCatalogItemId = item.Id,
                    Gender = string.IsNullOrWhiteSpace(r.Gender) ? "ALL" : r.Gender.Trim().ToUpperInvariant(),
                    MinAgeDays = Math.Max(0, r.MinAgeDays),
                    MaxAgeDays = Math.Max(r.MinAgeDays, r.MaxAgeDays),
                    NormalLow = r.NormalLow,
                    NormalHigh = r.NormalHigh,
                    CriticalLow = r.CriticalLow,
                    CriticalHigh = r.CriticalHigh,
                    DisplayText = r.DisplayText?.Trim()
                });
            }
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true, data = LabWorkflowService.MapCatalog(item) });
    }

    [HttpGet("orders")]
    [HasPermission(Permissions.Laboratory.OrderRead)]
    public async Task<IActionResult> GetOrders(
        [FromQuery] Guid? patientId = null,
        [FromQuery] string? status = null,
        [FromQuery] string? priority = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.LabOrders.AsNoTracking()
            .Include(o => o.Items).ThenInclude(i => i.Results)
            .Include(o => o.Samples)
            .AsQueryable();

        if (patientId.HasValue) query = query.Where(o => o.PatientId == patientId.Value);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(o => o.Status == status.Trim().ToUpperInvariant());
        if (!string.IsNullOrWhiteSpace(priority)) query = query.Where(o => o.Priority == priority.Trim().ToUpperInvariant());

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(o => o.OrderedAtUtc)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return Ok(new
        {
            success = true,
            data = new PagedResult<LabOrderDto>(rows.Select(LabWorkflowService.MapOrder).ToList(), page, pageSize, total)
        });
    }

    [HttpPost("orders")]
    [HasPermission(Permissions.Clinical.OrderCreate)]
    public async Task<IActionResult> CreateOrder([FromBody] CreateLabOrderRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var doctorId = dto.OrderingDoctorId ?? _executionContext.UserId ?? Guid.Empty;

        var result = await _workflow.CreateOrderAsync(new CreateLabOrderCommand(
            _executionContext.OrganizationId, branchId, dto.PatientId, dto.EncounterId,
            doctorId, dto.DepartmentId, dto.Priority, dto.ClinicalIndication, dto.TestCatalogItemIds), ct);

        if (result.IsFailure)
            return BadRequest(new { success = false, code = result.Error?.Code, message = result.Error?.Message });

        return CreatedAtAction(nameof(GetOrderById), new { id = result.Value!.Id }, new { success = true, data = result.Value });
    }

    [HttpGet("orders/{id:guid}")]
    [HasPermission(Permissions.Laboratory.OrderRead)]
    public async Task<IActionResult> GetOrderById(Guid id, CancellationToken ct = default)
    {
        var order = await _db.LabOrders.AsNoTracking()
            .Include(o => o.Items).ThenInclude(i => i.Results)
            .Include(o => o.Samples)
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        if (order == null) return NotFound(new { success = false, message = "Lab order not found." });

        await _phiLogger.LogAccessAsync(new PhiAccessLogRequest(
            ActorUserId: _executionContext.UserId,
            OrganizationId: _executionContext.OrganizationId,
            BranchId: order.BranchId,
            PatientId: order.PatientId,
            ResourceType: "LabOrder",
            ResourceId: order.Id.ToString(),
            AccessType: "VIEW",
            IpAddress: _executionContext.IpAddress,
            CorrelationId: _executionContext.CorrelationId), ct);

        return Ok(new { success = true, data = LabWorkflowService.MapOrder(order) });
    }

    [HttpPost("orders/{id:guid}/samples")]
    [HasPermission(Permissions.Laboratory.SampleCollect)]
    public async Task<IActionResult> CollectSample(Guid id, [FromBody] CollectSampleRequest dto, CancellationToken ct = default)
    {
        var branchId = _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var result = await _workflow.CollectSampleAsync(
            _executionContext.OrganizationId, branchId, id, dto.SampleType, _executionContext.UserId, ct);

        if (result.IsFailure)
            return NotFound(new { success = false, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpPatch("samples/{sampleId:guid}/receive")]
    [HasPermission(Permissions.Laboratory.SampleCollect)]
    public async Task<IActionResult> ReceiveSample(Guid sampleId, [FromBody] ReceiveSampleRequest dto, CancellationToken ct = default)
    {
        var result = await _workflow.ReceiveOrRejectSampleAsync(sampleId, dto.Accepted, dto.RejectionReason, _executionContext.UserId, ct);
        if (result.IsFailure)
            return NotFound(new { success = false, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpPut("order-items/{itemId:guid}/result")]
    [HasPermission(Permissions.Laboratory.ResultEnter)]
    public async Task<IActionResult> EnterResult(Guid itemId, [FromBody] EnterLabResultRequest dto, CancellationToken ct = default)
    {
        var result = await _workflow.EnterResultAsync(itemId, dto.NumericValue, dto.TextValue, dto.ManualFlag, _executionContext.UserId, ct);
        if (result.IsFailure)
            return result.Error?.Code == "result_verified"
                ? Conflict(new { success = false, code = result.Error.Code, message = result.Error.Message })
                : NotFound(new { success = false, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpPost("order-items/{itemId:guid}/verify")]
    [HasPermission(Permissions.Laboratory.ResultVerify)]
    public async Task<IActionResult> VerifyResult(Guid itemId, CancellationToken ct = default)
    {
        var verifierId = _executionContext.UserId ?? Guid.Empty;
        var result = await _workflow.VerifyResultAsync(itemId, verifierId, ct);
        if (result.IsFailure)
            return result.Error?.Code == "already_verified"
                ? Conflict(new { success = false, code = result.Error.Code, message = result.Error.Message })
                : BadRequest(new { success = false, code = result.Error?.Code, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpPost("order-items/{itemId:guid}/amend")]
    [HasPermission(Permissions.Laboratory.ResultVerify)]
    public async Task<IActionResult> AmendResult(Guid itemId, [FromBody] AmendLabResultRequest dto, CancellationToken ct = default)
    {
        var pathologistId = _executionContext.UserId ?? Guid.Empty;
        var result = await _workflow.AmendVerifiedResultAsync(
            itemId, dto.NumericValue, dto.TextValue, dto.ManualFlag, dto.AmendmentReason, pathologistId, ct);

        if (result.IsFailure)
            return BadRequest(new { success = false, code = result.Error?.Code, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpGet("orders/{id:guid}/report.pdf")]
    [HasPermission(Permissions.Laboratory.ResultRead)]
    public async Task<IActionResult> DownloadLabReportPdf(Guid id, CancellationToken ct = default)
    {
        var order = await _db.LabOrders.AsNoTracking()
            .Include(o => o.Items).ThenInclude(i => i.Results)
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        if (order == null) return NotFound(new { success = false, message = "Lab order not found." });

        var patient = await _patientQueryApi.GetByIdAsync(order.PatientId, ct);
        var branch = await _branchQueryApi.GetBranchByIdAsync(order.BranchId, ct);

        await _phiLogger.LogAccessAsync(new PhiAccessLogRequest(
            ActorUserId: _executionContext.UserId,
            OrganizationId: _executionContext.OrganizationId,
            BranchId: order.BranchId,
            PatientId: order.PatientId,
            ResourceType: "LabOrder",
            ResourceId: order.Id.ToString(),
            AccessType: "PRINT",
            IpAddress: _executionContext.IpAddress,
            CorrelationId: _executionContext.CorrelationId), ct);

        var rows = new List<LabReportPdfResultRow>();
        DateTime? latestVerified = null;
        foreach (var item in order.Items)
        {
            var res = item.Results.FirstOrDefault(r => r.IsCurrent);
            if (res?.VerifiedAtUtc != null && (!latestVerified.HasValue || res.VerifiedAtUtc > latestVerified))
                latestVerified = res.VerifiedAtUtc;

            var val = res == null
                ? "Pending"
                : (res.NumericValue.HasValue ? res.NumericValue.Value.ToString("0.##") : (res.TextValue ?? "-"));
            rows.Add(new LabReportPdfResultRow(
                item.TestName, val, item.Unit, res?.ReferenceRangeText ?? "-", res?.Flag ?? "PENDING"));
        }

        var pdfBytes = _pdfGenerator.RenderLabReportPdf(new LabReportPdfModel(
            HospitalName: "PatientCare Hospital Group",
            BranchName: branch?.Name ?? "Main Hospital",
            OrderNumber: order.OrderNumber,
            OrderedAtUtc: order.OrderedAtUtc,
            VerifiedAtUtc: latestVerified,
            PatientName: patient != null ? $"{patient.FirstName} {patient.LastName}" : "Patient",
            PatientMrn: patient?.Mrn ?? "-",
            Priority: order.Priority,
            Results: rows));

        return File(pdfBytes, "application/pdf", $"{order.OrderNumber}.pdf");
    }
}

public sealed record UpsertReferenceRangeInput(
    string Gender = "ALL",
    int MinAgeDays = 0,
    int MaxAgeDays = 50000,
    decimal? NormalLow = null,
    decimal? NormalHigh = null,
    decimal? CriticalLow = null,
    decimal? CriticalHigh = null,
    string? DisplayText = null);

public sealed record UpsertLabCatalogRequest(
    [Required, MaxLength(40)] string TestCode,
    [Required, MaxLength(200)] string Name,
    string Department = "BIOCHEMISTRY",
    string SampleType = "BLOOD",
    [MaxLength(20)] string? LoincCode = null,
    [MaxLength(40)] string? ChargeMasterCode = null,
    [Range(0, 1000000)] decimal DefaultPrice = 20m,
    int TurnaroundHours = 6,
    [MaxLength(30)] string Unit = "",
    List<UpsertReferenceRangeInput>? ReferenceRanges = null);

public sealed record CreateLabOrderRequest(
    Guid? BranchId,
    [Required] Guid PatientId,
    Guid? EncounterId,
    Guid? OrderingDoctorId,
    Guid? DepartmentId,
    string Priority = "ROUTINE",
    [MaxLength(500)] string? ClinicalIndication = null,
    [Required, MinLength(1)] List<Guid> TestCatalogItemIds = null!);

public sealed record CollectSampleRequest(string SampleType = "BLOOD");

public sealed record ReceiveSampleRequest(bool Accepted = true, [MaxLength(300)] string? RejectionReason = null);

public sealed record EnterLabResultRequest(
    decimal? NumericValue,
    [MaxLength(500)] string? TextValue,
    [MaxLength(20)] string? ManualFlag = null);

public sealed record AmendLabResultRequest(
    decimal? NumericValue,
    [MaxLength(500)] string? TextValue,
    [MaxLength(20)] string? ManualFlag,
    [Required, MinLength(3), MaxLength(500)] string AmendmentReason = "");

using System.ComponentModel.DataAnnotations;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Modules.Insurance.Contracts;
using HospitalErp.Modules.Insurance.Module.Data;
using HospitalErp.Modules.Insurance.Module.Domain;
using HospitalErp.Modules.Insurance.Module.Services;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalErp.Modules.Insurance.Module.Controllers;

[ApiController]
[Route("api/v1/insurance")]
public sealed class InsuranceV1Controller : ControllerBase
{
    private readonly InsuranceModuleDbContext _db;
    private readonly InsuranceWorkflowService _workflow;
    private readonly IBranchQueryApi _branchQueryApi;
    private readonly IExecutionContext _executionContext;

    public InsuranceV1Controller(
        InsuranceModuleDbContext db,
        InsuranceWorkflowService workflow,
        IBranchQueryApi branchQueryApi,
        IExecutionContext executionContext)
    {
        _db = db;
        _workflow = workflow;
        _branchQueryApi = branchQueryApi;
        _executionContext = executionContext;
    }

    [HttpGet("payers")]
    [HasPermission(Permissions.Insurance.ClaimRead)]
    public async Task<IActionResult> GetPayers(CancellationToken ct = default)
    {
        var rows = await _db.Payers.AsNoTracking()
            .Where(p => p.OrganizationId == _executionContext.OrganizationId && p.IsActive)
            .OrderBy(p => p.Name).ToListAsync(ct);

        return Ok(new { success = true, data = rows.Select(InsuranceWorkflowService.MapPayer).ToList() });
    }

    [HttpPost("payers")]
    [HasPermission(Permissions.Insurance.PayerManage)]
    public async Task<IActionResult> UpsertPayer([FromBody] UpsertPayerRequest dto, CancellationToken ct = default)
    {
        var code = dto.PayerCode.Trim().ToUpperInvariant();
        var payer = await _db.Payers.FirstOrDefaultAsync(
            p => p.OrganizationId == _executionContext.OrganizationId && p.PayerCode == code, ct);

        if (payer == null)
        {
            payer = new InsurancePayer
            {
                OrganizationId = _executionContext.OrganizationId,
                PayerCode = code,
                Name = dto.Name.Trim(),
                PayerType = dto.PayerType.Trim().ToUpperInvariant(),
                DefaultCoPayPct = dto.DefaultCoPayPct,
                ClaimSubmissionDays = Math.Max(1, dto.ClaimSubmissionDays),
                ContactEmail = dto.ContactEmail?.Trim(),
                IsActive = true
            };
            _db.Payers.Add(payer);
        }
        else
        {
            payer.Name = dto.Name.Trim();
            payer.PayerType = dto.PayerType.Trim().ToUpperInvariant();
            payer.DefaultCoPayPct = dto.DefaultCoPayPct;
            payer.ClaimSubmissionDays = Math.Max(1, dto.ClaimSubmissionDays);
            payer.ContactEmail = dto.ContactEmail?.Trim();
            payer.IsActive = true;
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true, data = InsuranceWorkflowService.MapPayer(payer) });
    }

    [HttpGet("policies")]
    [HasPermission(Permissions.Insurance.ClaimRead)]
    public async Task<IActionResult> GetPolicies([FromQuery] Guid patientId, CancellationToken ct = default)
    {
        var rows = await _db.PatientPolicies.AsNoTracking().Include(p => p.Payer)
            .Where(p => p.PatientId == patientId && p.IsActive)
            .OrderByDescending(p => p.IsPrimary).ToListAsync(ct);

        return Ok(new { success = true, data = rows.Select(InsuranceWorkflowService.MapPolicy).ToList() });
    }

    [HttpPost("policies")]
    [HasPermission(Permissions.Insurance.PolicyManage)]
    public async Task<IActionResult> CreatePolicy([FromBody] CreatePatientPolicyRequest dto, CancellationToken ct = default)
    {
        var payer = await _db.Payers.AsNoTracking().FirstOrDefaultAsync(p => p.Id == dto.PayerId, ct);
        if (payer == null) return NotFound(new { success = false, message = "Insurance payer not found." });

        var policy = new PatientInsurancePolicy
        {
            OrganizationId = _executionContext.OrganizationId,
            PatientId = dto.PatientId,
            PayerId = dto.PayerId,
            PolicyNumber = dto.PolicyNumber.Trim().ToUpperInvariant(),
            MemberId = dto.MemberId.Trim().ToUpperInvariant(),
            GroupNumber = dto.GroupNumber?.Trim(),
            CoverageLimit = dto.CoverageLimit,
            CoPayPct = dto.CoPayPct ?? payer.DefaultCoPayPct,
            EffectiveFrom = dto.EffectiveFrom,
            EffectiveTo = dto.EffectiveTo,
            IsPrimary = dto.IsPrimary,
            IsActive = true
        };
        _db.PatientPolicies.Add(policy);
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            success = true,
            data = new PatientPolicyDto(
                policy.Id, policy.PatientId, policy.PayerId, payer.Name, policy.PolicyNumber, policy.MemberId,
                policy.GroupNumber, policy.CoverageLimit, policy.CoPayPct, policy.EffectiveFrom, policy.EffectiveTo,
                policy.IsPrimary, policy.IsActive)
        });
    }

    [HttpPost("pre-auths")]
    [HasPermission(Permissions.Insurance.PreAuthManage)]
    public async Task<IActionResult> RequestPreAuth([FromBody] CreatePreAuthRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var res = await _workflow.RequestPreAuthAsync(
            _executionContext.OrganizationId, branchId, dto.PatientId, dto.PolicyId,
            dto.EncounterId, dto.AdmissionId, dto.ProcedureSummary, dto.EstimatedAmount, ct);

        if (res.IsFailure) return BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });
        return Ok(new { success = true, data = res.Value });
    }

    [HttpPatch("pre-auths/{id:guid}/decision")]
    [HasPermission(Permissions.Insurance.PreAuthManage)]
    public async Task<IActionResult> DecidePreAuth(Guid id, [FromBody] DecidePreAuthRequest dto, CancellationToken ct = default)
    {
        var res = await _workflow.DecidePreAuthAsync(id, dto.Status, dto.ApprovedAmount, dto.ExternalAuthCode, dto.DecisionNotes, ct);
        if (res.IsFailure) return BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });
        return Ok(new { success = true, data = res.Value });
    }

    [HttpGet("claims")]
    [HasPermission(Permissions.Insurance.ClaimRead)]
    public async Task<IActionResult> GetClaims(
        [FromQuery] string? status = null,
        [FromQuery] Guid? patientId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Claims.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(c => c.Status == status.Trim().ToUpperInvariant());
        if (patientId.HasValue) query = query.Where(c => c.PatientId == patientId.Value);

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(c => c.SubmittedAtUtc)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return Ok(new
        {
            success = true,
            data = new PagedResult<InsuranceClaimDto>(rows.Select(InsuranceWorkflowService.MapClaim).ToList(), page, pageSize, total)
        });
    }

    [HttpPost("claims")]
    [HasPermission(Permissions.Insurance.ClaimSubmit)]
    public async Task<IActionResult> SubmitClaim([FromBody] SubmitClaimRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var res = await _workflow.SubmitClaimAsync(new SubmitClaimCommand(
            _executionContext.OrganizationId, branchId, dto.PatientId, dto.PolicyId, dto.InvoiceId,
            dto.PreAuthId, dto.PrimaryIcd10Code, dto.TotalInvoiceAmount, _executionContext.UserId), ct);

        if (res.IsFailure) return BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });
        return Ok(new { success = true, data = res.Value });
    }

    [HttpPost("claims/{id:guid}/settle")]
    [HasPermission(Permissions.Insurance.ClaimSettle)]
    public async Task<IActionResult> SettleClaim(Guid id, [FromBody] SettleClaimRequest dto, CancellationToken ct = default)
    {
        var res = await _workflow.SettleClaimAsync(new SettleClaimCommand(
            id, dto.ApprovedAmount, dto.SettledAmount, dto.WriteOffAmount,
            dto.RemittanceRef, dto.DenialReason, _executionContext.UserId), ct);

        if (res.IsFailure)
            return res.Error?.Code == "already_settled"
                ? Conflict(new { success = false, code = res.Error.Code, message = res.Error.Message })
                : BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }
}

public sealed record UpsertPayerRequest(
    [Required, MaxLength(30)] string PayerCode,
    [Required, MaxLength(200)] string Name,
    string PayerType = "INSURER",
    [Range(0, 100)] decimal DefaultCoPayPct = 10m,
    int ClaimSubmissionDays = 90,
    [MaxLength(150)] string? ContactEmail = null);

public sealed record CreatePatientPolicyRequest(
    [Required] Guid PatientId,
    [Required] Guid PayerId,
    [Required, MaxLength(80)] string PolicyNumber,
    [Required, MaxLength(80)] string MemberId,
    [MaxLength(80)] string? GroupNumber,
    [Range(1, 100000000)] decimal CoverageLimit = 100000m,
    decimal? CoPayPct = null,
    DateOnly EffectiveFrom = default,
    DateOnly EffectiveTo = default,
    bool IsPrimary = true);

public sealed record CreatePreAuthRequest(
    Guid? BranchId,
    [Required] Guid PatientId,
    [Required] Guid PolicyId,
    Guid? EncounterId,
    Guid? AdmissionId,
    [Required, MaxLength(500)] string ProcedureSummary = "",
    [Range(1, 10000000)] decimal EstimatedAmount = 1000m);

public sealed record DecidePreAuthRequest(
    [Required] string Status,
    decimal? ApprovedAmount = null,
    [MaxLength(80)] string? ExternalAuthCode = null,
    [MaxLength(500)] string? DecisionNotes = null);

public sealed record SubmitClaimRequest(
    Guid? BranchId,
    [Required] Guid PatientId,
    [Required] Guid PolicyId,
    [Required] Guid InvoiceId,
    Guid? PreAuthId,
    [MaxLength(16)] string? PrimaryIcd10Code,
    [Range(0.01, 10000000)] decimal TotalInvoiceAmount = 100m);

public sealed record SettleClaimRequest(
    [Range(0, 10000000)] decimal ApprovedAmount,
    [Range(0, 10000000)] decimal SettledAmount,
    [Range(0, 10000000)] decimal WriteOffAmount = 0m,
    [MaxLength(100)] string? RemittanceRef = null,
    [MaxLength(500)] string? DenialReason = null);

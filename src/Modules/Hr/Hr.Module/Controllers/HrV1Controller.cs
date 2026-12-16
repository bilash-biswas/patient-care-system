using System.ComponentModel.DataAnnotations;
using HospitalErp.Modules.Hr.Module.Data;
using HospitalErp.Modules.Hr.Module.Domain;
using HospitalErp.Modules.Hr.Module.Services;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalErp.Modules.Hr.Module.Controllers;

[ApiController]
[Route("api/v1/hr")]
public sealed class HrV1Controller : ControllerBase
{
    private readonly HrModuleDbContext _db;
    private readonly HrWorkflowService _workflow;
    private readonly IBranchQueryApi _branchQueryApi;
    private readonly IExecutionContext _executionContext;

    public HrV1Controller(
        HrModuleDbContext db,
        HrWorkflowService workflow,
        IBranchQueryApi branchQueryApi,
        IExecutionContext executionContext)
    {
        _db = db;
        _workflow = workflow;
        _branchQueryApi = branchQueryApi;
        _executionContext = executionContext;
    }

    [HttpGet("shifts")]
    [HasPermission(Permissions.Hr.RosterRead)]
    public async Task<IActionResult> GetShiftTemplates(CancellationToken ct = default)
    {
        var rows = await _db.ShiftTemplates.AsNoTracking()
            .Where(s => s.OrganizationId == _executionContext.OrganizationId && s.IsActive)
            .OrderBy(s => s.StartTime).ToListAsync(ct);

        return Ok(new { success = true, data = rows.Select(HrWorkflowService.MapShift).ToList() });
    }

    [HttpGet("roster")]
    [HasPermission(Permissions.Hr.RosterRead)]
    public async Task<IActionResult> GetRoster([FromQuery] DateOnly fromDate, [FromQuery] DateOnly toDate, CancellationToken ct = default)
    {
        var rows = await _db.RosterAssignments.AsNoTracking()
            .Include(r => r.ShiftTemplate)
            .Where(r => r.ShiftDate >= fromDate && r.ShiftDate <= toDate)
            .OrderBy(r => r.ShiftDate)
            .ToListAsync(ct);

        return Ok(new { success = true, data = rows.Select(HrWorkflowService.MapRoster).ToList() });
    }

    [HttpPost("roster")]
    [HasPermission(Permissions.Hr.RosterManage)]
    public async Task<IActionResult> AssignShift([FromBody] AssignShiftRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var res = await _workflow.AssignShiftAsync(
            _executionContext.OrganizationId, branchId, dto.StaffUserId, dto.DepartmentId,
            dto.ShiftTemplateId, dto.ShiftDate, dto.Notes, ct);

        if (res.IsFailure)
            return res.Error?.Code is "staff_on_leave" or "shift_conflict"
                ? Conflict(new { success = false, code = res.Error.Code, message = res.Error.Message })
                : BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }

    [HttpPost("leaves")]
    [HasPermission(Permissions.Hr.LeaveManage)]
    public async Task<IActionResult> RequestLeave([FromBody] CreateLeaveRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var staffId = dto.StaffUserId ?? _executionContext.UserId ?? Guid.Empty;
        var res = await _workflow.RequestLeaveAsync(
            _executionContext.OrganizationId, branchId, staffId, dto.LeaveType, dto.FromDate, dto.ToDate, dto.Reason, ct);

        if (res.IsFailure) return BadRequest(new { success = false, message = res.Error?.Message });
        return Ok(new { success = true, data = res.Value });
    }

    [HttpPatch("leaves/{id:guid}/decision")]
    [HasPermission(Permissions.Hr.RosterManage)]
    public async Task<IActionResult> DecideLeave(Guid id, [FromBody] DecideLeaveRequest dto, CancellationToken ct = default)
    {
        var res = await _workflow.DecideLeaveAsync(id, dto.Approve, _executionContext.UserId ?? Guid.Empty, ct);
        if (res.IsFailure) return BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });
        return Ok(new { success = true, data = res.Value });
    }

    [HttpPost("compensation")]
    [HasPermission(Permissions.Hr.PayrollRun)]
    public async Task<IActionResult> UpsertCompensationProfile([FromBody] UpsertCompensationRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var profile = await _db.CompensationProfiles.FirstOrDefaultAsync(
            p => p.BranchId == branchId && p.StaffUserId == dto.StaffUserId, ct);

        if (profile == null)
        {
            profile = new StaffCompensationProfile
            {
                OrganizationId = _executionContext.OrganizationId,
                BranchId = branchId,
                StaffUserId = dto.StaffUserId,
                EmployeeCode = dto.EmployeeCode.Trim().ToUpperInvariant(),
                EmployeeName = dto.EmployeeName.Trim(),
                DepartmentId = dto.DepartmentId,
                BaseMonthlySalary = dto.BaseMonthlySalary,
                HousingAllowance = dto.HousingAllowance,
                MedicalAllowance = dto.MedicalAllowance,
                TaxRatePct = dto.TaxRatePct,
                IsActive = true
            };
            _db.CompensationProfiles.Add(profile);
        }
        else
        {
            profile.EmployeeCode = dto.EmployeeCode.Trim().ToUpperInvariant();
            profile.EmployeeName = dto.EmployeeName.Trim();
            profile.DepartmentId = dto.DepartmentId;
            profile.BaseMonthlySalary = dto.BaseMonthlySalary;
            profile.HousingAllowance = dto.HousingAllowance;
            profile.MedicalAllowance = dto.MedicalAllowance;
            profile.TaxRatePct = dto.TaxRatePct;
            profile.IsActive = true;
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true, data = HrWorkflowService.MapProfile(profile) });
    }

    [HttpGet("payroll")]
    [HasPermission(Permissions.Hr.PayrollRead)]
    public async Task<IActionResult> GetPayrollRuns(CancellationToken ct = default)
    {
        var rows = await _db.PayrollRuns.AsNoTracking().Include(r => r.Payslips)
            .OrderByDescending(r => r.Year).ThenByDescending(r => r.Month).Take(24).ToListAsync(ct);

        return Ok(new { success = true, data = rows.Select(HrWorkflowService.MapPayrollRun).ToList() });
    }

    [HttpPost("payroll/generate")]
    [HasPermission(Permissions.Hr.PayrollRun)]
    public async Task<IActionResult> GeneratePayroll([FromBody] GeneratePayrollRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var res = await _workflow.GeneratePayrollRunAsync(_executionContext.OrganizationId, branchId, dto.Year, dto.Month, ct);

        if (res.IsFailure)
            return res.Error?.Code == "duplicate_payroll"
                ? Conflict(new { success = false, code = res.Error.Code, message = res.Error.Message })
                : BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }

    [HttpPost("payroll/{id:guid}/approve")]
    [HasPermission(Permissions.Hr.PayrollRun)]
    public async Task<IActionResult> ApprovePayroll(Guid id, CancellationToken ct = default)
    {
        var res = await _workflow.ApprovePayrollRunAsync(id, _executionContext.UserId ?? Guid.Empty, ct);
        if (res.IsFailure)
            return res.Error?.Code == "already_approved"
                ? Conflict(new { success = false, code = res.Error.Code, message = res.Error.Message })
                : NotFound(new { success = false, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }
}

public sealed record AssignShiftRequest(
    Guid? BranchId,
    [Required] Guid StaffUserId,
    [Required] Guid DepartmentId,
    [Required] Guid ShiftTemplateId,
    DateOnly ShiftDate,
    [MaxLength(300)] string? Notes = null);

public sealed record CreateLeaveRequest(
    Guid? BranchId,
    Guid? StaffUserId,
    string LeaveType = "ANNUAL",
    DateOnly FromDate = default,
    DateOnly ToDate = default,
    [MaxLength(500)] string? Reason = null);

public sealed record DecideLeaveRequest(bool Approve);

public sealed record UpsertCompensationRequest(
    Guid? BranchId,
    [Required] Guid StaffUserId,
    [Required, MaxLength(40)] string EmployeeCode,
    [Required, MaxLength(200)] string EmployeeName,
    Guid? DepartmentId,
    [Range(1, 10000000)] decimal BaseMonthlySalary,
    [Range(0, 10000000)] decimal HousingAllowance = 0m,
    [Range(0, 10000000)] decimal MedicalAllowance = 0m,
    [Range(0, 60)] decimal TaxRatePct = 10m);

public sealed record GeneratePayrollRequest(
    Guid? BranchId,
    [Range(2000, 2100)] int Year,
    [Range(1, 12)] int Month);

using System.ComponentModel.DataAnnotations;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Modules.Outpatient.Contracts;
using HospitalErp.Modules.Outpatient.Module.Data;
using HospitalErp.Modules.Outpatient.Module.Domain;
using HospitalErp.Modules.Outpatient.Module.Services;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalErp.Modules.Outpatient.Module.Controllers;

[ApiController]
[Route("api/v1/opd")]
public sealed class OutpatientV1Controller : ControllerBase
{
    private readonly OpdModuleDbContext _db;
    private readonly OpdWorkflowService _workflow;
    private readonly IBranchQueryApi _branchQueryApi;
    private readonly IExecutionContext _executionContext;

    public OutpatientV1Controller(
        OpdModuleDbContext db,
        OpdWorkflowService workflow,
        IBranchQueryApi branchQueryApi,
        IExecutionContext executionContext)
    {
        _db = db;
        _workflow = workflow;
        _branchQueryApi = branchQueryApi;
        _executionContext = executionContext;
    }

    [HttpGet("doctors/{staffId:guid}/schedule")]
    [HasPermission(Permissions.Outpatient.AppointmentRead)]
    public async Task<IActionResult> GetDoctorSchedule(Guid staffId, CancellationToken ct = default)
    {
        var branchId = _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var items = await _db.DoctorSchedules.AsNoTracking()
            .Where(s => s.BranchId == branchId && s.DoctorStaffId == staffId && s.IsActive)
            .OrderBy(s => s.DayOfWeek).ThenBy(s => s.StartTime)
            .Select(s => new DoctorScheduleDto(
                s.Id, s.BranchId, s.DoctorStaffId, s.DepartmentId, s.DayOfWeek,
                s.StartTime, s.EndTime, s.SlotDurationMinutes, s.MaxWalkInsPerSession, s.IsActive))
            .ToListAsync(ct);

        return Ok(new { success = true, data = items });
    }

    [HttpPut("doctors/{staffId:guid}/schedule")]
    [HasPermission(Permissions.Outpatient.ScheduleManageAll)]
    public async Task<IActionResult> UpsertDoctorSchedule(Guid staffId, [FromBody] UpsertDoctorScheduleRequest dto, CancellationToken ct = default)
    {
        if (dto.EndTime <= dto.StartTime)
            return BadRequest(new { success = false, message = "EndTime must be after StartTime." });

        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var existing = await _db.DoctorSchedules.FirstOrDefaultAsync(
            s => s.BranchId == branchId && s.DoctorStaffId == staffId && s.DayOfWeek == dto.DayOfWeek && s.StartTime == dto.StartTime, ct);

        if (existing != null)
        {
            existing.DepartmentId = dto.DepartmentId;
            existing.EndTime = dto.EndTime;
            existing.SlotDurationMinutes = Math.Clamp(dto.SlotDurationMinutes, 5, 180);
            existing.MaxWalkInsPerSession = Math.Max(0, dto.MaxWalkInsPerSession);
            existing.IsActive = dto.IsActive;
        }
        else
        {
            existing = new DoctorSchedule
            {
                OrganizationId = _executionContext.OrganizationId,
                BranchId = branchId,
                DoctorStaffId = staffId,
                DepartmentId = dto.DepartmentId,
                DayOfWeek = dto.DayOfWeek,
                StartTime = dto.StartTime,
                EndTime = dto.EndTime,
                SlotDurationMinutes = Math.Clamp(dto.SlotDurationMinutes, 5, 180),
                MaxWalkInsPerSession = Math.Max(0, dto.MaxWalkInsPerSession),
                IsActive = dto.IsActive
            };
            _db.DoctorSchedules.Add(existing);
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new
        {
            success = true,
            data = new DoctorScheduleDto(
                existing.Id, existing.BranchId, existing.DoctorStaffId, existing.DepartmentId,
                existing.DayOfWeek, existing.StartTime, existing.EndTime,
                existing.SlotDurationMinutes, existing.MaxWalkInsPerSession, existing.IsActive)
        });
    }

    [HttpPost("doctors/{staffId:guid}/leaves")]
    [HasPermission(Permissions.Outpatient.ScheduleManageAll)]
    public async Task<IActionResult> AddDoctorLeave(Guid staffId, [FromBody] CreateDoctorLeaveRequest dto, CancellationToken ct = default)
    {
        if (dto.ToDate < dto.FromDate)
            return BadRequest(new { success = false, message = "ToDate cannot be before FromDate." });

        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var leave = new DoctorLeave
        {
            OrganizationId = _executionContext.OrganizationId,
            BranchId = branchId,
            DoctorStaffId = staffId,
            FromDate = dto.FromDate,
            ToDate = dto.ToDate,
            Reason = dto.Reason?.Trim()
        };
        _db.DoctorLeaves.Add(leave);
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            success = true,
            data = new DoctorLeaveDto(leave.Id, leave.BranchId, leave.DoctorStaffId, leave.FromDate, leave.ToDate, leave.Reason)
        });
    }

    [HttpGet("doctors/{staffId:guid}/slots")]
    [HasPermission(Permissions.Outpatient.AppointmentRead)]
    public async Task<IActionResult> GetAvailableSlots(Guid staffId, [FromQuery] DateOnly date, CancellationToken ct = default)
    {
        var branchId = _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var slots = await _workflow.GetAvailableSlotsAsync(branchId, staffId, date, ct);
        return Ok(new { success = true, data = slots });
    }

    [HttpGet("appointments")]
    [HasPermission(Permissions.Outpatient.AppointmentRead)]
    public async Task<IActionResult> GetAppointments(
        [FromQuery] DateOnly? date = null,
        [FromQuery] Guid? doctorStaffId = null,
        [FromQuery] Guid? patientId = null,
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Appointments.AsNoTracking().AsQueryable();
        if (date.HasValue) query = query.Where(a => a.AppointmentDate == date.Value);
        if (doctorStaffId.HasValue) query = query.Where(a => a.DoctorStaffId == doctorStaffId.Value);
        if (patientId.HasValue) query = query.Where(a => a.PatientId == patientId.Value);
        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim().ToUpperInvariant();
            query = query.Where(a => a.Status == st);
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(a => a.AppointmentDate).ThenBy(a => a.StartTime)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => OpdWorkflowService.MapAppointment(a))
            .ToListAsync(ct);

        return Ok(new { success = true, data = new PagedResult<OpdAppointmentDto>(items, page, pageSize, total) });
    }

    [HttpPost("appointments")]
    [HasPermission(Permissions.Outpatient.AppointmentManage)]
    public async Task<IActionResult> BookAppointment([FromBody] BookOpdAppointmentRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var result = await _workflow.BookAppointmentAsync(new BookOpdAppointmentCommand(
            OrganizationId: _executionContext.OrganizationId,
            BranchId: branchId,
            PatientId: dto.PatientId,
            DoctorStaffId: dto.DoctorStaffId,
            DepartmentId: dto.DepartmentId,
            AppointmentDate: dto.AppointmentDate,
            StartTime: dto.StartTime,
            EndTime: dto.EndTime,
            VisitType: dto.VisitType,
            ChiefComplaint: dto.ChiefComplaint,
            RequirePrepayment: dto.RequirePrepayment,
            CustomConsultationFee: dto.CustomConsultationFee), ct);

        if (result.IsFailure)
            return result.Error?.Code == "slot_conflict" || result.Error?.Code == "doctor_on_leave"
                ? Conflict(new { success = false, code = result.Error?.Code, message = result.Error?.Message })
                : BadRequest(new { success = false, code = result.Error?.Code, message = result.Error?.Message });

        return CreatedAtAction(nameof(GetAppointments), new { id = result.Value!.Id }, new { success = true, data = result.Value });
    }

    [HttpPatch("appointments/{id:guid}/status")]
    [HasPermission(Permissions.Outpatient.AppointmentManage)]
    public async Task<IActionResult> TransitionAppointmentStatus(Guid id, [FromBody] TransitionStatusRequest dto, CancellationToken ct = default)
    {
        var canConfirm = !string.Equals(_executionContext.Role, HospitalRoles.Patient, StringComparison.OrdinalIgnoreCase);
        var result = await _workflow.TransitionAppointmentStatusAsync(id, dto.Status, canConfirm, ct);
        if (result.IsFailure)
            return result.Error?.Code == "not_found"
                ? NotFound(new { success = false, message = result.Error?.Message })
                : BadRequest(new { success = false, code = result.Error?.Code, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpPost("queue/check-in")]
    [HasPermission(Permissions.Outpatient.QueueManage)]
    public async Task<IActionResult> CheckIn([FromBody] CheckInQueueRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var result = await _workflow.CheckInAndIssueTokenAsync(new CheckInQueueCommand(
            OrganizationId: _executionContext.OrganizationId,
            BranchId: branchId,
            DepartmentId: dto.DepartmentId,
            DoctorStaffId: dto.DoctorStaffId,
            PatientId: dto.PatientId,
            AppointmentId: dto.AppointmentId,
            Priority: dto.Priority,
            RoomLabel: dto.RoomLabel), ct);

        if (result.IsFailure)
            return BadRequest(new { success = false, code = result.Error?.Code, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpGet("queue/board")]
    [HasPermission(Permissions.Outpatient.QueueRead)]
    public async Task<IActionResult> GetQueueBoard(
        [FromQuery] Guid? departmentId = null,
        [FromQuery] DateOnly? date = null,
        CancellationToken ct = default)
    {
        var targetDate = date ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var query = _db.QueueTokens.AsNoTracking().Where(t => t.QueueDate == targetDate);
        if (departmentId.HasValue) query = query.Where(t => t.DepartmentId == departmentId.Value);

        var items = await query
            .OrderBy(t => t.Priority).ThenBy(t => t.IssuedAtUtc)
            .Select(t => OpdWorkflowService.MapToken(t))
            .ToListAsync(ct);

        return Ok(new { success = true, data = items });
    }

    [HttpPatch("queue/{tokenId:guid}/call")]
    [HasPermission(Permissions.Outpatient.QueueManage)]
    public async Task<IActionResult> CallToken(Guid tokenId, [FromBody] CallTokenRequest? dto = null, CancellationToken ct = default)
    {
        var result = await _workflow.CallTokenAsync(tokenId, dto?.RoomLabel, ct);
        if (result.IsFailure)
            return NotFound(new { success = false, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpPatch("queue/{tokenId:guid}/status")]
    [HasPermission(Permissions.Outpatient.QueueManage)]
    public async Task<IActionResult> UpdateTokenStatus(Guid tokenId, [FromBody] TransitionStatusRequest dto, CancellationToken ct = default)
    {
        var result = await _workflow.UpdateTokenStatusAsync(tokenId, dto.Status, ct);
        if (result.IsFailure)
            return result.Error?.Code == "not_found"
                ? NotFound(new { success = false, message = result.Error?.Message })
                : BadRequest(new { success = false, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }
}

public sealed record UpsertDoctorScheduleRequest(
    Guid? BranchId,
    [Required] Guid DepartmentId,
    [Range(0, 6)] int DayOfWeek,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int SlotDurationMinutes = 15,
    int MaxWalkInsPerSession = 5,
    bool IsActive = true);

public sealed record CreateDoctorLeaveRequest(
    Guid? BranchId,
    DateOnly FromDate,
    DateOnly ToDate,
    [MaxLength(300)] string? Reason);

public sealed record BookOpdAppointmentRequest(
    Guid? BranchId,
    [Required] Guid PatientId,
    [Required] Guid DoctorStaffId,
    [Required] Guid DepartmentId,
    DateOnly AppointmentDate,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string VisitType = "NEW",
    [MaxLength(500)] string? ChiefComplaint = null,
    bool RequirePrepayment = false,
    decimal? CustomConsultationFee = null);

public sealed record TransitionStatusRequest([Required] string Status);

public sealed record CheckInQueueRequest(
    Guid? BranchId,
    [Required] Guid DepartmentId,
    Guid? DoctorStaffId,
    [Required] Guid PatientId,
    Guid? AppointmentId = null,
    [Range(1, 3)] int Priority = 3,
    [MaxLength(50)] string? RoomLabel = null);

public sealed record CallTokenRequest([MaxLength(50)] string? RoomLabel);

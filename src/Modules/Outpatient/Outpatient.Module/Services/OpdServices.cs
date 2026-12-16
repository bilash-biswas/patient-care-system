using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Billing.Contracts;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Modules.Outpatient.Contracts;
using HospitalErp.Modules.Outpatient.Module.Data;
using HospitalErp.Modules.Outpatient.Module.Domain;
using HospitalErp.Modules.Outpatient.Module.Hubs;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalErp.Modules.Outpatient.Module.Services;

public sealed record BookOpdAppointmentCommand(
    Guid OrganizationId,
    Guid BranchId,
    Guid PatientId,
    Guid DoctorStaffId,
    Guid DepartmentId,
    DateOnly AppointmentDate,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string VisitType,
    string? ChiefComplaint,
    bool RequirePrepayment = false,
    decimal? CustomConsultationFee = null);

public sealed record CheckInQueueCommand(
    Guid OrganizationId,
    Guid BranchId,
    Guid DepartmentId,
    Guid? DoctorStaffId,
    Guid PatientId,
    Guid? AppointmentId,
    int Priority = 3,
    string? RoomLabel = null);

public sealed class OpdWorkflowService : IOpdAppointmentApi
{
    private readonly OpdModuleDbContext _db;
    private readonly IPatientQueryApi _patientQueryApi;
    private readonly IBillingChargeApi _billingChargeApi;
    private readonly IOpdQueueBroadcaster _broadcaster;

    public OpdWorkflowService(
        OpdModuleDbContext db,
        IPatientQueryApi patientQueryApi,
        IBillingChargeApi billingChargeApi,
        IOpdQueueBroadcaster broadcaster)
    {
        _db = db;
        _patientQueryApi = patientQueryApi;
        _billingChargeApi = billingChargeApi;
        _broadcaster = broadcaster;
    }

    public async Task<OpdAppointmentDto?> GetByIdAsync(Guid appointmentId, CancellationToken ct = default)
    {
        var appt = await _db.Appointments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == appointmentId, ct);
        return appt == null ? null : MapAppointment(appt);
    }

    public async Task<bool> ConfirmPaidAppointmentAsync(Guid appointmentId, CancellationToken ct = default)
    {
        var appt = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId, ct);
        if (appt == null) return false;
        if (appt.Status == "PENDING_PAYMENT")
        {
            appt.Status = "SCHEDULED";
            await _db.SaveChangesAsync(ct);
        }
        return true;
    }

    public async Task<IReadOnlyList<AvailableSlotDto>> GetAvailableSlotsAsync(
        Guid branchId,
        Guid doctorStaffId,
        DateOnly date,
        CancellationToken ct = default)
    {
        var isOnLeave = await _db.DoctorLeaves.AsNoTracking().AnyAsync(
            l => l.BranchId == branchId && l.DoctorStaffId == doctorStaffId && l.FromDate <= date && l.ToDate >= date, ct);
        if (isOnLeave)
        {
            return Array.Empty<AvailableSlotDto>();
        }

        var dayOfWeek = (int)date.DayOfWeek;
        var schedules = await _db.DoctorSchedules.AsNoTracking()
            .Where(s => s.BranchId == branchId && s.DoctorStaffId == doctorStaffId && s.DayOfWeek == dayOfWeek && s.IsActive)
            .OrderBy(s => s.StartTime)
            .ToListAsync(ct);

        if (schedules.Count == 0)
        {
            return Array.Empty<AvailableSlotDto>();
        }

        var existing = await _db.Appointments.AsNoTracking()
            .Where(a => a.BranchId == branchId && a.DoctorStaffId == doctorStaffId && a.AppointmentDate == date &&
                        a.Status != "CANCELLED" && a.Status != "NO_SHOW")
            .Select(a => new { a.StartTime, a.EndTime })
            .ToListAsync(ct);

        var slots = new List<AvailableSlotDto>();
        foreach (var sched in schedules)
        {
            var step = Math.Clamp(sched.SlotDurationMinutes, 5, 180);
            var cursor = sched.StartTime;
            while (cursor.AddMinutes(step) <= sched.EndTime)
            {
                var next = cursor.AddMinutes(step);
                var conflict = existing.Any(e => e.StartTime < next && e.EndTime > cursor);
                slots.Add(new AvailableSlotDto(date, cursor, next, !conflict, conflict ? "Booked" : null));
                cursor = next;
            }
        }

        return slots;
    }

    public async Task<Result<OpdAppointmentDto>> BookAppointmentAsync(BookOpdAppointmentCommand cmd, CancellationToken ct = default)
    {
        if (cmd.EndTime <= cmd.StartTime)
            return Result.Failure<OpdAppointmentDto>("validation_error", "EndTime must be after StartTime.");

        var patient = await _patientQueryApi.GetByIdAsync(cmd.PatientId, ct);
        if (patient == null)
            return Result.Failure<OpdAppointmentDto>("not_found", "Patient not found in MPI.");

        var isOnLeave = await _db.DoctorLeaves.AsNoTracking().AnyAsync(
            l => l.BranchId == cmd.BranchId && l.DoctorStaffId == cmd.DoctorStaffId &&
                 l.FromDate <= cmd.AppointmentDate && l.ToDate >= cmd.AppointmentDate, ct);
        if (isOnLeave)
            return Result.Failure<OpdAppointmentDto>("doctor_on_leave", "Doctor is on approved leave on the selected date.");

        var hasOverlap = await _db.Appointments.AsNoTracking().AnyAsync(
            a => a.BranchId == cmd.BranchId &&
                 a.DoctorStaffId == cmd.DoctorStaffId &&
                 a.AppointmentDate == cmd.AppointmentDate &&
                 a.Status != "CANCELLED" && a.Status != "NO_SHOW" &&
                 a.StartTime < cmd.EndTime && a.EndTime > cmd.StartTime, ct);
        if (hasOverlap)
            return Result.Failure<OpdAppointmentDto>("slot_conflict", "The requested time slot overlaps with an existing appointment.");

        var visitType = string.IsNullOrWhiteSpace(cmd.VisitType) ? "NEW" : cmd.VisitType.Trim().ToUpperInvariant();
        var appointment = new OpdAppointment
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            PatientId = cmd.PatientId,
            DoctorStaffId = cmd.DoctorStaffId,
            DepartmentId = cmd.DepartmentId,
            AppointmentDate = cmd.AppointmentDate,
            StartTime = cmd.StartTime,
            EndTime = cmd.EndTime,
            VisitType = visitType,
            Status = cmd.RequirePrepayment ? "PENDING_PAYMENT" : "SCHEDULED",
            ChiefComplaint = cmd.ChiefComplaint?.Trim()
        };
        appointment.MarkBooked();

        _db.Appointments.Add(appointment);
        await _db.SaveChangesAsync(ct);

        // Auto-post itemized OPD consultation charge into the Billing module
        var chargeCode = visitType == "FOLLOW_UP" ? "OPD-FOLLOWUP" : "OPD-CONSULT-GEN";
        var invoiceId = await _billingChargeApi.PostChargeLineAsync(new PostChargeLineRequest(
            OrganizationId: cmd.OrganizationId,
            BranchId: cmd.BranchId,
            PatientId: cmd.PatientId,
            EncounterId: null,
            AppointmentId: appointment.Id,
            DepartmentId: cmd.DepartmentId,
            SourceModule: "OPD",
            SourceReferenceId: appointment.Id,
            ChargeMasterCode: chargeCode,
            Description: $"OPD Consultation ({visitType}) - {cmd.AppointmentDate:yyyy-MM-dd}",
            Quantity: 1m,
            OverrideUnitPrice: cmd.CustomConsultationFee), ct);

        appointment.InvoiceId = invoiceId;
        await _db.SaveChangesAsync(ct);

        return Result.Success(MapAppointment(appointment));
    }

    public async Task<Result<OpdAppointmentDto>> TransitionAppointmentStatusAsync(
        Guid appointmentId,
        string nextStatus,
        bool canConfirmPayment,
        CancellationToken ct = default)
    {
        var appt = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId, ct);
        if (appt == null)
            return Result.Failure<OpdAppointmentDto>("not_found", "Appointment not found.");

        var normalized = nextStatus.Trim().ToUpperInvariant();
        if (appt.Status == "PENDING_PAYMENT" && normalized == "SCHEDULED" && !canConfirmPayment)
            return Result.Failure<OpdAppointmentDto>("forbidden", "Cannot confirm unpaid appointment without billing/reception authorization.");

        if (!appt.TryTransitionTo(normalized, out var error))
            return Result.Failure<OpdAppointmentDto>("invalid_transition", error!);

        await _db.SaveChangesAsync(ct);
        return Result.Success(MapAppointment(appt));
    }

    public async Task<Result<OpdQueueTokenDto>> CheckInAndIssueTokenAsync(CheckInQueueCommand cmd, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (cmd.AppointmentId.HasValue)
        {
            var appt = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == cmd.AppointmentId.Value, ct);
            if (appt == null)
                return Result.Failure<OpdQueueTokenDto>("not_found", "Linked appointment not found.");
            if (appt.Status == "PENDING_PAYMENT")
                return Result.Failure<OpdQueueTokenDto>("payment_required", "Appointment payment must be completed before check-in.");
            if (appt.Status == "SCHEDULED")
            {
                appt.Status = "CHECKED_IN";
            }
        }

        var counter = await _db.QueueCounters.FirstOrDefaultAsync(
            c => c.BranchId == cmd.BranchId && c.DepartmentId == cmd.DepartmentId && c.QueueDate == today, ct);
        if (counter == null)
        {
            counter = new OpdQueueCounter { BranchId = cmd.BranchId, DepartmentId = cmd.DepartmentId, QueueDate = today, LastNumber = 1 };
            _db.QueueCounters.Add(counter);
        }
        else
        {
            counter.LastNumber += 1;
        }

        var token = new OpdQueueToken
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            DepartmentId = cmd.DepartmentId,
            DoctorStaffId = cmd.DoctorStaffId,
            PatientId = cmd.PatientId,
            AppointmentId = cmd.AppointmentId,
            QueueDate = today,
            TokenNumber = $"OPD-{counter.LastNumber:D3}",
            Priority = Math.Clamp(cmd.Priority, 1, 3),
            Status = "WAITING",
            RoomLabel = cmd.RoomLabel?.Trim(),
            IssuedAtUtc = DateTime.UtcNow
        };

        _db.QueueTokens.Add(token);
        await _db.SaveChangesAsync(ct);

        var dto = MapToken(token);
        await _broadcaster.BroadcastQueueUpdatedAsync(dto, ct);
        return Result.Success(dto);
    }

    public async Task<Result<OpdQueueTokenDto>> CallTokenAsync(Guid tokenId, string? roomLabel, CancellationToken ct = default)
    {
        var token = await _db.QueueTokens.FirstOrDefaultAsync(t => t.Id == tokenId, ct);
        if (token == null)
            return Result.Failure<OpdQueueTokenDto>("not_found", "Queue token not found.");

        token.Call(roomLabel);
        if (token.AppointmentId.HasValue)
        {
            var appt = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == token.AppointmentId.Value, ct);
            if (appt != null && (appt.Status == "CHECKED_IN" || appt.Status == "IN_TRIAGE"))
            {
                appt.Status = "IN_CONSULTATION";
            }
        }

        await _db.SaveChangesAsync(ct);

        var dto = MapToken(token);
        await _broadcaster.BroadcastTokenCalledAsync(dto, ct);
        await _broadcaster.BroadcastQueueUpdatedAsync(dto, ct);
        return Result.Success(dto);
    }

    public async Task<Result<OpdQueueTokenDto>> UpdateTokenStatusAsync(Guid tokenId, string status, CancellationToken ct = default)
    {
        var token = await _db.QueueTokens.FirstOrDefaultAsync(t => t.Id == tokenId, ct);
        if (token == null)
            return Result.Failure<OpdQueueTokenDto>("not_found", "Queue token not found.");

        var normalized = status.Trim().ToUpperInvariant();
        if (normalized is not ("WAITING" or "TRIAGED" or "CALLED" or "IN_ROOM" or "SKIPPED" or "COMPLETED"))
            return Result.Failure<OpdQueueTokenDto>("validation_error", $"Unsupported queue token status '{status}'.");

        token.Status = normalized;
        if (normalized == "COMPLETED")
        {
            token.CompletedAtUtc = DateTime.UtcNow;
            if (token.AppointmentId.HasValue)
            {
                var appt = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == token.AppointmentId.Value, ct);
                if (appt != null && appt.Status == "IN_CONSULTATION")
                    appt.Status = "COMPLETED";
            }
        }
        else if (normalized == "TRIAGED" && token.AppointmentId.HasValue)
        {
            var appt = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == token.AppointmentId.Value, ct);
            if (appt != null && appt.Status == "CHECKED_IN")
                appt.Status = "IN_TRIAGE";
        }

        await _db.SaveChangesAsync(ct);

        var dto = MapToken(token);
        await _broadcaster.BroadcastQueueUpdatedAsync(dto, ct);
        return Result.Success(dto);
    }

    public static OpdAppointmentDto MapAppointment(OpdAppointment a) => new(
        a.Id, a.BranchId, a.PatientId, a.DoctorStaffId, a.DepartmentId,
        a.AppointmentDate, a.StartTime, a.EndTime, a.VisitType, a.Status,
        a.ChiefComplaint, a.InvoiceId, a.CreatedAtUtc);

    public static OpdQueueTokenDto MapToken(OpdQueueToken t) => new(
        t.Id, t.BranchId, t.DepartmentId, t.DoctorStaffId, t.PatientId,
        t.AppointmentId, t.QueueDate, t.TokenNumber, t.Priority, t.Status,
        t.RoomLabel, t.IssuedAtUtc, t.CalledAtUtc, t.CompletedAtUtc);
}

public static class OutpatientModuleRegistration
{
    public static IServiceCollection AddOutpatientModule(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<OpdModuleDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", OpdModuleDbContext.Schema));
            options.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });

        services.AddScoped<IOpdQueueBroadcaster, SignalROpdQueueBroadcaster>();
        services.AddScoped<OpdWorkflowService>();
        services.AddScoped<IOpdAppointmentApi>(sp => sp.GetRequiredService<OpdWorkflowService>());
        services.AddScoped<HospitalErp.SharedKernel.Domain.IOutboxEventHandler, OpdInvoicePaidOutboxHandler>();
        return services;
    }
}

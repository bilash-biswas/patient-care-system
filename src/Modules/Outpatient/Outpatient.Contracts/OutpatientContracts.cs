using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Outpatient.Contracts;

public interface IOpdAppointmentApi
{
    Task<OpdAppointmentDto?> GetByIdAsync(Guid appointmentId, CancellationToken ct = default);
    Task<bool> ConfirmPaidAppointmentAsync(Guid appointmentId, CancellationToken ct = default);
}

public sealed record DoctorScheduleDto(
    Guid Id,
    Guid BranchId,
    Guid DoctorStaffId,
    Guid DepartmentId,
    int DayOfWeek,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int SlotDurationMinutes,
    int MaxWalkInsPerSession,
    bool IsActive);

public sealed record DoctorLeaveDto(
    Guid Id,
    Guid BranchId,
    Guid DoctorStaffId,
    DateOnly FromDate,
    DateOnly ToDate,
    string? Reason);

public sealed record AvailableSlotDto(
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    bool IsAvailable,
    string? UnavailableReason = null);

public sealed record OpdAppointmentDto(
    Guid Id,
    Guid BranchId,
    Guid PatientId,
    Guid DoctorStaffId,
    Guid DepartmentId,
    DateOnly AppointmentDate,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string VisitType,
    string Status,
    string? ChiefComplaint,
    Guid? InvoiceId,
    DateTime CreatedAtUtc);

public sealed record OpdQueueTokenDto(
    Guid Id,
    Guid BranchId,
    Guid DepartmentId,
    Guid? DoctorStaffId,
    Guid PatientId,
    Guid? AppointmentId,
    DateOnly QueueDate,
    string TokenNumber,
    int Priority,
    string Status,
    string? RoomLabel,
    DateTime IssuedAtUtc,
    DateTime? CalledAtUtc,
    DateTime? CompletedAtUtc);

public sealed record OpdAppointmentBookedDomainEvent(
    Guid AppointmentId,
    Guid BranchId,
    Guid PatientId,
    Guid DoctorStaffId,
    DateOnly AppointmentDate,
    TimeOnly StartTime) : DomainEventBase;

public sealed record OpdTokenCalledDomainEvent(
    Guid TokenId,
    Guid BranchId,
    Guid DepartmentId,
    Guid PatientId,
    string TokenNumber,
    string? RoomLabel) : DomainEventBase;

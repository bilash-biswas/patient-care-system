using HospitalErp.Modules.Outpatient.Contracts;
using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Outpatient.Module.Domain;

public sealed class DoctorSchedule : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid DoctorStaffId { get; set; }
    public Guid DepartmentId { get; set; }
    public int DayOfWeek { get; set; } // 0 = Sunday .. 6 = Saturday
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int SlotDurationMinutes { get; set; } = 15;
    public int MaxWalkInsPerSession { get; set; } = 5;
    public bool IsActive { get; set; } = true;
}

public sealed class DoctorLeave : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid DoctorStaffId { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public string? Reason { get; set; }
}

public sealed class OpdAppointment : Entity, IBranchScoped
{
    public static readonly IReadOnlySet<string> ActiveStatuses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "PENDING_PAYMENT", "SCHEDULED", "CHECKED_IN", "IN_TRIAGE", "IN_CONSULTATION"
    };

    private static readonly Dictionary<string, HashSet<string>> AllowedTransitions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PENDING_PAYMENT"] = new(StringComparer.OrdinalIgnoreCase) { "SCHEDULED", "CANCELLED" },
        ["SCHEDULED"] = new(StringComparer.OrdinalIgnoreCase) { "CHECKED_IN", "CANCELLED", "NO_SHOW" },
        ["CHECKED_IN"] = new(StringComparer.OrdinalIgnoreCase) { "IN_TRIAGE", "IN_CONSULTATION", "CANCELLED", "NO_SHOW" },
        ["IN_TRIAGE"] = new(StringComparer.OrdinalIgnoreCase) { "IN_CONSULTATION", "CANCELLED" },
        ["IN_CONSULTATION"] = new(StringComparer.OrdinalIgnoreCase) { "COMPLETED" },
        ["COMPLETED"] = new(StringComparer.OrdinalIgnoreCase),
        ["CANCELLED"] = new(StringComparer.OrdinalIgnoreCase),
        ["NO_SHOW"] = new(StringComparer.OrdinalIgnoreCase)
    };

    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PatientId { get; set; }
    public Guid DoctorStaffId { get; set; }
    public Guid DepartmentId { get; set; }
    public DateOnly AppointmentDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public string VisitType { get; set; } = "NEW"; // NEW, FOLLOW_UP, WALK_IN, TELEHEALTH
    public string Status { get; set; } = "SCHEDULED"; // PENDING_PAYMENT, SCHEDULED, CHECKED_IN, IN_TRIAGE, IN_CONSULTATION, COMPLETED, CANCELLED, NO_SHOW
    public string? ChiefComplaint { get; set; }
    public Guid? InvoiceId { get; set; }

    public void MarkBooked()
    {
        RaiseDomainEvent(new OpdAppointmentBookedDomainEvent(Id, BranchId, PatientId, DoctorStaffId, AppointmentDate, StartTime));
    }

    public bool TryTransitionTo(string nextStatus, out string? error)
    {
        var normalized = nextStatus.Trim().ToUpperInvariant();
        if (string.Equals(Status, normalized, StringComparison.OrdinalIgnoreCase))
        {
            error = null;
            return true;
        }

        if (!AllowedTransitions.TryGetValue(Status, out var targets) || !targets.Contains(normalized))
        {
            error = $"Invalid appointment status transition from '{Status}' to '{normalized}'.";
            return false;
        }

        Status = normalized;
        error = null;
        return true;
    }
}

public sealed class OpdQueueToken : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid DepartmentId { get; set; }
    public Guid? DoctorStaffId { get; set; }
    public Guid PatientId { get; set; }
    public Guid? AppointmentId { get; set; }
    public DateOnly QueueDate { get; set; }
    public string TokenNumber { get; set; } = string.Empty;
    public int Priority { get; set; } = 3; // 1 = Emergency, 2 = Priority/Senior, 3 = Normal
    public string Status { get; set; } = "WAITING"; // WAITING, TRIAGED, CALLED, IN_ROOM, SKIPPED, COMPLETED
    public string? RoomLabel { get; set; }
    public DateTime IssuedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CalledAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }

    public void Call(string? roomLabel)
    {
        Status = "CALLED";
        RoomLabel = string.IsNullOrWhiteSpace(roomLabel) ? RoomLabel : roomLabel.Trim();
        CalledAtUtc = DateTime.UtcNow;
        RaiseDomainEvent(new OpdTokenCalledDomainEvent(Id, BranchId, DepartmentId, PatientId, TokenNumber, RoomLabel));
    }
}

public sealed class OpdQueueCounter
{
    public Guid BranchId { get; set; }
    public Guid DepartmentId { get; set; }
    public DateOnly QueueDate { get; set; }
    public int LastNumber { get; set; }
}

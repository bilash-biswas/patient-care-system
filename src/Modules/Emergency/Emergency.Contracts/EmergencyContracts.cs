using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Emergency.Contracts;

public sealed record ErTriageAssessmentDto(
    Guid Id,
    Guid ErVisitId,
    int EsiLevel,
    string ChiefComplaint,
    string? AirwayStatus,
    string? BreathingStatus,
    string? CirculationStatus,
    int? GcsScore,
    decimal? TempC,
    int? HeartRateBpm,
    int? BpSystolic,
    int? BpDiastolic,
    decimal? Spo2Pct,
    int? PainScore,
    Guid? TriagedByUserId,
    DateTime AssessedAtUtc);

public sealed record ErVisitDto(
    Guid Id,
    string VisitNumber,
    Guid BranchId,
    Guid? PatientId,
    string? TemporaryAlias,
    bool IsUnknownPatient,
    Guid? EncounterId,
    string ArrivalMode,
    string ChiefComplaint,
    int? EsiTriageLevel,
    string? AssignedBay,
    Guid? AttendingDoctorId,
    string Status,
    string? Disposition,
    Guid? AdmittedIpdAdmissionId,
    Guid? InvoiceId,
    DateTime ArrivedAtUtc,
    DateTime? TriagedAtUtc,
    DateTime? DispositionAtUtc,
    int WaitMinutes,
    IReadOnlyList<ErTriageAssessmentDto> TriageAssessments);

public sealed record ErTrackingBoardDto(
    DateTime GeneratedAtUtc,
    int TotalActive,
    int Esi1Count,
    int Esi2Count,
    int Esi3Count,
    int Esi4And5Count,
    int UntriagedCount,
    IReadOnlyList<ErVisitDto> Visits);

public sealed record ErPatientArrivedDomainEvent(
    Guid ErVisitId,
    Guid BranchId,
    Guid? PatientId,
    string VisitNumber,
    string ArrivalMode,
    bool IsUnknownPatient) : DomainEventBase;

public sealed record ErTriageAssignedDomainEvent(
    Guid ErVisitId,
    Guid BranchId,
    int EsiLevel,
    string? AssignedBay) : DomainEventBase;

public sealed record ErPatientAdmittedToIpdDomainEvent(
    Guid ErVisitId,
    Guid AdmissionId,
    Guid PatientId) : DomainEventBase;

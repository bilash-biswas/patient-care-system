using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Clinical.Contracts;

public interface IClinicalModuleSeeder
{
    Task SeedAsync(CancellationToken ct = default);
}

public interface IEncounterQueryApi
{
    Task<EncounterSummaryDto?> GetEncounterByIdAsync(Guid encounterId, CancellationToken ct = default);
    Task<IReadOnlyList<EncounterSummaryDto>> GetPatientEncountersAsync(Guid patientId, CancellationToken ct = default);
    Task<IReadOnlyList<VitalsRecordDto>> GetPatientVitalsAsync(Guid patientId, CancellationToken ct = default);
}

public interface IPrescriptionQueryApi
{
    Task<ClinicalPrescriptionDto?> GetPrescriptionByIdAsync(Guid prescriptionId, CancellationToken ct = default);
    Task<IReadOnlyList<ClinicalPrescriptionDto>> GetPatientPrescriptionsAsync(Guid patientId, CancellationToken ct = default);
    Task<bool> MarkDispensedAsync(Guid prescriptionId, bool fullyDispensed, CancellationToken ct = default);
}

public sealed record EncounterSummaryDto(
    Guid Id,
    string EncounterNumber,
    Guid BranchId,
    Guid PatientId,
    Guid? AppointmentId,
    Guid? AdmissionId,
    Guid DepartmentId,
    Guid AttendingDoctorId,
    string EncounterType,
    string Status,
    DateTime StartedAtUtc,
    DateTime? EndedAtUtc);

public sealed record VitalsRecordDto(
    Guid Id,
    Guid EncounterId,
    Guid PatientId,
    decimal? HeightCm,
    decimal? WeightKg,
    decimal? Bmi,
    decimal? TempC,
    int? HeartRateBpm,
    int? RespRate,
    int? BpSystolic,
    int? BpDiastolic,
    decimal? Spo2Pct,
    int? PainScore,
    int? TriageLevel,
    DateTime RecordedAtUtc);

public sealed record NoteAddendumDto(
    Guid Id,
    Guid ClinicalNoteId,
    Guid AuthorUserId,
    string AddendumText,
    DateTime CreatedAtUtc);

public sealed record ClinicalNoteDto(
    Guid Id,
    Guid EncounterId,
    Guid AuthorDoctorId,
    string NoteType,
    string? Subjective,
    string? Objective,
    string? Assessment,
    string? Plan,
    bool IsSigned,
    DateTime? SignedAtUtc,
    Guid? SignedByStaffId,
    IReadOnlyList<NoteAddendumDto> Addenda,
    DateTime CreatedAtUtc);

public sealed record Icd10CodeDto(
    string Code,
    string Description,
    string Category);

public sealed record EncounterDiagnosisDto(
    Guid Id,
    Guid EncounterId,
    string Icd10Code,
    string? Icd10Description,
    string DiagnosisType,
    string? ClinicalNotes);

public sealed record PrescriptionItemDto(
    Guid Id,
    Guid? FormularyItemId,
    string MedicationName,
    string Dosage,
    string Route,
    string Frequency,
    int DurationDays,
    decimal QuantityPrescribed,
    string? Instructions);

public sealed record ClinicalPrescriptionDto(
    Guid Id,
    string PrescriptionNumber,
    Guid BranchId,
    Guid EncounterId,
    Guid PatientId,
    Guid PrescribingDoctorId,
    string Status,
    string? Notes,
    DateTime IssuedAtUtc,
    IReadOnlyList<PrescriptionItemDto> Items);

public sealed record AllergyWarningDto(
    string MedicationName,
    string AllergenSubstance,
    string Severity,
    string? Reaction);

public sealed record IssuedPrescriptionResultDto(
    ClinicalPrescriptionDto Prescription,
    IReadOnlyList<AllergyWarningDto> AllergyWarnings);

public sealed record EncounterDetailDto(
    EncounterSummaryDto Encounter,
    IReadOnlyList<VitalsRecordDto> Vitals,
    IReadOnlyList<ClinicalNoteDto> Notes,
    IReadOnlyList<EncounterDiagnosisDto> Diagnoses,
    IReadOnlyList<ClinicalPrescriptionDto> Prescriptions);

public sealed record EncounterOpenedDomainEvent(
    Guid EncounterId,
    Guid BranchId,
    Guid PatientId,
    string EncounterNumber,
    string EncounterType) : DomainEventBase;

public sealed record ClinicalNoteSignedDomainEvent(
    Guid NoteId,
    Guid EncounterId,
    Guid SignedByStaffId) : DomainEventBase;

public sealed record PrescriptionIssuedDomainEvent(
    Guid PrescriptionId,
    Guid BranchId,
    Guid EncounterId,
    Guid PatientId,
    string PrescriptionNumber,
    int ItemCount) : DomainEventBase;

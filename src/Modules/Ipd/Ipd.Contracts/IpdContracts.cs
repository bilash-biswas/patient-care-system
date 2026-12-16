using HospitalErp.SharedKernel.Domain;
using HospitalErp.SharedKernel.Results;

namespace HospitalErp.Modules.Ipd.Contracts;

public interface IIpdModuleSeeder
{
    Task SeedAsync(CancellationToken ct = default);
}

public interface IIpdAdmissionApi
{
    Task<Result<AdmissionDto>> AdmitPatientAsync(AdmitPatientCommand command, CancellationToken ct = default);
    Task<AdmissionDto?> GetAdmissionByIdAsync(Guid admissionId, CancellationToken ct = default);
}

public interface IDailyBedBillingJob
{
    Task<int> PostDailyBedChargesAsync(DateOnly billingDate, CancellationToken ct = default);
}

public sealed record AdmitPatientCommand(
    Guid OrganizationId,
    Guid BranchId,
    Guid PatientId,
    Guid BedId,
    Guid AdmittingDoctorId,
    Guid? AttendingDoctorId,
    Guid? EncounterId,
    Guid? ErVisitId,
    Guid? DepartmentId,
    string AdmissionType, // ELECTIVE, EMERGENCY, MATERNITY, DAYCARE
    string AdmittingDiagnosis,
    Guid? AdmittedByUserId = null);

public sealed record BedDto(
    Guid Id,
    Guid WardId,
    string WardCode,
    string WardName,
    string BedNumber,
    string BedType,
    decimal EffectiveDailyRate,
    string Status,
    Guid? CurrentAdmissionId);

public sealed record WardDto(
    Guid Id,
    Guid BranchId,
    string Code,
    string Name,
    string WardType,
    string? FloorLabel,
    decimal DefaultDailyRate,
    string? ChargeMasterCode,
    bool IsActive,
    IReadOnlyList<BedDto> Beds);

public sealed record WardCensusDto(
    Guid WardId,
    string WardCode,
    string WardName,
    string WardType,
    int TotalBeds,
    int OccupiedBeds,
    int AvailableBeds,
    int CleaningBeds,
    int MaintenanceBeds,
    decimal OccupancyRatePct);

public sealed record BedTransferDto(
    Guid Id,
    Guid AdmissionId,
    Guid? FromWardId,
    Guid? FromBedId,
    Guid ToWardId,
    Guid ToBedId,
    string Reason,
    DateTime TransferredAtUtc);

public sealed record MarAdministrationDto(
    Guid Id,
    Guid AdmissionId,
    Guid PatientId,
    Guid? PrescriptionId,
    string MedicationName,
    string Dosage,
    string Route,
    DateTime ScheduledTimeUtc,
    DateTime? AdministeredAtUtc,
    string Status,
    Guid? AdministeredByUserId,
    string? ClinicalNotes);

public sealed record NursingNoteDto(
    Guid Id,
    Guid AdmissionId,
    Guid NurseUserId,
    string Shift,
    string Category,
    string NoteText,
    DateTime RecordedAtUtc);

public sealed record DischargeSummaryDto(
    Guid Id,
    Guid AdmissionId,
    Guid SignedByDoctorId,
    string Disposition,
    string FinalDiagnosis,
    string HospitalCourseSummary,
    string? DischargeMedications,
    string? FollowUpInstructions,
    DateTime SignedAtUtc);

public sealed record AdmissionDto(
    Guid Id,
    string AdmissionNumber,
    Guid BranchId,
    Guid PatientId,
    Guid? EncounterId,
    Guid? ErVisitId,
    Guid AdmittingDoctorId,
    Guid AttendingDoctorId,
    Guid CurrentWardId,
    Guid CurrentBedId,
    string? CurrentWardName,
    string? CurrentBedNumber,
    string AdmissionType,
    string Status,
    string AdmittingDiagnosis,
    Guid? InvoiceId,
    DateTime AdmittedAtUtc,
    DateTime? DischargedAtUtc,
    IReadOnlyList<BedTransferDto> Transfers,
    IReadOnlyList<MarAdministrationDto> MarEntries,
    IReadOnlyList<NursingNoteDto> NursingNotes,
    DischargeSummaryDto? DischargeSummary);

public sealed record PatientAdmittedDomainEvent(
    Guid AdmissionId,
    Guid BranchId,
    Guid PatientId,
    Guid WardId,
    Guid BedId,
    string AdmissionNumber,
    string AdmissionType) : DomainEventBase;

public sealed record BedTransferredDomainEvent(
    Guid AdmissionId,
    Guid BranchId,
    Guid PatientId,
    Guid FromBedId,
    Guid ToBedId) : DomainEventBase;

public sealed record MedicationAdministeredDomainEvent(
    Guid MarId,
    Guid AdmissionId,
    Guid PatientId,
    string MedicationName,
    string Status) : DomainEventBase;

public sealed record PatientDischargedDomainEvent(
    Guid AdmissionId,
    Guid BranchId,
    Guid PatientId,
    string AdmissionNumber,
    string Disposition) : DomainEventBase;

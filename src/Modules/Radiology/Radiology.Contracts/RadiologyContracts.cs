using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Radiology.Contracts;

public interface IRadiologyModuleSeeder
{
    Task SeedAsync(CancellationToken ct = default);
}

public interface IRadiologyQueryApi
{
    Task<IReadOnlyList<RadiologyOrderDto>> GetPatientOrdersAsync(Guid patientId, CancellationToken ct = default);
}

public sealed record RadiologyProcedureDto(
    Guid Id,
    Guid OrganizationId,
    string ProcedureCode,
    string Name,
    string Modality,
    string BodyPart,
    string? CptCode,
    decimal DefaultPrice,
    int TurnaroundHours,
    bool IsActive);

public sealed record DicomStudyLinkDto(
    Guid Id,
    Guid RadiologyOrderId,
    string StudyInstanceUid,
    string? OrthancStudyId,
    string Modality,
    int SeriesCount,
    int InstanceCount,
    string ViewerUrl,
    DateTime AcquiredAtUtc);

public sealed record RadiologyReportDto(
    Guid Id,
    Guid RadiologyOrderId,
    int Version,
    bool IsCurrent,
    string Findings,
    string Impression,
    bool IsCriticalFinding,
    string Status,
    Guid AuthorRadiologistId,
    Guid? FinalizedByRadiologistId,
    DateTime? FinalizedAtUtc,
    string? AddendumReason,
    DateTime CreatedAtUtc);

public sealed record RadiologyOrderDto(
    Guid Id,
    string OrderNumber,
    string AccessionNumber,
    Guid BranchId,
    Guid PatientId,
    Guid? EncounterId,
    Guid OrderingDoctorId,
    Guid ProcedureId,
    string ProcedureCode,
    string ProcedureName,
    string Modality,
    string Priority,
    string? ClinicalIndication,
    string Status,
    DateTime? ScheduledAtUtc,
    Guid? InvoiceId,
    DateTime OrderedAtUtc,
    DicomStudyLinkDto? Study,
    RadiologyReportDto? CurrentReport,
    IReadOnlyList<RadiologyReportDto> ReportHistory);

public sealed record RadiologyOrderCreatedDomainEvent(
    Guid RadiologyOrderId,
    Guid BranchId,
    Guid PatientId,
    string OrderNumber,
    string AccessionNumber,
    string Modality,
    string Priority) : DomainEventBase;

public sealed record DicomStudyAttachedDomainEvent(
    Guid RadiologyOrderId,
    Guid BranchId,
    Guid PatientId,
    string StudyInstanceUid,
    string ViewerUrl) : DomainEventBase;

public sealed record RadiologyReportFinalizedDomainEvent(
    Guid RadiologyOrderId,
    Guid ReportId,
    Guid PatientId,
    string OrderNumber,
    bool IsCriticalFinding,
    Guid FinalizedByRadiologistId) : DomainEventBase;

public sealed record CriticalRadiologyFindingDomainEvent(
    Guid RadiologyOrderId,
    Guid ReportId,
    Guid BranchId,
    Guid PatientId,
    string OrderNumber,
    string ProcedureName,
    string Impression) : DomainEventBase;

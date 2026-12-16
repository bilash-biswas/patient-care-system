using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Laboratory.Contracts;

public interface ILabModuleSeeder
{
    Task SeedAsync(CancellationToken ct = default);
}

public interface ILabQueryApi
{
    Task<IReadOnlyList<LabOrderDto>> GetPatientLabOrdersAsync(Guid patientId, CancellationToken ct = default);
}

public sealed record LabReferenceRangeDto(
    Guid Id,
    string Gender,
    int MinAgeDays,
    int MaxAgeDays,
    decimal? NormalLow,
    decimal? NormalHigh,
    decimal? CriticalLow,
    decimal? CriticalHigh,
    string? DisplayText);

public sealed record LabTestCatalogItemDto(
    Guid Id,
    Guid OrganizationId,
    string TestCode,
    string Name,
    string Department,
    string SampleType,
    string? LoincCode,
    string? ChargeMasterCode,
    decimal DefaultPrice,
    int TurnaroundHours,
    string Unit,
    bool IsActive,
    IReadOnlyList<LabReferenceRangeDto> ReferenceRanges);

public sealed record LabSampleDto(
    Guid Id,
    Guid LabOrderId,
    string Barcode,
    string SampleType,
    string Status,
    Guid? CollectedByUserId,
    DateTime CollectedAtUtc,
    Guid? ReceivedByUserId,
    DateTime? ReceivedAtUtc,
    string? RejectionReason);

public sealed record LabResultDto(
    Guid Id,
    Guid LabOrderItemId,
    int Version,
    bool IsCurrent,
    decimal? NumericValue,
    string? TextValue,
    string Unit,
    string ReferenceRangeText,
    string Flag,
    bool IsVerified,
    Guid? EnteredByUserId,
    DateTime EnteredAtUtc,
    Guid? VerifiedByUserId,
    DateTime? VerifiedAtUtc,
    string? AmendmentReason);

public sealed record LabOrderItemDto(
    Guid Id,
    Guid LabTestCatalogItemId,
    string TestCode,
    string TestName,
    string Unit,
    string Status,
    LabResultDto? CurrentResult,
    IReadOnlyList<LabResultDto> ResultHistory);

public sealed record LabOrderDto(
    Guid Id,
    string OrderNumber,
    Guid BranchId,
    Guid PatientId,
    Guid? EncounterId,
    Guid OrderingDoctorId,
    Guid? DepartmentId,
    string Priority,
    string Status,
    Guid? InvoiceId,
    string? ClinicalIndication,
    DateTime OrderedAtUtc,
    IReadOnlyList<LabOrderItemDto> Items,
    IReadOnlyList<LabSampleDto> Samples);

public sealed record LabOrderCreatedDomainEvent(
    Guid LabOrderId,
    Guid BranchId,
    Guid PatientId,
    Guid? EncounterId,
    string OrderNumber,
    string Priority) : DomainEventBase;

public sealed record LabResultVerifiedDomainEvent(
    Guid LabOrderId,
    Guid LabOrderItemId,
    Guid LabResultId,
    Guid PatientId,
    string TestCode,
    string Flag,
    Guid VerifiedByUserId) : DomainEventBase;

public sealed record CriticalLabValueDomainEvent(
    Guid LabOrderId,
    Guid LabOrderItemId,
    Guid BranchId,
    Guid PatientId,
    string TestCode,
    string TestName,
    string ValueDisplay,
    string Flag) : DomainEventBase;

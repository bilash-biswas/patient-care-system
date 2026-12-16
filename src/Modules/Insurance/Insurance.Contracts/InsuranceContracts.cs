using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Insurance.Contracts;

public interface IInsuranceModuleSeeder
{
    Task SeedAsync(CancellationToken ct = default);
}

public sealed record InsurancePayerDto(
    Guid Id,
    Guid OrganizationId,
    string PayerCode,
    string Name,
    string PayerType,
    decimal DefaultCoPayPct,
    int ClaimSubmissionDays,
    string? ContactEmail,
    bool IsActive);

public sealed record PatientPolicyDto(
    Guid Id,
    Guid PatientId,
    Guid PayerId,
    string PayerName,
    string PolicyNumber,
    string MemberId,
    string? GroupNumber,
    decimal CoverageLimit,
    decimal CoPayPct,
    DateOnly EffectiveFrom,
    DateOnly EffectiveTo,
    bool IsPrimary,
    bool IsActive);

public sealed record PreAuthorizationDto(
    Guid Id,
    string PreAuthNumber,
    Guid BranchId,
    Guid PatientId,
    Guid PolicyId,
    Guid? EncounterId,
    Guid? AdmissionId,
    string ProcedureSummary,
    decimal EstimatedAmount,
    decimal? ApprovedAmount,
    string Status,
    string? ExternalAuthCode,
    string? DecisionNotes,
    DateTime RequestedAtUtc,
    DateTime? DecidedAtUtc);

public sealed record InsuranceClaimDto(
    Guid Id,
    string ClaimNumber,
    Guid BranchId,
    Guid PatientId,
    Guid PolicyId,
    Guid PayerId,
    Guid InvoiceId,
    Guid? PreAuthId,
    string? PrimaryIcd10Code,
    decimal ClaimedAmount,
    decimal PatientCoPayAmount,
    decimal ApprovedAmount,
    decimal SettledAmount,
    decimal WriteOffAmount,
    string Status,
    string? DenialReason,
    string? RemittanceRef,
    Guid? GlJournalEntryId,
    DateTime SubmittedAtUtc,
    DateTime? SettledAtUtc);

public sealed record PreAuthDecidedDomainEvent(
    Guid PreAuthId,
    Guid BranchId,
    Guid PatientId,
    string PreAuthNumber,
    string Status,
    decimal? ApprovedAmount) : DomainEventBase;

public sealed record InsuranceClaimSubmittedDomainEvent(
    Guid ClaimId,
    Guid BranchId,
    Guid PatientId,
    string ClaimNumber,
    decimal ClaimedAmount) : DomainEventBase;

public sealed record InsuranceClaimSettledDomainEvent(
    Guid ClaimId,
    Guid BranchId,
    Guid PatientId,
    string ClaimNumber,
    decimal SettledAmount,
    string Status) : DomainEventBase;

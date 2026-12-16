using HospitalErp.Modules.Insurance.Contracts;
using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Insurance.Module.Domain;

public sealed class InsurancePayer : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public string PayerCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string PayerType { get; set; } = "INSURER"; // INSURER, TPA, CORPORATE, GOVERNMENT
    public decimal DefaultCoPayPct { get; set; } = 10m;
    public int ClaimSubmissionDays { get; set; } = 90;
    public string? ContactEmail { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class PatientInsurancePolicy : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public Guid PatientId { get; set; }
    public Guid PayerId { get; set; }
    public string PolicyNumber { get; set; } = string.Empty;
    public string MemberId { get; set; } = string.Empty;
    public string? GroupNumber { get; set; }
    public decimal CoverageLimit { get; set; } = 100000m;
    public decimal CoPayPct { get; set; } = 10m;
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly EffectiveTo { get; set; }
    public bool IsPrimary { get; set; } = true;
    public bool IsActive { get; set; } = true;

    public InsurancePayer Payer { get; set; } = null!;

    public bool IsValidOn(DateOnly date) => IsActive && date >= EffectiveFrom && date <= EffectiveTo;
}

public sealed class PreAuthorizationRequest : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string PreAuthNumber { get; set; } = string.Empty;
    public Guid PatientId { get; set; }
    public Guid PolicyId { get; set; }
    public Guid? EncounterId { get; set; }
    public Guid? AdmissionId { get; set; }
    public string ProcedureSummary { get; set; } = string.Empty;
    public decimal EstimatedAmount { get; set; }
    public decimal? ApprovedAmount { get; set; }
    public string Status { get; set; } = "PENDING"; // PENDING, APPROVED, PARTIALLY_APPROVED, DENIED
    public string? ExternalAuthCode { get; set; }
    public string? DecisionNotes { get; set; }
    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? DecidedAtUtc { get; set; }

    public void Decide(string status, decimal? approvedAmount, string? authCode, string? notes)
    {
        Status = status;
        ApprovedAmount = approvedAmount;
        ExternalAuthCode = authCode?.Trim();
        DecisionNotes = notes?.Trim();
        DecidedAtUtc = DateTime.UtcNow;
        RaiseDomainEvent(new PreAuthDecidedDomainEvent(Id, BranchId, PatientId, PreAuthNumber, Status, ApprovedAmount));
    }
}

public sealed class InsuranceClaim : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string ClaimNumber { get; set; } = string.Empty;
    public Guid PatientId { get; set; }
    public Guid PolicyId { get; set; }
    public Guid PayerId { get; set; }
    public Guid InvoiceId { get; set; }
    public Guid? PreAuthId { get; set; }
    public string? PrimaryIcd10Code { get; set; }
    public decimal ClaimedAmount { get; set; }
    public decimal PatientCoPayAmount { get; set; }
    public decimal ApprovedAmount { get; set; }
    public decimal SettledAmount { get; set; }
    public decimal WriteOffAmount { get; set; }
    public string Status { get; set; } = "SUBMITTED"; // SUBMITTED, UNDER_REVIEW, PARTIALLY_SETTLED, SETTLED, DENIED, APPEALED
    public string? DenialReason { get; set; }
    public string? RemittanceRef { get; set; }
    public Guid? GlJournalEntryId { get; set; }
    public DateTime SubmittedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? SettledAtUtc { get; set; }

    public void MarkSubmitted()
    {
        RaiseDomainEvent(new InsuranceClaimSubmittedDomainEvent(Id, BranchId, PatientId, ClaimNumber, ClaimedAmount));
    }

    public void MarkSettled(decimal approvedAmount, decimal settledAmount, decimal writeOffAmount, string? remittanceRef, string? denialReason)
    {
        ApprovedAmount = approvedAmount;
        SettledAmount = settledAmount;
        WriteOffAmount = writeOffAmount;
        RemittanceRef = remittanceRef?.Trim();
        DenialReason = denialReason?.Trim();
        SettledAtUtc = DateTime.UtcNow;

        if (settledAmount <= 0m && !string.IsNullOrWhiteSpace(denialReason))
            Status = "DENIED";
        else if (settledAmount + writeOffAmount >= ClaimedAmount)
            Status = "SETTLED";
        else
            Status = "PARTIALLY_SETTLED";

        RaiseDomainEvent(new InsuranceClaimSettledDomainEvent(Id, BranchId, PatientId, ClaimNumber, SettledAmount, Status));
    }
}

public sealed class InsuranceSequenceCounter
{
    public Guid OrganizationId { get; set; }
    public string Prefix { get; set; } = "CLM";
    public int Year { get; set; }
    public long LastValue { get; set; }
}

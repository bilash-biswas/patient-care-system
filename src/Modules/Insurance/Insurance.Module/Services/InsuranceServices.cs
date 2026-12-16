using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Finance.Contracts;
using HospitalErp.Modules.Insurance.Contracts;
using HospitalErp.Modules.Insurance.Module.Data;
using HospitalErp.Modules.Insurance.Module.Domain;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalErp.Modules.Insurance.Module.Services;

public sealed class InsuranceModuleSeeder : IInsuranceModuleSeeder
{
    private readonly InsuranceModuleDbContext _db;

    public InsuranceModuleSeeder(InsuranceModuleDbContext db) => _db = db;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var orgId = HttpExecutionContext.DefaultOrganizationId;
        var payers = new (string Code, string Name, string Type, decimal CoPay, int Days, string Email)[]
        {
            ("PAY-BCBS", "BlueCross National Insurance", "INSURER", 10m, 90, "claims@bcbs.example"),
            ("PAY-AETNA", "Aetna Corporate Health Plans", "INSURER", 15m, 60, "tpa@aetna.example"),
            ("PAY-GOV-MED", "National Health Coverage TPA", "GOVERNMENT", 0m, 120, "govhealth@tpa.example")
        };

        foreach (var p in payers)
        {
            var exists = await _db.Payers.IgnoreQueryFilters()
                .AnyAsync(x => x.OrganizationId == orgId && x.PayerCode == p.Code, ct);
            if (!exists)
            {
                _db.Payers.Add(new InsurancePayer
                {
                    OrganizationId = orgId,
                    PayerCode = p.Code,
                    Name = p.Name,
                    PayerType = p.Type,
                    DefaultCoPayPct = p.CoPay,
                    ClaimSubmissionDays = p.Days,
                    ContactEmail = p.Email,
                    IsActive = true
                });
            }
        }

        await _db.SaveChangesAsync(ct);
    }
}

public sealed record SubmitClaimCommand(
    Guid OrganizationId,
    Guid BranchId,
    Guid PatientId,
    Guid PolicyId,
    Guid InvoiceId,
    Guid? PreAuthId,
    string? PrimaryIcd10Code,
    decimal TotalInvoiceAmount,
    Guid? ActorUserId = null);

public sealed record SettleClaimCommand(
    Guid ClaimId,
    decimal ApprovedAmount,
    decimal SettledAmount,
    decimal WriteOffAmount,
    string? RemittanceRef,
    string? DenialReason,
    Guid? ActorUserId = null);

public sealed class InsuranceWorkflowService
{
    private readonly InsuranceModuleDbContext _db;
    private readonly IPatientQueryApi _patientQueryApi;
    private readonly IFinanceGlApi _financeGlApi;

    public InsuranceWorkflowService(
        InsuranceModuleDbContext db,
        IPatientQueryApi patientQueryApi,
        IFinanceGlApi financeGlApi)
    {
        _db = db;
        _patientQueryApi = patientQueryApi;
        _financeGlApi = financeGlApi;
    }

    public async Task<string> NextNumberAsync(Guid organizationId, string prefix, CancellationToken ct = default)
    {
        var year = DateTime.UtcNow.Year;
        var norm = prefix.Trim().ToUpperInvariant();
        var counter = await _db.SequenceCounters.FirstOrDefaultAsync(
            c => c.OrganizationId == organizationId && c.Prefix == norm && c.Year == year, ct);

        if (counter == null)
        {
            counter = new InsuranceSequenceCounter { OrganizationId = organizationId, Prefix = norm, Year = year, LastValue = 1 };
            _db.SequenceCounters.Add(counter);
        }
        else
        {
            counter.LastValue += 1;
        }

        await _db.SaveChangesAsync(ct);
        return $"{norm}-{year}-{counter.LastValue:D6}";
    }

    public async Task<Result<PreAuthorizationDto>> RequestPreAuthAsync(
        Guid orgId, Guid branchId, Guid patientId, Guid policyId, Guid? encounterId, Guid? admissionId,
        string procedureSummary, decimal estimatedAmount, CancellationToken ct = default)
    {
        var policy = await _db.PatientPolicies.AsNoTracking().FirstOrDefaultAsync(p => p.Id == policyId && p.PatientId == patientId, ct);
        if (policy == null) return Result.Failure<PreAuthorizationDto>("policy_not_found", "Patient insurance policy not found.");
        if (!policy.IsValidOn(DateOnly.FromDateTime(DateTime.UtcNow)))
            return Result.Failure<PreAuthorizationDto>("policy_expired", "Patient insurance policy is expired or inactive.");

        var number = await NextNumberAsync(orgId, "PA", ct);
        var pa = new PreAuthorizationRequest
        {
            OrganizationId = orgId,
            BranchId = branchId,
            PreAuthNumber = number,
            PatientId = patientId,
            PolicyId = policyId,
            EncounterId = encounterId,
            AdmissionId = admissionId,
            ProcedureSummary = procedureSummary.Trim(),
            EstimatedAmount = estimatedAmount,
            Status = "PENDING",
            RequestedAtUtc = DateTime.UtcNow
        };
        _db.PreAuthorizations.Add(pa);
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapPreAuth(pa));
    }

    public async Task<Result<PreAuthorizationDto>> DecidePreAuthAsync(
        Guid preAuthId, string decisionStatus, decimal? approvedAmount, string? authCode, string? notes, CancellationToken ct = default)
    {
        var pa = await _db.PreAuthorizations.FirstOrDefaultAsync(p => p.Id == preAuthId, ct);
        if (pa == null) return Result.Failure<PreAuthorizationDto>("not_found", "Pre-authorization request not found.");

        var norm = decisionStatus.Trim().ToUpperInvariant();
        if (norm is not ("APPROVED" or "PARTIALLY_APPROVED" or "DENIED"))
            return Result.Failure<PreAuthorizationDto>("validation_error", "Decision must be APPROVED, PARTIALLY_APPROVED, or DENIED.");

        pa.Decide(norm, approvedAmount, authCode, notes);
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapPreAuth(pa));
    }

    public async Task<Result<InsuranceClaimDto>> SubmitClaimAsync(SubmitClaimCommand cmd, CancellationToken ct = default)
    {
        if (cmd.TotalInvoiceAmount <= 0m)
            return Result.Failure<InsuranceClaimDto>("validation_error", "TotalInvoiceAmount must be greater than zero.");

        var patient = await _patientQueryApi.GetByIdAsync(cmd.PatientId, ct);
        if (patient == null) return Result.Failure<InsuranceClaimDto>("not_found", "Patient not found in MPI.");

        var policy = await _db.PatientPolicies.AsNoTracking().Include(p => p.Payer)
            .FirstOrDefaultAsync(p => p.Id == cmd.PolicyId && p.PatientId == cmd.PatientId, ct);
        if (policy == null) return Result.Failure<InsuranceClaimDto>("policy_not_found", "Patient insurance policy not found.");
        if (!policy.IsValidOn(DateOnly.FromDateTime(DateTime.UtcNow)))
            return Result.Failure<InsuranceClaimDto>("policy_expired", "Insurance policy is expired or inactive.");

        var coPay = decimal.Round(cmd.TotalInvoiceAmount * (policy.CoPayPct / 100m), 2, MidpointRounding.AwayFromZero);
        var claimed = Math.Min(policy.CoverageLimit, Math.Max(0m, cmd.TotalInvoiceAmount - coPay));
        if (claimed <= 0m)
            return Result.Failure<InsuranceClaimDto>("validation_error", "Computed claimable amount is zero.");

        var claimNumber = await NextNumberAsync(cmd.OrganizationId, "CLM", ct);
        var claim = new InsuranceClaim
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            ClaimNumber = claimNumber,
            PatientId = cmd.PatientId,
            PolicyId = policy.Id,
            PayerId = policy.PayerId,
            InvoiceId = cmd.InvoiceId,
            PreAuthId = cmd.PreAuthId,
            PrimaryIcd10Code = cmd.PrimaryIcd10Code?.Trim().ToUpperInvariant(),
            ClaimedAmount = claimed,
            PatientCoPayAmount = coPay,
            Status = "SUBMITTED",
            SubmittedAtUtc = DateTime.UtcNow
        };
        claim.MarkSubmitted();

        _db.Claims.Add(claim);
        await _db.SaveChangesAsync(ct);

        // Post accrual journal: DR 1120 Insurance Receivable / CR 1100 Patient Accounts Receivable
        await _financeGlApi.PostJournalEntryAsync(new PostJournalEntryCommand(
            OrganizationId: cmd.OrganizationId,
            BranchId: cmd.BranchId,
            EntryDate: DateOnly.FromDateTime(DateTime.UtcNow),
            SourceModule: "INSURANCE",
            SourceReferenceId: claim.Id,
            Memo: $"Insurance Claim Submitted {claimNumber} ({policy.Payer.Name})",
            IdempotencyKey: $"CLM-SUBMIT-{claim.Id:N}",
            Lines: new[]
            {
                new JournalLineInput("1120", claimed, 0m, $"TPA Receivable {claimNumber}"),
                new JournalLineInput("1100", 0m, claimed, $"Reclassify Patient AR {claimNumber}")
            },
            PostedByUserId: cmd.ActorUserId), ct);

        return Result.Success(MapClaim(claim));
    }

    public async Task<Result<InsuranceClaimDto>> SettleClaimAsync(SettleClaimCommand cmd, CancellationToken ct = default)
    {
        var claim = await _db.Claims.FirstOrDefaultAsync(c => c.Id == cmd.ClaimId, ct);
        if (claim == null) return Result.Failure<InsuranceClaimDto>("not_found", "Insurance claim not found.");
        if (claim.Status == "SETTLED")
            return Result.Failure<InsuranceClaimDto>("already_settled", "Insurance claim is already settled.");

        if (cmd.SettledAmount < 0m || cmd.WriteOffAmount < 0m)
            return Result.Failure<InsuranceClaimDto>("validation_error", "Amounts cannot be negative.");

        claim.MarkSettled(cmd.ApprovedAmount, cmd.SettledAmount, cmd.WriteOffAmount, cmd.RemittanceRef, cmd.DenialReason);

        var totalCreditAr = cmd.SettledAmount + cmd.WriteOffAmount;
        if (totalCreditAr > 0m)
        {
            var glLines = new List<JournalLineInput>();
            if (cmd.SettledAmount > 0m)
                glLines.Add(new JournalLineInput("1000", cmd.SettledAmount, 0m, $"TPA Cash Remittance {claim.ClaimNumber}"));
            if (cmd.WriteOffAmount > 0m)
                glLines.Add(new JournalLineInput("5200", cmd.WriteOffAmount, 0m, $"Insurance Contractual Adjustment {claim.ClaimNumber}"));
            glLines.Add(new JournalLineInput("1120", 0m, totalCreditAr, $"Settle Insurance Receivable {claim.ClaimNumber}"));

            var glRes = await _financeGlApi.PostJournalEntryAsync(new PostJournalEntryCommand(
                OrganizationId: claim.OrganizationId,
                BranchId: claim.BranchId,
                EntryDate: DateOnly.FromDateTime(DateTime.UtcNow),
                SourceModule: "INSURANCE",
                SourceReferenceId: claim.Id,
                Memo: $"TPA Settlement {claim.ClaimNumber} (Ref: {cmd.RemittanceRef ?? "N/A"})",
                IdempotencyKey: $"CLM-SETTLE-{claim.Id:N}-{claim.SettledAmount:0.00}",
                Lines: glLines,
                PostedByUserId: cmd.ActorUserId), ct);

            if (glRes.IsSuccess)
            {
                claim.GlJournalEntryId = glRes.Value!.Id;
            }
        }

        await _db.SaveChangesAsync(ct);
        return Result.Success(MapClaim(claim));
    }

    public static InsurancePayerDto MapPayer(InsurancePayer p) => new(
        p.Id, p.OrganizationId, p.PayerCode, p.Name, p.PayerType, p.DefaultCoPayPct,
        p.ClaimSubmissionDays, p.ContactEmail, p.IsActive);

    public static PatientPolicyDto MapPolicy(PatientInsurancePolicy p) => new(
        p.Id, p.PatientId, p.PayerId, p.Payer?.Name ?? "-", p.PolicyNumber, p.MemberId,
        p.GroupNumber, p.CoverageLimit, p.CoPayPct, p.EffectiveFrom, p.EffectiveTo, p.IsPrimary, p.IsActive);

    public static PreAuthorizationDto MapPreAuth(PreAuthorizationRequest pa) => new(
        pa.Id, pa.PreAuthNumber, pa.BranchId, pa.PatientId, pa.PolicyId, pa.EncounterId,
        pa.AdmissionId, pa.ProcedureSummary, pa.EstimatedAmount, pa.ApprovedAmount,
        pa.Status, pa.ExternalAuthCode, pa.DecisionNotes, pa.RequestedAtUtc, pa.DecidedAtUtc);

    public static InsuranceClaimDto MapClaim(InsuranceClaim c) => new(
        c.Id, c.ClaimNumber, c.BranchId, c.PatientId, c.PolicyId, c.PayerId, c.InvoiceId,
        c.PreAuthId, c.PrimaryIcd10Code, c.ClaimedAmount, c.PatientCoPayAmount,
        c.ApprovedAmount, c.SettledAmount, c.WriteOffAmount, c.Status, c.DenialReason,
        c.RemittanceRef, c.GlJournalEntryId, c.SubmittedAtUtc, c.SettledAtUtc);
}

public static class InsuranceModuleRegistration
{
    public static IServiceCollection AddInsuranceModule(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<InsuranceModuleDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", InsuranceModuleDbContext.Schema));
            options.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });

        services.AddScoped<IInsuranceModuleSeeder, InsuranceModuleSeeder>();
        services.AddScoped<InsuranceWorkflowService>();
        return services;
    }
}

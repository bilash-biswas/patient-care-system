using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Billing.Contracts;
using HospitalErp.Modules.Ipd.Contracts;
using HospitalErp.Modules.Ipd.Module.Data;
using HospitalErp.Modules.Ipd.Module.Domain;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HospitalErp.Modules.Ipd.Module.Services;

public sealed class IpdModuleSeeder : IIpdModuleSeeder
{
    public static readonly Guid DefaultBranchId = Guid.Parse("01900000-0000-7000-8000-000000000010");
    private readonly IpdModuleDbContext _db;

    public IpdModuleSeeder(IpdModuleDbContext db) => _db = db;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var orgId = HttpExecutionContext.DefaultOrganizationId;

        await EnsureWardAsync(orgId, DefaultBranchId, "WARD-GEN-M", "General Medical Ward", "GENERAL", "Floor 2", 120.00m, "BED-GEN-DAILY",
            new[] { ("GEN-101", "STANDARD"), ("GEN-102", "STANDARD"), ("GEN-103", "STANDARD"), ("GEN-104", "STANDARD") }, ct);

        await EnsureWardAsync(orgId, DefaultBranchId, "WARD-ICU", "Intensive Care Unit (ICU)", "ICU", "Floor 3", 450.00m, "BED-ICU-DAILY",
            new[] { ("ICU-01", "ICU_VENTILATOR"), ("ICU-02", "ICU_VENTILATOR") }, ct);

        await EnsureWardAsync(orgId, DefaultBranchId, "WARD-PVT", "Private Patient Suites", "PRIVATE", "Floor 4", 280.00m, "BED-GEN-DAILY",
            new[] { ("PVT-201", "STANDARD"), ("PVT-202", "STANDARD") }, ct);

        await _db.SaveChangesAsync(ct);
    }

    private async Task EnsureWardAsync(
        Guid orgId, Guid branchId, string code, string name, string wardType, string floor,
        decimal dailyRate, string chargeCode, (string BedNo, string BedType)[] beds, CancellationToken ct)
    {
        var ward = await _db.Wards.IgnoreQueryFilters()
            .Include(w => w.Beds)
            .FirstOrDefaultAsync(w => w.BranchId == branchId && w.Code == code, ct);

        if (ward == null)
        {
            ward = new Ward
            {
                OrganizationId = orgId,
                BranchId = branchId,
                Code = code,
                Name = name,
                WardType = wardType,
                FloorLabel = floor,
                DefaultDailyRate = dailyRate,
                ChargeMasterCode = chargeCode,
                IsActive = true
            };
            _db.Wards.Add(ward);
        }

        foreach (var (bedNo, bedType) in beds)
        {
            if (!ward.Beds.Any(b => b.BedNumber == bedNo))
            {
                ward.Beds.Add(new Bed
                {
                    OrganizationId = orgId,
                    BranchId = branchId,
                    WardId = ward.Id,
                    BedNumber = bedNo,
                    BedType = bedType,
                    Status = "AVAILABLE"
                });
            }
        }
    }
}

public sealed record RecordMarCommand(
    Guid OrganizationId,
    Guid BranchId,
    Guid AdmissionId,
    Guid? PrescriptionId,
    string MedicationName,
    string Dosage,
    string Route,
    DateTime ScheduledTimeUtc,
    string Status,
    Guid? AdministeredByUserId,
    string? ClinicalNotes);

public sealed record DischargePatientCommand(
    Guid AdmissionId,
    Guid SignedByDoctorId,
    string Disposition,
    string FinalDiagnosis,
    string HospitalCourseSummary,
    string? DischargeMedications,
    string? FollowUpInstructions);

public sealed class IpdWorkflowService : IIpdAdmissionApi, IDailyBedBillingJob
{
    private readonly IpdModuleDbContext _db;
    private readonly IPatientQueryApi _patientQueryApi;
    private readonly IBillingChargeApi _billingChargeApi;
    private readonly ILogger<IpdWorkflowService> _logger;

    public IpdWorkflowService(
        IpdModuleDbContext db,
        IPatientQueryApi patientQueryApi,
        IBillingChargeApi billingChargeApi,
        ILogger<IpdWorkflowService> logger)
    {
        _db = db;
        _patientQueryApi = patientQueryApi;
        _billingChargeApi = billingChargeApi;
        _logger = logger;
    }

    public async Task<string> NextNumberAsync(Guid organizationId, string prefix, CancellationToken ct = default)
    {
        var year = DateTime.UtcNow.Year;
        var norm = prefix.Trim().ToUpperInvariant();
        var counter = await _db.SequenceCounters.FirstOrDefaultAsync(
            c => c.OrganizationId == organizationId && c.Prefix == norm && c.Year == year, ct);

        if (counter == null)
        {
            counter = new IpdSequenceCounter { OrganizationId = organizationId, Prefix = norm, Year = year, LastValue = 1 };
            _db.SequenceCounters.Add(counter);
        }
        else
        {
            counter.LastValue += 1;
        }

        await _db.SaveChangesAsync(ct);
        return $"{norm}-{year}-{counter.LastValue:D6}";
    }

    public async Task<AdmissionDto?> GetAdmissionByIdAsync(Guid admissionId, CancellationToken ct = default)
    {
        var adm = await _db.Admissions.AsNoTracking()
            .Include(a => a.CurrentWard)
            .Include(a => a.CurrentBed)
            .Include(a => a.Transfers)
            .Include(a => a.MarEntries)
            .Include(a => a.NursingNotes)
            .Include(a => a.DischargeSummary)
            .FirstOrDefaultAsync(a => a.Id == admissionId, ct);

        return adm == null ? null : MapAdmission(adm);
    }

    public async Task<Result<AdmissionDto>> AdmitPatientAsync(AdmitPatientCommand cmd, CancellationToken ct = default)
    {
        var patient = await _patientQueryApi.GetByIdAsync(cmd.PatientId, ct);
        if (patient == null)
            return Result.Failure<AdmissionDto>("not_found", "Patient not found in MPI.");

        var activeAdmission = await _db.Admissions.AsNoTracking()
            .AnyAsync(a => a.PatientId == cmd.PatientId && a.Status == "ADMITTED", ct);
        if (activeAdmission)
            return Result.Failure<AdmissionDto>("patient_already_admitted", "Patient already has an active inpatient admission.");

        var bed = await _db.Beds.Include(b => b.Ward)
            .FirstOrDefaultAsync(b => b.Id == cmd.BedId && b.BranchId == cmd.BranchId, ct);
        if (bed == null)
            return Result.Failure<AdmissionDto>("bed_not_found", "Selected bed not found on this branch.");
        if (!string.Equals(bed.Status, "AVAILABLE", StringComparison.OrdinalIgnoreCase))
            return Result.Failure<AdmissionDto>("bed_unavailable", $"Bed {bed.BedNumber} is currently '{bed.Status}' and cannot be assigned.");

        var admNumber = await NextNumberAsync(cmd.OrganizationId, "ADM", ct);
        var admission = new Admission
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            AdmissionNumber = admNumber,
            PatientId = cmd.PatientId,
            EncounterId = cmd.EncounterId,
            ErVisitId = cmd.ErVisitId,
            DepartmentId = cmd.DepartmentId,
            AdmittingDoctorId = cmd.AdmittingDoctorId,
            AttendingDoctorId = cmd.AttendingDoctorId ?? cmd.AdmittingDoctorId,
            CurrentWardId = bed.WardId,
            CurrentBedId = bed.Id,
            CurrentWard = bed.Ward,
            CurrentBed = bed,
            AdmissionType = string.IsNullOrWhiteSpace(cmd.AdmissionType) ? "ELECTIVE" : cmd.AdmissionType.Trim().ToUpperInvariant(),
            Status = "ADMITTED",
            AdmittingDiagnosis = cmd.AdmittingDiagnosis.Trim(),
            AdmittedAtUtc = DateTime.UtcNow
        };

        bed.Status = "OCCUPIED";
        bed.CurrentAdmissionId = admission.Id;

        admission.Transfers.Add(new BedTransfer
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            AdmissionId = admission.Id,
            FromWardId = null,
            FromBedId = null,
            ToWardId = bed.WardId,
            ToBedId = bed.Id,
            Reason = "Initial Admission Bed Assignment",
            TransferredByUserId = cmd.AdmittedByUserId,
            TransferredAtUtc = DateTime.UtcNow
        });

        admission.MarkAdmitted();
        _db.Admissions.Add(admission);
        await _db.SaveChangesAsync(ct);

        // Post Day-1 bed charge immediately & record idempotency log for today
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var effectiveRate = bed.EffectiveDailyRate;
        var invoiceId = await _billingChargeApi.PostChargeLineAsync(new PostChargeLineRequest(
            OrganizationId: cmd.OrganizationId,
            BranchId: cmd.BranchId,
            PatientId: cmd.PatientId,
            EncounterId: cmd.EncounterId,
            AppointmentId: null,
            DepartmentId: cmd.DepartmentId,
            SourceModule: "IPD",
            SourceReferenceId: admission.Id,
            ChargeMasterCode: bed.Ward.ChargeMasterCode,
            Description: $"IPD Bed Charge ({bed.Ward.Name} / {bed.BedNumber}) - {today:yyyy-MM-dd}",
            Quantity: 1m,
            OverrideUnitPrice: effectiveRate), ct);

        admission.InvoiceId = invoiceId;
        _db.DailyBedChargeLogs.Add(new DailyBedChargeLog
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            AdmissionId = admission.Id,
            BedId = bed.Id,
            BillingDate = today,
            ChargedAmount = effectiveRate,
            InvoiceId = invoiceId
        });
        await _db.SaveChangesAsync(ct);

        return Result.Success(MapAdmission(admission));
    }

    public async Task<Result<AdmissionDto>> TransferBedAsync(
        Guid admissionId, Guid targetBedId, string reason, Guid? actorUserId, CancellationToken ct = default)
    {
        var admission = await _db.Admissions
            .Include(a => a.CurrentWard)
            .Include(a => a.CurrentBed)
            .Include(a => a.Transfers)
            .Include(a => a.MarEntries)
            .Include(a => a.NursingNotes)
            .Include(a => a.DischargeSummary)
            .FirstOrDefaultAsync(a => a.Id == admissionId, ct);

        if (admission == null)
            return Result.Failure<AdmissionDto>("not_found", "Admission not found.");
        if (admission.Status != "ADMITTED")
            return Result.Failure<AdmissionDto>("invalid_status", "Only active admissions can be transferred between beds.");

        var targetBed = await _db.Beds.Include(b => b.Ward)
            .FirstOrDefaultAsync(b => b.Id == targetBedId && b.BranchId == admission.BranchId, ct);
        if (targetBed == null)
            return Result.Failure<AdmissionDto>("bed_not_found", "Target bed not found on this branch.");
        if (!string.Equals(targetBed.Status, "AVAILABLE", StringComparison.OrdinalIgnoreCase))
            return Result.Failure<AdmissionDto>("bed_unavailable", $"Target bed {targetBed.BedNumber} is currently '{targetBed.Status}'.");

        var oldWardId = admission.CurrentWardId;
        var oldBedId = admission.CurrentBedId;

        if (admission.CurrentBed != null)
        {
            admission.CurrentBed.Status = "CLEANING";
            admission.CurrentBed.CurrentAdmissionId = null;
        }

        targetBed.Status = "OCCUPIED";
        targetBed.CurrentAdmissionId = admission.Id;
        admission.CurrentWardId = targetBed.WardId;
        admission.CurrentBedId = targetBed.Id;
        admission.CurrentWard = targetBed.Ward;
        admission.CurrentBed = targetBed;

        var transfer = new BedTransfer
        {
            OrganizationId = admission.OrganizationId,
            BranchId = admission.BranchId,
            AdmissionId = admission.Id,
            FromWardId = oldWardId,
            FromBedId = oldBedId,
            ToWardId = targetBed.WardId,
            ToBedId = targetBed.Id,
            Reason = string.IsNullOrWhiteSpace(reason) ? "Clinical bed transfer" : reason.Trim(),
            TransferredByUserId = actorUserId,
            TransferredAtUtc = DateTime.UtcNow
        };
        admission.Transfers.Add(transfer);
        _db.BedTransfers.Add(transfer);
        admission.MarkTransferred(oldBedId, targetBed.Id);

        await _db.SaveChangesAsync(ct);
        return Result.Success(MapAdmission(admission));
    }

    public async Task<Result<BedDto>> UpdateBedStatusAsync(Guid bedId, string newStatus, CancellationToken ct = default)
    {
        var bed = await _db.Beds.Include(b => b.Ward).FirstOrDefaultAsync(b => b.Id == bedId, ct);
        if (bed == null) return Result.Failure<BedDto>("not_found", "Bed not found.");

        var norm = newStatus.Trim().ToUpperInvariant();
        if (norm is not ("AVAILABLE" or "CLEANING" or "MAINTENANCE" or "RESERVED"))
            return Result.Failure<BedDto>("validation_error", "Bed housekeeping status must be AVAILABLE, CLEANING, MAINTENANCE, or RESERVED.");

        if (bed.Status == "OCCUPIED")
            return Result.Failure<BedDto>("bed_occupied", "Cannot manually change status of an OCCUPIED bed; transfer or discharge the patient first.");

        bed.Status = norm;
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapBed(bed, bed.Ward));
    }

    public async Task<Result<MarAdministrationDto>> RecordMarAsync(RecordMarCommand cmd, CancellationToken ct = default)
    {
        var admission = await _db.Admissions.AsNoTracking().FirstOrDefaultAsync(a => a.Id == cmd.AdmissionId, ct);
        if (admission == null)
            return Result.Failure<MarAdministrationDto>("not_found", "Admission not found.");
        if (admission.Status != "ADMITTED")
            return Result.Failure<MarAdministrationDto>("invalid_status", "Cannot chart eMAR on a closed admission.");

        var normStatus = string.IsNullOrWhiteSpace(cmd.Status) ? "GIVEN" : cmd.Status.Trim().ToUpperInvariant();
        if (normStatus is not ("SCHEDULED" or "GIVEN" or "HELD" or "REFUSED" or "MISSED"))
            return Result.Failure<MarAdministrationDto>("validation_error", $"Unsupported MAR status '{cmd.Status}'.");

        var mar = new MarAdministration
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            AdmissionId = admission.Id,
            PatientId = admission.PatientId,
            PrescriptionId = cmd.PrescriptionId,
            MedicationName = cmd.MedicationName.Trim(),
            Dosage = cmd.Dosage.Trim(),
            Route = string.IsNullOrWhiteSpace(cmd.Route) ? "ORAL" : cmd.Route.Trim().ToUpperInvariant(),
            ScheduledTimeUtc = DateTime.SpecifyKind(cmd.ScheduledTimeUtc, DateTimeKind.Utc),
            AdministeredAtUtc = normStatus == "GIVEN" ? DateTime.UtcNow : null,
            Status = normStatus,
            AdministeredByUserId = cmd.AdministeredByUserId,
            ClinicalNotes = cmd.ClinicalNotes?.Trim()
        };
        mar.MarkRecorded();

        _db.MarAdministrations.Add(mar);
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapMar(mar));
    }

    public async Task<Result<NursingNoteDto>> AddNursingNoteAsync(
        Guid admissionId, Guid nurseUserId, string shift, string category, string noteText, CancellationToken ct = default)
    {
        var admission = await _db.Admissions.AsNoTracking().FirstOrDefaultAsync(a => a.Id == admissionId, ct);
        if (admission == null)
            return Result.Failure<NursingNoteDto>("not_found", "Admission not found.");

        var note = new NursingNote
        {
            OrganizationId = admission.OrganizationId,
            BranchId = admission.BranchId,
            AdmissionId = admission.Id,
            NurseUserId = nurseUserId,
            Shift = string.IsNullOrWhiteSpace(shift) ? "MORNING" : shift.Trim().ToUpperInvariant(),
            Category = string.IsNullOrWhiteSpace(category) ? "ASSESSMENT" : category.Trim().ToUpperInvariant(),
            NoteText = noteText.Trim(),
            RecordedAtUtc = DateTime.UtcNow
        };
        _db.NursingNotes.Add(note);
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapNursingNote(note));
    }

    public async Task<Result<AdmissionDto>> DischargePatientAsync(DischargePatientCommand cmd, CancellationToken ct = default)
    {
        var admission = await _db.Admissions
            .Include(a => a.CurrentWard)
            .Include(a => a.CurrentBed)
            .Include(a => a.Transfers)
            .Include(a => a.MarEntries)
            .Include(a => a.NursingNotes)
            .Include(a => a.DischargeSummary)
            .FirstOrDefaultAsync(a => a.Id == cmd.AdmissionId, ct);

        if (admission == null)
            return Result.Failure<AdmissionDto>("not_found", "Admission not found.");
        if (admission.Status != "ADMITTED")
            return Result.Failure<AdmissionDto>("already_discharged", $"Admission is already in status '{admission.Status}'.");

        var disposition = string.IsNullOrWhiteSpace(cmd.Disposition) ? "HOME" : cmd.Disposition.Trim().ToUpperInvariant();
        var summary = new DischargeSummary
        {
            OrganizationId = admission.OrganizationId,
            BranchId = admission.BranchId,
            AdmissionId = admission.Id,
            SignedByDoctorId = cmd.SignedByDoctorId,
            Disposition = disposition,
            FinalDiagnosis = cmd.FinalDiagnosis.Trim(),
            HospitalCourseSummary = cmd.HospitalCourseSummary.Trim(),
            DischargeMedications = cmd.DischargeMedications?.Trim(),
            FollowUpInstructions = cmd.FollowUpInstructions?.Trim(),
            SignedAtUtc = DateTime.UtcNow
        };

        admission.DischargeSummary = summary;
        _db.DischargeSummaries.Add(summary);

        if (admission.CurrentBed != null)
        {
            admission.CurrentBed.Status = "CLEANING";
            admission.CurrentBed.CurrentAdmissionId = null;
        }

        admission.MarkDischarged(disposition);
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapAdmission(admission));
    }

    public async Task<int> PostDailyBedChargesAsync(DateOnly billingDate, CancellationToken ct = default)
    {
        var activeAdmissions = await _db.Admissions.IgnoreQueryFilters()
            .Include(a => a.CurrentWard)
            .Include(a => a.CurrentBed)
            .Where(a => !a.IsDeleted && a.Status == "ADMITTED")
            .ToListAsync(ct);

        int posted = 0;
        foreach (var adm in activeAdmissions)
        {
            var alreadyBilled = await _db.DailyBedChargeLogs.IgnoreQueryFilters()
                .AnyAsync(l => l.AdmissionId == adm.Id && l.BillingDate == billingDate, ct);
            if (alreadyBilled || adm.CurrentBed == null || adm.CurrentWard == null) continue;

            var rate = adm.CurrentBed.EffectiveDailyRate;
            var invoiceId = await _billingChargeApi.PostChargeLineAsync(new PostChargeLineRequest(
                OrganizationId: adm.OrganizationId,
                BranchId: adm.BranchId,
                PatientId: adm.PatientId,
                EncounterId: adm.EncounterId,
                AppointmentId: null,
                DepartmentId: adm.DepartmentId,
                SourceModule: "IPD",
                SourceReferenceId: adm.Id,
                ChargeMasterCode: adm.CurrentWard.ChargeMasterCode,
                Description: $"IPD Bed Charge ({adm.CurrentWard.Name} / {adm.CurrentBed.BedNumber}) - {billingDate:yyyy-MM-dd}",
                Quantity: 1m,
                OverrideUnitPrice: rate), ct);

            _db.DailyBedChargeLogs.Add(new DailyBedChargeLog
            {
                OrganizationId = adm.OrganizationId,
                BranchId = adm.BranchId,
                AdmissionId = adm.Id,
                BedId = adm.CurrentBedId,
                BillingDate = billingDate,
                ChargedAmount = rate,
                InvoiceId = invoiceId
            });
            posted++;
        }

        if (posted > 0)
        {
            await _db.SaveChangesAsync(ct);
        }

        _logger.LogInformation("IPD nightly bed billing completed for {Date}: Posted={Count}", billingDate, posted);
        return posted;
    }

    public async Task<IReadOnlyList<WardCensusDto>> GetCensusAsync(Guid? branchId, CancellationToken ct = default)
    {
        var query = _db.Wards.AsNoTracking().Include(w => w.Beds).Where(w => w.IsActive);
        if (branchId.HasValue) query = query.Where(w => w.BranchId == branchId.Value);

        var wards = await query.OrderBy(w => w.Code).ToListAsync(ct);
        return wards.Select(w =>
        {
            var total = w.Beds.Count;
            var occupied = w.Beds.Count(b => b.Status == "OCCUPIED");
            var avail = w.Beds.Count(b => b.Status == "AVAILABLE");
            var cleaning = w.Beds.Count(b => b.Status == "CLEANING");
            var maint = w.Beds.Count(b => b.Status == "MAINTENANCE");
            var pct = total == 0 ? 0m : decimal.Round(occupied * 100m / total, 1, MidpointRounding.AwayFromZero);
            return new WardCensusDto(w.Id, w.Code, w.Name, w.WardType, total, occupied, avail, cleaning, maint, pct);
        }).ToList();
    }

    public static BedDto MapBed(Bed b, Ward w) => new(
        b.Id, b.WardId, w.Code, w.Name, b.BedNumber, b.BedType,
        b.DailyRateOverride ?? w.DefaultDailyRate, b.Status, b.CurrentAdmissionId);

    public static WardDto MapWard(Ward w) => new(
        w.Id, w.BranchId, w.Code, w.Name, w.WardType, w.FloorLabel, w.DefaultDailyRate,
        w.ChargeMasterCode, w.IsActive,
        w.Beds.OrderBy(b => b.BedNumber).Select(b => MapBed(b, w)).ToList());

    public static MarAdministrationDto MapMar(MarAdministration m) => new(
        m.Id, m.AdmissionId, m.PatientId, m.PrescriptionId, m.MedicationName, m.Dosage,
        m.Route, m.ScheduledTimeUtc, m.AdministeredAtUtc, m.Status, m.AdministeredByUserId, m.ClinicalNotes);

    public static NursingNoteDto MapNursingNote(NursingNote n) => new(
        n.Id, n.AdmissionId, n.NurseUserId, n.Shift, n.Category, n.NoteText, n.RecordedAtUtc);

    public static AdmissionDto MapAdmission(Admission a) => new(
        a.Id, a.AdmissionNumber, a.BranchId, a.PatientId, a.EncounterId, a.ErVisitId,
        a.AdmittingDoctorId, a.AttendingDoctorId, a.CurrentWardId, a.CurrentBedId,
        a.CurrentWard?.Name, a.CurrentBed?.BedNumber, a.AdmissionType, a.Status,
        a.AdmittingDiagnosis, a.InvoiceId, a.AdmittedAtUtc, a.DischargedAtUtc,
        a.Transfers.OrderBy(t => t.TransferredAtUtc).Select(t => new BedTransferDto(
            t.Id, t.AdmissionId, t.FromWardId, t.FromBedId, t.ToWardId, t.ToBedId, t.Reason, t.TransferredAtUtc)).ToList(),
        a.MarEntries.OrderByDescending(m => m.ScheduledTimeUtc).Select(MapMar).ToList(),
        a.NursingNotes.OrderByDescending(n => n.RecordedAtUtc).Select(MapNursingNote).ToList(),
        a.DischargeSummary == null ? null : new DischargeSummaryDto(
            a.DischargeSummary.Id, a.DischargeSummary.AdmissionId, a.DischargeSummary.SignedByDoctorId,
            a.DischargeSummary.Disposition, a.DischargeSummary.FinalDiagnosis, a.DischargeSummary.HospitalCourseSummary,
            a.DischargeSummary.DischargeMedications, a.DischargeSummary.FollowUpInstructions, a.DischargeSummary.SignedAtUtc));
}

public static class IpdModuleRegistration
{
    public static IServiceCollection AddIpdModule(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<IpdModuleDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", IpdModuleDbContext.Schema));
            options.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });

        services.AddScoped<IIpdModuleSeeder, IpdModuleSeeder>();
        services.AddScoped<IpdWorkflowService>();
        services.AddScoped<IIpdAdmissionApi>(sp => sp.GetRequiredService<IpdWorkflowService>());
        services.AddScoped<IDailyBedBillingJob>(sp => sp.GetRequiredService<IpdWorkflowService>());
        return services;
    }
}

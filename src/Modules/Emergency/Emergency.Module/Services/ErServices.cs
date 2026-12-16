using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Billing.Contracts;
using HospitalErp.Modules.Emergency.Contracts;
using HospitalErp.Modules.Emergency.Module.Data;
using HospitalErp.Modules.Emergency.Module.Domain;
using HospitalErp.Modules.Ipd.Contracts;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalErp.Modules.Emergency.Module.Services;

public sealed record RegisterErArrivalCommand(
    Guid OrganizationId,
    Guid BranchId,
    Guid? PatientId,
    string? TemporaryAlias,
    Guid? EncounterId,
    Guid? DepartmentId,
    string ArrivalMode,
    string ChiefComplaint,
    string? AssignedBay = null,
    decimal ErTriageFee = 150.00m);

public sealed record RecordErTriageCommand(
    Guid ErVisitId,
    int EsiLevel,
    string? ChiefComplaint,
    string? AssignedBay,
    Guid? AttendingDoctorId,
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
    Guid? TriagedByUserId);

public sealed record ExecuteErDispositionCommand(
    Guid ErVisitId,
    string Disposition, // DISCHARGED, ADMITTED_IPD, TRANSFERRED_OUT, LWBS, EXPIRED
    Guid? TargetBedId = null,
    Guid? AdmittingDoctorId = null,
    string? AdmittingDiagnosis = null,
    Guid? ActorUserId = null);

public sealed class ErWorkflowService
{
    private readonly ErModuleDbContext _db;
    private readonly IPatientQueryApi _patientQueryApi;
    private readonly IBillingChargeApi _billingChargeApi;
    private readonly IIpdAdmissionApi _ipdAdmissionApi;

    public ErWorkflowService(
        ErModuleDbContext db,
        IPatientQueryApi patientQueryApi,
        IBillingChargeApi billingChargeApi,
        IIpdAdmissionApi ipdAdmissionApi)
    {
        _db = db;
        _patientQueryApi = patientQueryApi;
        _billingChargeApi = billingChargeApi;
        _ipdAdmissionApi = ipdAdmissionApi;
    }

    public async Task<string> NextNumberAsync(Guid organizationId, string prefix, CancellationToken ct = default)
    {
        var year = DateTime.UtcNow.Year;
        var norm = prefix.Trim().ToUpperInvariant();
        var counter = await _db.SequenceCounters.FirstOrDefaultAsync(
            c => c.OrganizationId == organizationId && c.Prefix == norm && c.Year == year, ct);

        if (counter == null)
        {
            counter = new ErSequenceCounter { OrganizationId = organizationId, Prefix = norm, Year = year, LastValue = 1 };
            _db.SequenceCounters.Add(counter);
        }
        else
        {
            counter.LastValue += 1;
        }

        await _db.SaveChangesAsync(ct);
        return $"{norm}-{year}-{counter.LastValue:D6}";
    }

    public async Task<Result<ErVisitDto>> RegisterArrivalAsync(RegisterErArrivalCommand cmd, CancellationToken ct = default)
    {
        var isUnknown = !cmd.PatientId.HasValue;
        if (cmd.PatientId.HasValue)
        {
            var patient = await _patientQueryApi.GetByIdAsync(cmd.PatientId.Value, ct);
            if (patient == null)
                return Result.Failure<ErVisitDto>("not_found", "Patient not found in MPI.");
        }

        var visitNumber = await NextNumberAsync(cmd.OrganizationId, "ER", ct);
        var alias = isUnknown
            ? (string.IsNullOrWhiteSpace(cmd.TemporaryAlias) ? $"UNKNOWN-{visitNumber}" : cmd.TemporaryAlias.Trim())
            : null;

        var visit = new ErVisit
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            VisitNumber = visitNumber,
            PatientId = cmd.PatientId,
            TemporaryAlias = alias,
            IsUnknownPatient = isUnknown,
            EncounterId = cmd.EncounterId,
            DepartmentId = cmd.DepartmentId,
            ArrivalMode = string.IsNullOrWhiteSpace(cmd.ArrivalMode) ? "WALK_IN" : cmd.ArrivalMode.Trim().ToUpperInvariant(),
            ChiefComplaint = cmd.ChiefComplaint.Trim(),
            AssignedBay = cmd.AssignedBay?.Trim().ToUpperInvariant(),
            Status = "REGISTERED",
            ArrivedAtUtc = DateTime.UtcNow
        };
        visit.MarkArrived();

        _db.ErVisits.Add(visit);
        await _db.SaveChangesAsync(ct);

        if (cmd.PatientId.HasValue && cmd.ErTriageFee > 0m)
        {
            var invoiceId = await _billingChargeApi.PostChargeLineAsync(new PostChargeLineRequest(
                OrganizationId: cmd.OrganizationId,
                BranchId: cmd.BranchId,
                PatientId: cmd.PatientId.Value,
                EncounterId: cmd.EncounterId,
                AppointmentId: null,
                DepartmentId: cmd.DepartmentId,
                SourceModule: "ER",
                SourceReferenceId: visit.Id,
                ChargeMasterCode: null,
                Description: $"Emergency Department Evaluation ({visitNumber})",
                Quantity: 1m,
                OverrideUnitPrice: cmd.ErTriageFee), ct);

            visit.InvoiceId = invoiceId;
            await _db.SaveChangesAsync(ct);
        }

        return Result.Success(MapVisit(visit));
    }

    public async Task<Result<ErVisitDto>> LinkIdentifiedPatientAsync(Guid erVisitId, Guid patientId, decimal erTriageFee = 150.00m, CancellationToken ct = default)
    {
        var visit = await _db.ErVisits.Include(v => v.TriageAssessments).FirstOrDefaultAsync(v => v.Id == erVisitId, ct);
        if (visit == null) return Result.Failure<ErVisitDto>("not_found", "ER visit not found.");

        var patient = await _patientQueryApi.GetByIdAsync(patientId, ct);
        if (patient == null) return Result.Failure<ErVisitDto>("patient_not_found", "Patient not found in MPI.");

        visit.PatientId = patientId;
        visit.IsUnknownPatient = false;

        if (!visit.InvoiceId.HasValue && erTriageFee > 0m)
        {
            visit.InvoiceId = await _billingChargeApi.PostChargeLineAsync(new PostChargeLineRequest(
                OrganizationId: visit.OrganizationId,
                BranchId: visit.BranchId,
                PatientId: patientId,
                EncounterId: visit.EncounterId,
                AppointmentId: null,
                DepartmentId: visit.DepartmentId,
                SourceModule: "ER",
                SourceReferenceId: visit.Id,
                ChargeMasterCode: null,
                Description: $"Emergency Department Evaluation ({visit.VisitNumber})",
                Quantity: 1m,
                OverrideUnitPrice: erTriageFee), ct);
        }

        await _db.SaveChangesAsync(ct);
        return Result.Success(MapVisit(visit));
    }

    public async Task<Result<ErVisitDto>> RecordTriageAsync(RecordErTriageCommand cmd, CancellationToken ct = default)
    {
        var visit = await _db.ErVisits.Include(v => v.TriageAssessments).FirstOrDefaultAsync(v => v.Id == cmd.ErVisitId, ct);
        if (visit == null) return Result.Failure<ErVisitDto>("not_found", "ER visit not found.");
        if (visit.Status == "DISPOSITION_COMPLETE")
            return Result.Failure<ErVisitDto>("visit_closed", "Cannot triage an already closed ER visit.");

        var assessment = new ErTriageAssessment
        {
            OrganizationId = visit.OrganizationId,
            BranchId = visit.BranchId,
            ErVisitId = visit.Id,
            EsiLevel = Math.Clamp(cmd.EsiLevel, 1, 5),
            ChiefComplaint = string.IsNullOrWhiteSpace(cmd.ChiefComplaint) ? visit.ChiefComplaint : cmd.ChiefComplaint.Trim(),
            AirwayStatus = cmd.AirwayStatus?.Trim(),
            BreathingStatus = cmd.BreathingStatus?.Trim(),
            CirculationStatus = cmd.CirculationStatus?.Trim(),
            GcsScore = cmd.GcsScore,
            TempC = cmd.TempC,
            HeartRateBpm = cmd.HeartRateBpm,
            BpSystolic = cmd.BpSystolic,
            BpDiastolic = cmd.BpDiastolic,
            Spo2Pct = cmd.Spo2Pct,
            PainScore = cmd.PainScore,
            TriagedByUserId = cmd.TriagedByUserId,
            AssessedAtUtc = DateTime.UtcNow
        };

        visit.TriageAssessments.Add(assessment);
        _db.TriageAssessments.Add(assessment);
        visit.ApplyTriage(cmd.EsiLevel, cmd.AssignedBay);
        if (cmd.AttendingDoctorId.HasValue)
        {
            visit.AttendingDoctorId = cmd.AttendingDoctorId;
            visit.Status = "IN_TREATMENT";
        }

        await _db.SaveChangesAsync(ct);
        return Result.Success(MapVisit(visit));
    }

    public async Task<Result<ErVisitDto>> ExecuteDispositionAsync(ExecuteErDispositionCommand cmd, CancellationToken ct = default)
    {
        var visit = await _db.ErVisits.Include(v => v.TriageAssessments).FirstOrDefaultAsync(v => v.Id == cmd.ErVisitId, ct);
        if (visit == null) return Result.Failure<ErVisitDto>("not_found", "ER visit not found.");
        if (visit.Status == "DISPOSITION_COMPLETE")
            return Result.Failure<ErVisitDto>("already_completed", "ER disposition is already completed.");

        var disp = cmd.Disposition.Trim().ToUpperInvariant();
        if (disp is not ("DISCHARGED" or "ADMITTED_IPD" or "TRANSFERRED_OUT" or "LWBS" or "EXPIRED"))
            return Result.Failure<ErVisitDto>("validation_error", $"Unsupported ER disposition '{cmd.Disposition}'.");

        if (disp == "ADMITTED_IPD")
        {
            if (!visit.PatientId.HasValue)
                return Result.Failure<ErVisitDto>("patient_unidentified", "Unknown trauma patient must be linked to an MPI patient record before IPD admission.");
            if (!cmd.TargetBedId.HasValue)
                return Result.Failure<ErVisitDto>("bed_required", "TargetBedId is required when admitting an ER patient to IPD.");

            var doctorId = cmd.AdmittingDoctorId ?? visit.AttendingDoctorId ?? cmd.ActorUserId ?? Guid.Empty;
            var admResult = await _ipdAdmissionApi.AdmitPatientAsync(new AdmitPatientCommand(
                OrganizationId: visit.OrganizationId,
                BranchId: visit.BranchId,
                PatientId: visit.PatientId.Value,
                BedId: cmd.TargetBedId.Value,
                AdmittingDoctorId: doctorId,
                AttendingDoctorId: doctorId,
                EncounterId: visit.EncounterId,
                ErVisitId: visit.Id,
                DepartmentId: visit.DepartmentId,
                AdmissionType: "EMERGENCY",
                AdmittingDiagnosis: string.IsNullOrWhiteSpace(cmd.AdmittingDiagnosis) ? visit.ChiefComplaint : cmd.AdmittingDiagnosis.Trim(),
                AdmittedByUserId: cmd.ActorUserId), ct);

            if (admResult.IsFailure)
                return Result.Failure<ErVisitDto>(admResult.Error!.Code, admResult.Error.Message);

            visit.MarkAdmittedToIpd(admResult.Value!.Id);
        }
        else
        {
            visit.Disposition = disp;
            visit.Status = "DISPOSITION_COMPLETE";
            visit.DispositionAtUtc = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
        return Result.Success(MapVisit(visit));
    }

    public async Task<ErTrackingBoardDto> GetTrackingBoardAsync(Guid? branchId, CancellationToken ct = default)
    {
        var query = _db.ErVisits.AsNoTracking()
            .Include(v => v.TriageAssessments)
            .Where(v => v.Status != "DISPOSITION_COMPLETE");

        if (branchId.HasValue) query = query.Where(v => v.BranchId == branchId.Value);

        var visits = await query.ToListAsync(ct);
        var sorted = visits
            .OrderBy(v => v.EsiTriageLevel ?? 99) // ESI 1 (Resuscitation) strictly at top!
            .ThenBy(v => v.ArrivedAtUtc)
            .Select(MapVisit)
            .ToList();

        return new ErTrackingBoardDto(
            DateTime.UtcNow,
            sorted.Count,
            sorted.Count(v => v.EsiTriageLevel == 1),
            sorted.Count(v => v.EsiTriageLevel == 2),
            sorted.Count(v => v.EsiTriageLevel == 3),
            sorted.Count(v => v.EsiTriageLevel is 4 or 5),
            sorted.Count(v => v.EsiTriageLevel == null),
            sorted);
    }

    public static ErVisitDto MapVisit(ErVisit v)
    {
        var endRef = v.DispositionAtUtc ?? DateTime.UtcNow;
        var waitMins = Math.Max(0, (int)(endRef - v.ArrivedAtUtc).TotalMinutes);

        return new ErVisitDto(
            v.Id, v.VisitNumber, v.BranchId, v.PatientId, v.TemporaryAlias, v.IsUnknownPatient,
            v.EncounterId, v.ArrivalMode, v.ChiefComplaint, v.EsiTriageLevel, v.AssignedBay,
            v.AttendingDoctorId, v.Status, v.Disposition, v.AdmittedIpdAdmissionId, v.InvoiceId,
            v.ArrivedAtUtc, v.TriagedAtUtc, v.DispositionAtUtc, waitMins,
            v.TriageAssessments.OrderByDescending(t => t.AssessedAtUtc).Select(t => new ErTriageAssessmentDto(
                t.Id, t.ErVisitId, t.EsiLevel, t.ChiefComplaint, t.AirwayStatus, t.BreathingStatus,
                t.CirculationStatus, t.GcsScore, t.TempC, t.HeartRateBpm, t.BpSystolic,
                t.BpDiastolic, t.Spo2Pct, t.PainScore, t.TriagedByUserId, t.AssessedAtUtc)).ToList());
    }
}

public static class EmergencyModuleRegistration
{
    public static IServiceCollection AddEmergencyModule(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<ErModuleDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", ErModuleDbContext.Schema));
            options.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });

        services.AddScoped<ErWorkflowService>();
        return services;
    }
}

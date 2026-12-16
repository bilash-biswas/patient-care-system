using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Clinical.Contracts;
using HospitalErp.Modules.Clinical.Module.Data;
using HospitalErp.Modules.Clinical.Module.Domain;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalErp.Modules.Clinical.Module.Services;

public sealed class ClinicalModuleSeeder : IClinicalModuleSeeder
{
    private readonly ClinicalModuleDbContext _db;

    public ClinicalModuleSeeder(ClinicalModuleDbContext db) => _db = db;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var codes = new (string Code, string Description, string Category)[]
        {
            ("J06.9", "Acute upper respiratory infection, unspecified", "Respiratory"),
            ("J18.9", "Pneumonia, unspecified organism", "Respiratory"),
            ("J45.909", "Unspecified asthma, uncomplicated", "Respiratory"),
            ("J02.9", "Acute pharyngitis, unspecified", "Respiratory"),
            ("I10", "Essential (primary) hypertension", "Cardiovascular"),
            ("I25.10", "Atherosclerotic heart disease of native coronary artery", "Cardiovascular"),
            ("E11.9", "Type 2 diabetes mellitus without complications", "Endocrine"),
            ("E78.5", "Hyperlipidemia, unspecified", "Endocrine"),
            ("E03.9", "Hypothyroidism, unspecified", "Endocrine"),
            ("R50.9", "Fever, unspecified", "Symptoms"),
            ("R51.9", "Headache, unspecified", "Symptoms"),
            ("R07.9", "Chest pain, unspecified", "Symptoms"),
            ("R10.9", "Unspecified abdominal pain", "Symptoms"),
            ("K21.9", "Gastro-esophageal reflux disease without esophagitis", "Digestive"),
            ("A09", "Infectious gastroenteritis and colitis, unspecified", "Infectious"),
            ("N39.0", "Urinary tract infection, site not specified", "Genitourinary"),
            ("M54.5", "Low back pain", "Musculoskeletal"),
            ("G43.909", "Migraine, unspecified, not intractable", "Neurological"),
            ("L20.9", "Atopic dermatitis, unspecified", "Dermatology"),
            ("H66.90", "Otitis media, unspecified, unspecified ear", "ENT"),
            ("D50.9", "Iron deficiency anemia, unspecified", "Hematology"),
            ("F41.9", "Anxiety disorder, unspecified", "Psychiatry"),
            ("Z00.00", "Encounter for general adult medical examination", "Preventive"),
            ("O80", "Encounter for full-term uncomplicated delivery", "Obstetrics"),
            ("S93.409A", "Sprain of unspecified ligament of unspecified ankle", "Injury")
        };

        foreach (var item in codes)
        {
            if (!await _db.Icd10Codes.AnyAsync(c => c.Code == item.Code, ct))
            {
                _db.Icd10Codes.Add(new Icd10Code
                {
                    Code = item.Code,
                    Description = item.Description,
                    Category = item.Category,
                    IsActive = true
                });
            }
        }

        await _db.SaveChangesAsync(ct);
    }
}

public sealed record OpenEncounterCommand(
    Guid OrganizationId,
    Guid BranchId,
    Guid PatientId,
    Guid? AppointmentId,
    Guid? AdmissionId,
    Guid DepartmentId,
    Guid AttendingDoctorId,
    string EncounterType = "OPD");

public sealed record RecordVitalsCommand(
    Guid OrganizationId,
    Guid BranchId,
    Guid EncounterId,
    Guid? RecordedByUserId,
    decimal? HeightCm,
    decimal? WeightKg,
    decimal? TempC,
    int? HeartRateBpm,
    int? RespRate,
    int? BpSystolic,
    int? BpDiastolic,
    decimal? Spo2Pct,
    int? PainScore,
    int? TriageLevel);

public sealed record CreatePrescriptionItemInput(
    Guid? FormularyItemId,
    string MedicationName,
    string Dosage,
    string Route,
    string Frequency,
    int DurationDays,
    decimal QuantityPrescribed,
    string? Instructions);

public sealed record IssuePrescriptionCommand(
    Guid OrganizationId,
    Guid BranchId,
    Guid EncounterId,
    Guid PrescribingDoctorId,
    string? Notes,
    IReadOnlyList<CreatePrescriptionItemInput> Items);

public sealed class ClinicalWorkflowService : IEncounterQueryApi, IPrescriptionQueryApi
{
    private readonly ClinicalModuleDbContext _db;
    private readonly IPatientQueryApi _patientQueryApi;

    public ClinicalWorkflowService(ClinicalModuleDbContext db, IPatientQueryApi patientQueryApi)
    {
        _db = db;
        _patientQueryApi = patientQueryApi;
    }

    public async Task<string> NextNumberAsync(Guid organizationId, string prefix, CancellationToken ct = default)
    {
        var year = DateTime.UtcNow.Year;
        var norm = prefix.Trim().ToUpperInvariant();
        var counter = await _db.SequenceCounters.FirstOrDefaultAsync(
            c => c.OrganizationId == organizationId && c.Prefix == norm && c.Year == year, ct);

        if (counter == null)
        {
            counter = new ClinicalSequenceCounter { OrganizationId = organizationId, Prefix = norm, Year = year, LastValue = 1 };
            _db.SequenceCounters.Add(counter);
        }
        else
        {
            counter.LastValue += 1;
        }

        await _db.SaveChangesAsync(ct);
        return $"{norm}-{year}-{counter.LastValue:D6}";
    }

    public async Task<EncounterSummaryDto?> GetEncounterByIdAsync(Guid encounterId, CancellationToken ct = default)
    {
        var enc = await _db.Encounters.AsNoTracking().FirstOrDefaultAsync(e => e.Id == encounterId, ct);
        return enc == null ? null : MapSummary(enc);
    }

    public async Task<IReadOnlyList<EncounterSummaryDto>> GetPatientEncountersAsync(Guid patientId, CancellationToken ct = default)
    {
        var rows = await _db.Encounters.AsNoTracking()
            .Where(e => e.PatientId == patientId)
            .OrderByDescending(e => e.StartedAtUtc)
            .ToListAsync(ct);
        return rows.Select(MapSummary).ToList();
    }

    public async Task<IReadOnlyList<VitalsRecordDto>> GetPatientVitalsAsync(Guid patientId, CancellationToken ct = default)
    {
        var rows = await _db.VitalsRecords.AsNoTracking()
            .Where(v => v.PatientId == patientId)
            .OrderByDescending(v => v.RecordedAtUtc)
            .ToListAsync(ct);
        return rows.Select(MapVitals).ToList();
    }

    public async Task<ClinicalPrescriptionDto?> GetPrescriptionByIdAsync(Guid prescriptionId, CancellationToken ct = default)
    {
        var rx = await _db.Prescriptions.AsNoTracking()
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == prescriptionId, ct);
        return rx == null ? null : MapPrescription(rx);
    }

    public async Task<IReadOnlyList<ClinicalPrescriptionDto>> GetPatientPrescriptionsAsync(Guid patientId, CancellationToken ct = default)
    {
        var rows = await _db.Prescriptions.AsNoTracking()
            .Include(p => p.Items)
            .Where(p => p.PatientId == patientId)
            .OrderByDescending(p => p.IssuedAtUtc)
            .ToListAsync(ct);
        return rows.Select(MapPrescription).ToList();
    }

    public async Task<bool> MarkDispensedAsync(Guid prescriptionId, bool fullyDispensed, CancellationToken ct = default)
    {
        var rx = await _db.Prescriptions.FirstOrDefaultAsync(p => p.Id == prescriptionId, ct);
        if (rx == null) return false;
        rx.Status = fullyDispensed ? "DISPENSED" : "PARTIALLY_DISPENSED";
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<Result<EncounterSummaryDto>> OpenEncounterAsync(OpenEncounterCommand cmd, CancellationToken ct = default)
    {
        var patient = await _patientQueryApi.GetByIdAsync(cmd.PatientId, ct);
        if (patient == null)
            return Result.Failure<EncounterSummaryDto>("not_found", "Patient not found in MPI.");

        var encNumber = await NextNumberAsync(cmd.OrganizationId, "ENC", ct);
        var enc = new Encounter
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            EncounterNumber = encNumber,
            PatientId = cmd.PatientId,
            AppointmentId = cmd.AppointmentId,
            AdmissionId = cmd.AdmissionId,
            DepartmentId = cmd.DepartmentId,
            AttendingDoctorId = cmd.AttendingDoctorId,
            EncounterType = string.IsNullOrWhiteSpace(cmd.EncounterType) ? "OPD" : cmd.EncounterType.Trim().ToUpperInvariant(),
            Status = "IN_PROGRESS",
            StartedAtUtc = DateTime.UtcNow
        };
        enc.MarkOpened();
        _db.Encounters.Add(enc);
        await _db.SaveChangesAsync(ct);

        return Result.Success(MapSummary(enc));
    }

    public async Task<Result<VitalsRecordDto>> RecordVitalsAsync(RecordVitalsCommand cmd, CancellationToken ct = default)
    {
        var enc = await _db.Encounters.FirstOrDefaultAsync(e => e.Id == cmd.EncounterId, ct);
        if (enc == null)
            return Result.Failure<VitalsRecordDto>("not_found", "Encounter not found.");

        var vitals = new VitalsRecord
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            EncounterId = enc.Id,
            PatientId = enc.PatientId,
            RecordedByUserId = cmd.RecordedByUserId,
            HeightCm = cmd.HeightCm,
            WeightKg = cmd.WeightKg,
            TempC = cmd.TempC,
            HeartRateBpm = cmd.HeartRateBpm,
            RespRate = cmd.RespRate,
            BpSystolic = cmd.BpSystolic,
            BpDiastolic = cmd.BpDiastolic,
            Spo2Pct = cmd.Spo2Pct,
            PainScore = cmd.PainScore,
            TriageLevel = cmd.TriageLevel,
            RecordedAtUtc = DateTime.UtcNow
        };
        vitals.ComputeBmi();

        _db.VitalsRecords.Add(vitals);
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapVitals(vitals));
    }

    public async Task<Result<ClinicalNoteDto>> CreateNoteAsync(
        Guid organizationId, Guid branchId, Guid encounterId, Guid authorDoctorId,
        string noteType, string? subjective, string? objective, string? assessment, string? plan,
        CancellationToken ct = default)
    {
        var enc = await _db.Encounters.AsNoTracking().FirstOrDefaultAsync(e => e.Id == encounterId, ct);
        if (enc == null)
            return Result.Failure<ClinicalNoteDto>("not_found", "Encounter not found.");

        var note = new ClinicalNote
        {
            OrganizationId = organizationId,
            BranchId = branchId,
            EncounterId = encounterId,
            AuthorDoctorId = authorDoctorId,
            NoteType = string.IsNullOrWhiteSpace(noteType) ? "SOAP" : noteType.Trim().ToUpperInvariant(),
            Subjective = subjective,
            Objective = objective,
            Assessment = assessment,
            Plan = plan
        };
        _db.ClinicalNotes.Add(note);
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapNote(note));
    }

    public async Task<Result<ClinicalNoteDto>> UpdateNoteAsync(
        Guid noteId, string? subjective, string? objective, string? assessment, string? plan,
        CancellationToken ct = default)
    {
        var note = await _db.ClinicalNotes.Include(n => n.Addenda).FirstOrDefaultAsync(n => n.Id == noteId, ct);
        if (note == null)
            return Result.Failure<ClinicalNoteDto>("not_found", "Clinical note not found.");

        if (!note.TryUpdateContent(subjective, objective, assessment, plan))
            return Result.Failure<ClinicalNoteDto>("note_signed", "Signed clinical notes are immutable; append an addendum instead.");

        await _db.SaveChangesAsync(ct);
        return Result.Success(MapNote(note));
    }

    public async Task<Result<ClinicalNoteDto>> SignNoteAsync(Guid noteId, Guid staffId, CancellationToken ct = default)
    {
        var note = await _db.ClinicalNotes.Include(n => n.Addenda).FirstOrDefaultAsync(n => n.Id == noteId, ct);
        if (note == null)
            return Result.Failure<ClinicalNoteDto>("not_found", "Clinical note not found.");

        if (!note.TrySign(staffId))
            return Result.Failure<ClinicalNoteDto>("already_signed", "Clinical note is already signed.");

        var enc = await _db.Encounters.FirstOrDefaultAsync(e => e.Id == note.EncounterId, ct);
        if (enc != null && enc.Status == "IN_PROGRESS")
        {
            enc.Status = "SIGNED";
        }

        await _db.SaveChangesAsync(ct);
        return Result.Success(MapNote(note));
    }

    public async Task<Result<NoteAddendumDto>> AddAddendumAsync(Guid noteId, Guid authorUserId, string text, CancellationToken ct = default)
    {
        var note = await _db.ClinicalNotes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == noteId, ct);
        if (note == null)
            return Result.Failure<NoteAddendumDto>("not_found", "Clinical note not found.");

        var addendum = new NoteAddendum
        {
            ClinicalNoteId = noteId,
            AuthorUserId = authorUserId,
            AddendumText = text.Trim()
        };
        _db.NoteAddenda.Add(addendum);
        await _db.SaveChangesAsync(ct);
        return Result.Success(new NoteAddendumDto(addendum.Id, addendum.ClinicalNoteId, addendum.AuthorUserId, addendum.AddendumText, addendum.CreatedAtUtc));
    }

    public async Task<Result<EncounterDiagnosisDto>> AddDiagnosisAsync(
        Guid encounterId, string icd10Code, string diagnosisType, string? clinicalNotes, CancellationToken ct = default)
    {
        var enc = await _db.Encounters.AsNoTracking().FirstOrDefaultAsync(e => e.Id == encounterId, ct);
        if (enc == null)
            return Result.Failure<EncounterDiagnosisDto>("not_found", "Encounter not found.");

        var code = icd10Code.Trim().ToUpperInvariant();
        var icd = await _db.Icd10Codes.AsNoTracking().FirstOrDefaultAsync(c => c.Code == code, ct);
        if (icd == null)
            return Result.Failure<EncounterDiagnosisDto>("invalid_icd10", $"ICD-10 code '{code}' not found in catalog.");

        var diag = new EncounterDiagnosis
        {
            EncounterId = encounterId,
            Icd10Code = icd.Code,
            DiagnosisType = string.IsNullOrWhiteSpace(diagnosisType) ? "PRIMARY" : diagnosisType.Trim().ToUpperInvariant(),
            ClinicalNotes = clinicalNotes?.Trim()
        };
        _db.EncounterDiagnoses.Add(diag);
        await _db.SaveChangesAsync(ct);
        return Result.Success(new EncounterDiagnosisDto(diag.Id, diag.EncounterId, diag.Icd10Code, icd.Description, diag.DiagnosisType, diag.ClinicalNotes));
    }

    public async Task<Result<IssuedPrescriptionResultDto>> IssuePrescriptionAsync(IssuePrescriptionCommand cmd, CancellationToken ct = default)
    {
        if (cmd.Items.Count == 0)
            return Result.Failure<IssuedPrescriptionResultDto>("validation_error", "At least one prescription item is required.");

        var enc = await _db.Encounters.AsNoTracking().FirstOrDefaultAsync(e => e.Id == cmd.EncounterId, ct);
        if (enc == null)
            return Result.Failure<IssuedPrescriptionResultDto>("not_found", "Encounter not found.");

        // Check patient active allergies for drug-allergy clinical decision support warnings
        var allergies = await _patientQueryApi.GetActiveAllergiesAsync(enc.PatientId, ct);
        var warnings = new List<AllergyWarningDto>();
        foreach (var item in cmd.Items)
        {
            foreach (var allergy in allergies)
            {
                if (string.IsNullOrWhiteSpace(allergy.SubstanceName)) continue;
                var med = item.MedicationName.Trim();
                var sub = allergy.SubstanceName.Trim();
                if (med.Contains(sub, StringComparison.OrdinalIgnoreCase) ||
                    sub.Contains(med, StringComparison.OrdinalIgnoreCase))
                {
                    warnings.Add(new AllergyWarningDto(med, sub, allergy.Severity, allergy.Reaction));
                }
            }
        }

        var rxNumber = await NextNumberAsync(cmd.OrganizationId, "RX", ct);
        var rx = new ClinicalPrescription
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            PrescriptionNumber = rxNumber,
            EncounterId = enc.Id,
            PatientId = enc.PatientId,
            PrescribingDoctorId = cmd.PrescribingDoctorId,
            Status = "ACTIVE",
            Notes = cmd.Notes?.Trim(),
            IssuedAtUtc = DateTime.UtcNow
        };

        foreach (var item in cmd.Items)
        {
            rx.Items.Add(new PrescriptionItem
            {
                PrescriptionId = rx.Id,
                FormularyItemId = item.FormularyItemId,
                MedicationName = item.MedicationName.Trim(),
                Dosage = item.Dosage.Trim(),
                Route = string.IsNullOrWhiteSpace(item.Route) ? "ORAL" : item.Route.Trim().ToUpperInvariant(),
                Frequency = item.Frequency.Trim(),
                DurationDays = Math.Max(1, item.DurationDays),
                QuantityPrescribed = Math.Max(0.1m, item.QuantityPrescribed),
                Instructions = item.Instructions?.Trim()
            });
        }

        rx.MarkIssued();
        _db.Prescriptions.Add(rx);
        await _db.SaveChangesAsync(ct);

        return Result.Success(new IssuedPrescriptionResultDto(MapPrescription(rx), warnings));
    }

    public static EncounterSummaryDto MapSummary(Encounter e) => new(
        e.Id, e.EncounterNumber, e.BranchId, e.PatientId, e.AppointmentId, e.AdmissionId,
        e.DepartmentId, e.AttendingDoctorId, e.EncounterType, e.Status, e.StartedAtUtc, e.EndedAtUtc);

    public static VitalsRecordDto MapVitals(VitalsRecord v) => new(
        v.Id, v.EncounterId, v.PatientId, v.HeightCm, v.WeightKg, v.Bmi, v.TempC,
        v.HeartRateBpm, v.RespRate, v.BpSystolic, v.BpDiastolic, v.Spo2Pct, v.PainScore, v.TriageLevel, v.RecordedAtUtc);

    public static ClinicalNoteDto MapNote(ClinicalNote n) => new(
        n.Id, n.EncounterId, n.AuthorDoctorId, n.NoteType, n.Subjective, n.Objective, n.Assessment, n.Plan,
        n.IsSigned, n.SignedAtUtc, n.SignedByStaffId,
        n.Addenda.OrderBy(a => a.CreatedAtUtc)
            .Select(a => new NoteAddendumDto(a.Id, a.ClinicalNoteId, a.AuthorUserId, a.AddendumText, a.CreatedAtUtc)).ToList(),
        n.CreatedAtUtc);

    public static ClinicalPrescriptionDto MapPrescription(ClinicalPrescription p) => new(
        p.Id, p.PrescriptionNumber, p.BranchId, p.EncounterId, p.PatientId, p.PrescribingDoctorId,
        p.Status, p.Notes, p.IssuedAtUtc,
        p.Items.OrderBy(i => i.CreatedAtUtc).Select(i => new PrescriptionItemDto(
            i.Id, i.FormularyItemId, i.MedicationName, i.Dosage, i.Route, i.Frequency,
            i.DurationDays, i.QuantityPrescribed, i.Instructions)).ToList());
}

public static class ClinicalModuleRegistration
{
    public static IServiceCollection AddClinicalModule(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<ClinicalModuleDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", ClinicalModuleDbContext.Schema));
            options.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });

        services.AddScoped<IClinicalModuleSeeder, ClinicalModuleSeeder>();
        services.AddScoped<ClinicalWorkflowService>();
        services.AddScoped<IEncounterQueryApi>(sp => sp.GetRequiredService<ClinicalWorkflowService>());
        services.AddScoped<IPrescriptionQueryApi>(sp => sp.GetRequiredService<ClinicalWorkflowService>());
        return services;
    }
}

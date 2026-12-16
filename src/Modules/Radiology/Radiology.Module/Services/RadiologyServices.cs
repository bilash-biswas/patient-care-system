using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Billing.Contracts;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Modules.Radiology.Contracts;
using HospitalErp.Modules.Radiology.Module.Data;
using HospitalErp.Modules.Radiology.Module.Domain;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalErp.Modules.Radiology.Module.Services;

public sealed class RadiologyModuleSeeder : IRadiologyModuleSeeder
{
    private readonly RadiologyModuleDbContext _db;

    public RadiologyModuleSeeder(RadiologyModuleDbContext db) => _db = db;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var orgId = HttpExecutionContext.DefaultOrganizationId;
        var items = new (string Code, string Name, string Modality, string BodyPart, string Cpt, decimal Price, int Tat)[]
        {
            ("RAD-CXR-PA", "Chest X-Ray (PA & Lateral)", "DX", "CHEST", "71046", 65.00m, 4),
            ("RAD-CT-HEAD", "CT Brain Without Contrast", "CT", "HEAD", "70450", 280.00m, 2),
            ("RAD-MRI-BRAIN", "MRI Brain Without Contrast", "MR", "HEAD", "70551", 550.00m, 12),
            ("RAD-US-ABD", "Abdominal Ultrasound Complete", "US", "ABDOMEN", "76700", 120.00m, 4),
            ("RAD-ECG-12", "12-Lead Electrocardiogram (ECG)", "ECG", "HEART", "93000", 40.00m, 1)
        };

        foreach (var p in items)
        {
            var exists = await _db.Procedures.IgnoreQueryFilters()
                .AnyAsync(x => x.OrganizationId == orgId && x.ProcedureCode == p.Code, ct);
            if (!exists)
            {
                _db.Procedures.Add(new RadiologyProcedure
                {
                    OrganizationId = orgId,
                    ProcedureCode = p.Code,
                    Name = p.Name,
                    Modality = p.Modality,
                    BodyPart = p.BodyPart,
                    CptCode = p.Cpt,
                    DefaultPrice = p.Price,
                    TurnaroundHours = p.Tat,
                    IsActive = true
                });
            }
        }

        await _db.SaveChangesAsync(ct);
    }
}

public sealed record CreateRadiologyOrderCommand(
    Guid OrganizationId,
    Guid BranchId,
    Guid PatientId,
    Guid? EncounterId,
    Guid OrderingDoctorId,
    Guid? DepartmentId,
    Guid ProcedureId,
    string Priority,
    string? ClinicalIndication,
    DateTime? ScheduledAtUtc = null);

public sealed record AttachDicomStudyCommand(
    Guid RadiologyOrderId,
    string StudyInstanceUid,
    string? OrthancStudyId,
    string? Modality,
    int SeriesCount,
    int InstanceCount,
    Guid? AcquiredByUserId);

public sealed class RadiologyWorkflowService : IRadiologyQueryApi
{
    private readonly RadiologyModuleDbContext _db;
    private readonly IPatientQueryApi _patientQueryApi;
    private readonly IBillingChargeApi _billingChargeApi;
    private readonly string _ohifViewerBaseUrl;

    public RadiologyWorkflowService(
        RadiologyModuleDbContext db,
        IPatientQueryApi patientQueryApi,
        IBillingChargeApi billingChargeApi,
        IConfiguration? configuration = null)
    {
        _db = db;
        _patientQueryApi = patientQueryApi;
        _billingChargeApi = billingChargeApi;
        _ohifViewerBaseUrl = (configuration?["Pacs:OhifViewerBaseUrl"] ?? "http://localhost:8042/ohif/viewer").TrimEnd('/');
    }

    public async Task<string> NextNumberAsync(Guid organizationId, string prefix, CancellationToken ct = default)
    {
        var year = DateTime.UtcNow.Year;
        var norm = prefix.Trim().ToUpperInvariant();
        var counter = await _db.SequenceCounters.FirstOrDefaultAsync(
            c => c.OrganizationId == organizationId && c.Prefix == norm && c.Year == year, ct);

        if (counter == null)
        {
            counter = new RadiologySequenceCounter { OrganizationId = organizationId, Prefix = norm, Year = year, LastValue = 1 };
            _db.SequenceCounters.Add(counter);
        }
        else
        {
            counter.LastValue += 1;
        }

        await _db.SaveChangesAsync(ct);
        return $"{norm}-{year}-{counter.LastValue:D6}";
    }

    public async Task<IReadOnlyList<RadiologyOrderDto>> GetPatientOrdersAsync(Guid patientId, CancellationToken ct = default)
    {
        var rows = await _db.Orders.AsNoTracking()
            .Include(o => o.Study)
            .Include(o => o.Reports)
            .Where(o => o.PatientId == patientId)
            .OrderByDescending(o => o.OrderedAtUtc)
            .ToListAsync(ct);

        return rows.Select(MapOrder).ToList();
    }

    public async Task<Result<RadiologyOrderDto>> CreateOrderAsync(CreateRadiologyOrderCommand cmd, CancellationToken ct = default)
    {
        var patient = await _patientQueryApi.GetByIdAsync(cmd.PatientId, ct);
        if (patient == null) return Result.Failure<RadiologyOrderDto>("not_found", "Patient not found in MPI.");

        var proc = await _db.Procedures.AsNoTracking().FirstOrDefaultAsync(p => p.Id == cmd.ProcedureId && p.IsActive, ct);
        if (proc == null) return Result.Failure<RadiologyOrderDto>("procedure_not_found", "Radiology procedure not found.");

        var orderNumber = await NextNumberAsync(cmd.OrganizationId, "RAD", ct);
        var accessionNumber = await NextNumberAsync(cmd.OrganizationId, "ACC", ct);

        var order = new RadiologyOrder
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            OrderNumber = orderNumber,
            AccessionNumber = accessionNumber,
            PatientId = cmd.PatientId,
            EncounterId = cmd.EncounterId,
            OrderingDoctorId = cmd.OrderingDoctorId,
            DepartmentId = cmd.DepartmentId,
            ProcedureId = proc.Id,
            ProcedureCode = proc.ProcedureCode,
            ProcedureName = proc.Name,
            Modality = proc.Modality,
            Priority = string.IsNullOrWhiteSpace(cmd.Priority) ? "ROUTINE" : cmd.Priority.Trim().ToUpperInvariant(),
            ClinicalIndication = cmd.ClinicalIndication?.Trim(),
            Status = cmd.ScheduledAtUtc.HasValue ? "SCHEDULED" : "ORDERED",
            ScheduledAtUtc = cmd.ScheduledAtUtc.HasValue ? DateTime.SpecifyKind(cmd.ScheduledAtUtc.Value, DateTimeKind.Utc) : null,
            OrderedAtUtc = DateTime.UtcNow
        };
        order.MarkCreated();

        _db.Orders.Add(order);
        await _db.SaveChangesAsync(ct);

        var invoiceId = await _billingChargeApi.PostChargeLineAsync(new PostChargeLineRequest(
            OrganizationId: cmd.OrganizationId,
            BranchId: cmd.BranchId,
            PatientId: cmd.PatientId,
            EncounterId: cmd.EncounterId,
            AppointmentId: null,
            DepartmentId: cmd.DepartmentId,
            SourceModule: "RADIOLOGY",
            SourceReferenceId: order.Id,
            ChargeMasterCode: null,
            Description: $"Radiology: {proc.Name} ({proc.Modality} / {accessionNumber})",
            Quantity: 1m,
            OverrideUnitPrice: proc.DefaultPrice), ct);

        order.InvoiceId = invoiceId;
        await _db.SaveChangesAsync(ct);

        return Result.Success(MapOrder(order));
    }

    public async Task<Result<RadiologyOrderDto>> AttachDicomStudyAsync(AttachDicomStudyCommand cmd, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cmd.StudyInstanceUid))
            return Result.Failure<RadiologyOrderDto>("validation_error", "StudyInstanceUid is required.");

        var order = await _db.Orders.Include(o => o.Study).Include(o => o.Reports)
            .FirstOrDefaultAsync(o => o.Id == cmd.RadiologyOrderId, ct);
        if (order == null) return Result.Failure<RadiologyOrderDto>("not_found", "Radiology order not found.");

        var uid = cmd.StudyInstanceUid.Trim();
        var viewerUrl = $"{_ohifViewerBaseUrl}?StudyInstanceUIDs={Uri.EscapeDataString(uid)}";

        if (order.Study == null)
        {
            var study = new DicomStudyLink
            {
                OrganizationId = order.OrganizationId,
                BranchId = order.BranchId,
                RadiologyOrderId = order.Id,
                StudyInstanceUid = uid,
                OrthancStudyId = cmd.OrthancStudyId?.Trim(),
                Modality = string.IsNullOrWhiteSpace(cmd.Modality) ? order.Modality : cmd.Modality.Trim().ToUpperInvariant(),
                SeriesCount = Math.Max(1, cmd.SeriesCount),
                InstanceCount = Math.Max(1, cmd.InstanceCount),
                ViewerUrl = viewerUrl,
                AcquiredByUserId = cmd.AcquiredByUserId,
                AcquiredAtUtc = DateTime.UtcNow
            };
            order.Study = study;
            _db.DicomStudies.Add(study);
        }
        else
        {
            order.Study.StudyInstanceUid = uid;
            order.Study.OrthancStudyId = cmd.OrthancStudyId?.Trim();
            order.Study.SeriesCount = Math.Max(1, cmd.SeriesCount);
            order.Study.InstanceCount = Math.Max(1, cmd.InstanceCount);
            order.Study.ViewerUrl = viewerUrl;
        }

        order.MarkStudyAttached(uid, viewerUrl);
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapOrder(order));
    }

    public async Task<Result<RadiologyReportDto>> SaveDraftReportAsync(
        Guid orderId, string findings, string impression, bool isCriticalFinding, Guid radiologistId, CancellationToken ct = default)
    {
        var order = await _db.Orders.Include(o => o.Reports).FirstOrDefaultAsync(o => o.Id == orderId, ct);
        if (order == null) return Result.Failure<RadiologyReportDto>("not_found", "Radiology order not found.");

        var current = order.Reports.FirstOrDefault(r => r.IsCurrent);
        if (current != null && current.Status is "FINALIZED" or "AMENDED")
            return Result.Failure<RadiologyReportDto>("report_finalized", "Finalized radiology reports are immutable; create a signed addendum instead.");

        if (current == null)
        {
            current = new RadiologyReport
            {
                OrganizationId = order.OrganizationId,
                BranchId = order.BranchId,
                RadiologyOrderId = order.Id,
                Version = 1,
                IsCurrent = true,
                Findings = findings.Trim(),
                Impression = impression.Trim(),
                IsCriticalFinding = isCriticalFinding,
                Status = "DRAFT",
                AuthorRadiologistId = radiologistId
            };
            order.Reports.Add(current);
            _db.Reports.Add(current);
        }
        else
        {
            current.Findings = findings.Trim();
            current.Impression = impression.Trim();
            current.IsCriticalFinding = isCriticalFinding;
            current.AuthorRadiologistId = radiologistId;
        }

        order.Status = "REPORT_DRAFT";
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapReport(current));
    }

    public async Task<Result<RadiologyReportDto>> FinalizeReportAsync(Guid orderId, Guid radiologistId, CancellationToken ct = default)
    {
        var order = await _db.Orders.Include(o => o.Reports).FirstOrDefaultAsync(o => o.Id == orderId, ct);
        if (order == null) return Result.Failure<RadiologyReportDto>("not_found", "Radiology order not found.");

        var current = order.Reports.FirstOrDefault(r => r.IsCurrent);
        if (current == null) return Result.Failure<RadiologyReportDto>("no_draft", "Save a draft radiology report before finalizing.");
        if (current.Status is "FINALIZED" or "AMENDED")
            return Result.Failure<RadiologyReportDto>("already_finalized", "Radiology report is already finalized.");

        current.FinalizeReport(order, radiologistId);
        order.Status = "FINALIZED";

        await _db.SaveChangesAsync(ct);
        return Result.Success(MapReport(current));
    }

    public async Task<Result<RadiologyReportDto>> AddReportAddendumAsync(
        Guid orderId, string findings, string impression, bool isCriticalFinding, string addendumReason, Guid radiologistId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(addendumReason))
            return Result.Failure<RadiologyReportDto>("validation_error", "AddendumReason is required.");

        var order = await _db.Orders.Include(o => o.Reports).FirstOrDefaultAsync(o => o.Id == orderId, ct);
        if (order == null) return Result.Failure<RadiologyReportDto>("not_found", "Radiology order not found.");

        var prior = order.Reports.FirstOrDefault(r => r.IsCurrent);
        if (prior == null || prior.Status == "DRAFT")
            return Result.Failure<RadiologyReportDto>("not_finalized", "Report must be finalized before adding a versioned addendum.");

        prior.IsCurrent = false;
        var next = new RadiologyReport
        {
            OrganizationId = order.OrganizationId,
            BranchId = order.BranchId,
            RadiologyOrderId = order.Id,
            Version = prior.Version + 1,
            IsCurrent = true,
            Findings = findings.Trim(),
            Impression = impression.Trim(),
            IsCriticalFinding = isCriticalFinding,
            AuthorRadiologistId = radiologistId,
            AddendumReason = addendumReason.Trim()
        };
        next.FinalizeReport(order, radiologistId);

        order.Reports.Add(next);
        _db.Reports.Add(next);
        await _db.SaveChangesAsync(ct);

        return Result.Success(MapReport(next));
    }

    public static RadiologyProcedureDto MapProcedure(RadiologyProcedure p) => new(
        p.Id, p.OrganizationId, p.ProcedureCode, p.Name, p.Modality, p.BodyPart,
        p.CptCode, p.DefaultPrice, p.TurnaroundHours, p.IsActive);

    public static RadiologyReportDto MapReport(RadiologyReport r) => new(
        r.Id, r.RadiologyOrderId, r.Version, r.IsCurrent, r.Findings, r.Impression,
        r.IsCriticalFinding, r.Status, r.AuthorRadiologistId, r.FinalizedByRadiologistId,
        r.FinalizedAtUtc, r.AddendumReason, r.CreatedAtUtc);

    public static RadiologyOrderDto MapOrder(RadiologyOrder o)
    {
        var history = o.Reports.OrderByDescending(r => r.Version).Select(MapReport).ToList();
        return new RadiologyOrderDto(
            o.Id, o.OrderNumber, o.AccessionNumber, o.BranchId, o.PatientId, o.EncounterId,
            o.OrderingDoctorId, o.ProcedureId, o.ProcedureCode, o.ProcedureName, o.Modality,
            o.Priority, o.ClinicalIndication, o.Status, o.ScheduledAtUtc, o.InvoiceId, o.OrderedAtUtc,
            o.Study == null ? null : new DicomStudyLinkDto(
                o.Study.Id, o.Study.RadiologyOrderId, o.Study.StudyInstanceUid, o.Study.OrthancStudyId,
                o.Study.Modality, o.Study.SeriesCount, o.Study.InstanceCount, o.Study.ViewerUrl, o.Study.AcquiredAtUtc),
            history.FirstOrDefault(r => r.IsCurrent),
            history);
    }
}

public static class RadiologyModuleRegistration
{
    public static IServiceCollection AddRadiologyModule(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<RadiologyModuleDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", RadiologyModuleDbContext.Schema));
            options.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });

        services.AddScoped<IRadiologyModuleSeeder, RadiologyModuleSeeder>();
        services.AddScoped<RadiologyWorkflowService>();
        services.AddScoped<IRadiologyQueryApi>(sp => sp.GetRequiredService<RadiologyWorkflowService>());
        return services;
    }
}

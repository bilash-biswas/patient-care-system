using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Assets.Contracts;
using HospitalErp.Modules.Assets.Module.Data;
using HospitalErp.Modules.Assets.Module.Domain;
using HospitalErp.Modules.Finance.Contracts;
using HospitalErp.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HospitalErp.Modules.Assets.Module.Services;

public sealed record RegisterAssetCommand(
    Guid OrganizationId,
    Guid BranchId,
    string AssetTag,
    string Name,
    string Category,
    string Manufacturer,
    string Model,
    string SerialNumber,
    Guid? DepartmentId,
    string? LocationLabel,
    DateOnly PurchaseDate,
    decimal PurchaseCost,
    DateOnly? WarrantyExpiryDate,
    int CalibrationIntervalDays = 180,
    DateOnly? NextCalibrationDueDate = null,
    DateOnly? NextPmDueDate = null);

public sealed record OpenWorkOrderCommand(
    Guid AssetId,
    string WorkOrderType, // PREVENTIVE, CALIBRATION, BREAKDOWN, SAFETY_INSPECTION
    string Priority,
    string Description,
    string? AssignedEngineerName = null);

public sealed record CompleteWorkOrderCommand(
    Guid WorkOrderId,
    string ResolutionNotes,
    decimal PartsCost,
    decimal LaborCost,
    Guid? ActorUserId = null);

public sealed class AssetManagementService : IBiomedicalMaintenanceAlertJob
{
    private readonly AssetsModuleDbContext _db;
    private readonly IFinanceGlApi _financeGlApi;
    private readonly ILogger<AssetManagementService> _logger;

    public AssetManagementService(
        AssetsModuleDbContext db,
        IFinanceGlApi financeGlApi,
        ILogger<AssetManagementService> logger)
    {
        _db = db;
        _financeGlApi = financeGlApi;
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
            counter = new AssetSequenceCounter { OrganizationId = organizationId, Prefix = norm, Year = year, LastValue = 1 };
            _db.SequenceCounters.Add(counter);
        }
        else
        {
            counter.LastValue += 1;
        }

        await _db.SaveChangesAsync(ct);
        return $"{norm}-{year}-{counter.LastValue:D6}";
    }

    public async Task<Result<BiomedicalAssetDto>> RegisterAssetAsync(RegisterAssetCommand cmd, CancellationToken ct = default)
    {
        var tag = cmd.AssetTag.Trim().ToUpperInvariant();
        var exists = await _db.Assets.IgnoreQueryFilters()
            .AnyAsync(a => a.OrganizationId == cmd.OrganizationId && a.AssetTag == tag && !a.IsDeleted, ct);
        if (exists) return Result.Failure<BiomedicalAssetDto>("duplicate_tag", $"Asset tag '{tag}' already exists.");

        var calDays = Math.Clamp(cmd.CalibrationIntervalDays, 30, 1095);
        var purchaseDate = cmd.PurchaseDate == default ? DateOnly.FromDateTime(DateTime.UtcNow) : cmd.PurchaseDate;

        var asset = new BiomedicalAsset
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            AssetTag = tag,
            Name = cmd.Name.Trim(),
            Category = cmd.Category.Trim().ToUpperInvariant(),
            Manufacturer = cmd.Manufacturer.Trim(),
            Model = cmd.Model.Trim(),
            SerialNumber = cmd.SerialNumber.Trim(),
            DepartmentId = cmd.DepartmentId,
            LocationLabel = cmd.LocationLabel?.Trim(),
            PurchaseDate = purchaseDate,
            PurchaseCost = cmd.PurchaseCost,
            WarrantyExpiryDate = cmd.WarrantyExpiryDate,
            CalibrationIntervalDays = calDays,
            NextCalibrationDueDate = cmd.NextCalibrationDueDate ?? purchaseDate.AddDays(calDays),
            NextPmDueDate = cmd.NextPmDueDate ?? purchaseDate.AddDays(90),
            Status = "OPERATIONAL"
        };

        _db.Assets.Add(asset);
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapAsset(asset));
    }

    public async Task<Result<MaintenanceWorkOrderDto>> OpenWorkOrderAsync(OpenWorkOrderCommand cmd, CancellationToken ct = default)
    {
        var asset = await _db.Assets.FirstOrDefaultAsync(a => a.Id == cmd.AssetId, ct);
        if (asset == null) return Result.Failure<MaintenanceWorkOrderDto>("not_found", "Biomedical asset not found.");

        var woNumber = await NextNumberAsync(asset.OrganizationId, "WO", ct);
        var woType = string.IsNullOrWhiteSpace(cmd.WorkOrderType) ? "PREVENTIVE" : cmd.WorkOrderType.Trim().ToUpperInvariant();
        var wo = new MaintenanceWorkOrder
        {
            OrganizationId = asset.OrganizationId,
            BranchId = asset.BranchId,
            WorkOrderNumber = woNumber,
            AssetId = asset.Id,
            WorkOrderType = woType,
            Priority = string.IsNullOrWhiteSpace(cmd.Priority) ? "MEDIUM" : cmd.Priority.Trim().ToUpperInvariant(),
            Status = "OPEN",
            Description = cmd.Description.Trim(),
            AssignedEngineerName = cmd.AssignedEngineerName?.Trim(),
            OpenedAtUtc = DateTime.UtcNow
        };

        if (woType == "BREAKDOWN")
        {
            asset.Status = "UNDER_MAINTENANCE";
            wo.MarkBreakdown(asset.AssetTag);
        }

        _db.WorkOrders.Add(wo);
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapWorkOrder(wo));
    }

    public async Task<Result<MaintenanceWorkOrderDto>> CompleteWorkOrderAsync(CompleteWorkOrderCommand cmd, CancellationToken ct = default)
    {
        var wo = await _db.WorkOrders.Include(w => w.Asset).FirstOrDefaultAsync(w => w.Id == cmd.WorkOrderId, ct);
        if (wo == null) return Result.Failure<MaintenanceWorkOrderDto>("not_found", "Maintenance work order not found.");
        if (wo.Status == "COMPLETED")
            return Result.Failure<MaintenanceWorkOrderDto>("already_completed", "Work order is already completed.");

        wo.ResolutionNotes = cmd.ResolutionNotes.Trim();
        wo.PartsCost = Math.Max(0m, cmd.PartsCost);
        wo.LaborCost = Math.Max(0m, cmd.LaborCost);
        wo.MarkCompleted();

        // Restore asset operational status & roll forward calibration/PM schedule
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (wo.Asset.Status == "UNDER_MAINTENANCE") wo.Asset.Status = "OPERATIONAL";
        if (wo.WorkOrderType == "CALIBRATION")
            wo.Asset.NextCalibrationDueDate = today.AddDays(wo.Asset.CalibrationIntervalDays);
        else if (wo.WorkOrderType == "PREVENTIVE")
            wo.Asset.NextPmDueDate = today.AddDays(90);

        var totalCost = wo.PartsCost + wo.LaborCost;
        if (totalCost > 0m)
        {
            var glRes = await _financeGlApi.PostJournalEntryAsync(new PostJournalEntryCommand(
                OrganizationId: wo.OrganizationId,
                BranchId: wo.BranchId,
                EntryDate: today,
                SourceModule: "ASSETS",
                SourceReferenceId: wo.Id,
                Memo: $"Biomedical Maintenance {wo.WorkOrderNumber} ({wo.Asset.AssetTag})",
                IdempotencyKey: $"WO-COST-{wo.Id:N}",
                Lines: new[]
                {
                    new JournalLineInput("5200", totalCost, 0m, $"Maintenance Cost {wo.Asset.AssetTag}"),
                    new JournalLineInput("2000", 0m, totalCost, $"Service Vendor Payable {wo.WorkOrderNumber}")
                },
                PostedByUserId: cmd.ActorUserId), ct);

            if (glRes.IsSuccess) wo.GlJournalEntryId = glRes.Value!.Id;
        }

        await _db.SaveChangesAsync(ct);
        return Result.Success(MapWorkOrder(wo));
    }

    public async Task<MaintenanceComplianceSummaryDto> GetComplianceAlertsAsync(Guid? branchId, int daysAhead = 14, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var soonCutoff = today.AddDays(Math.Clamp(daysAhead, 1, 90));

        var query = _db.Assets.AsNoTracking().Where(a => a.Status != "DECOMMISSIONED");
        query = branchId.HasValue
            ? query.Where(a => a.BranchId == branchId.Value)
            : query.IgnoreQueryFilters().Where(a => !a.IsDeleted && a.Status != "DECOMMISSIONED");

        var assets = await query.ToListAsync(ct);
        var alerts = new List<AssetComplianceAlertDto>();

        foreach (var a in assets)
        {
            if (a.Status is "UNDER_MAINTENANCE" or "OUT_OF_SERVICE")
                alerts.Add(new AssetComplianceAlertDto("DOWNTIME", a.BranchId, a.Id, a.AssetTag, a.Name, null, a.Status));

            if (a.NextCalibrationDueDate.HasValue)
            {
                if (a.NextCalibrationDueDate.Value < today)
                    alerts.Add(new AssetComplianceAlertDto("CALIBRATION_OVERDUE", a.BranchId, a.Id, a.AssetTag, a.Name, a.NextCalibrationDueDate, a.Status));
                else if (a.NextCalibrationDueDate.Value <= soonCutoff)
                    alerts.Add(new AssetComplianceAlertDto("CALIBRATION_DUE_SOON", a.BranchId, a.Id, a.AssetTag, a.Name, a.NextCalibrationDueDate, a.Status));
            }

            if (a.NextPmDueDate.HasValue && a.NextPmDueDate.Value < today)
                alerts.Add(new AssetComplianceAlertDto("PM_OVERDUE", a.BranchId, a.Id, a.AssetTag, a.Name, a.NextPmDueDate, a.Status));
        }

        return new MaintenanceComplianceSummaryDto(
            DateTime.UtcNow,
            alerts.Count(x => x.AlertType == "CALIBRATION_OVERDUE"),
            alerts.Count(x => x.AlertType == "CALIBRATION_DUE_SOON"),
            alerts.Count(x => x.AlertType == "PM_OVERDUE"),
            alerts.Count(x => x.AlertType == "DOWNTIME"),
            alerts);
    }

    public async Task<MaintenanceComplianceSummaryDto> RunDailyComplianceScanAsync(CancellationToken ct = default)
    {
        var summary = await GetComplianceAlertsAsync(null, 14, ct);
        _logger.LogInformation(
            "Biomedical CMMS daily compliance scan: OverdueCal={Cal}, DueSoon={Soon}, OverduePm={Pm}, Downtime={Down}",
            summary.OverdueCalibrationCount, summary.UpcomingCalibrationCount, summary.OverduePmCount, summary.DowntimeAssetCount);
        return summary;
    }

    public static BiomedicalAssetDto MapAsset(BiomedicalAsset a) => new(
        a.Id, a.BranchId, a.AssetTag, a.Name, a.Category, a.Manufacturer, a.Model,
        a.SerialNumber, a.DepartmentId, a.LocationLabel, a.PurchaseDate, a.PurchaseCost,
        a.WarrantyExpiryDate, a.CalibrationIntervalDays, a.NextCalibrationDueDate, a.NextPmDueDate, a.Status);

    public static MaintenanceWorkOrderDto MapWorkOrder(MaintenanceWorkOrder w) => new(
        w.Id, w.WorkOrderNumber, w.BranchId, w.AssetId, w.WorkOrderType, w.Priority, w.Status,
        w.Description, w.AssignedEngineerName, w.ResolutionNotes, w.PartsCost, w.LaborCost,
        w.GlJournalEntryId, w.OpenedAtUtc, w.CompletedAtUtc);
}

public static class AssetsModuleRegistration
{
    public static IServiceCollection AddAssetsModule(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<AssetsModuleDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", AssetsModuleDbContext.Schema));
            options.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });

        services.AddScoped<AssetManagementService>();
        services.AddScoped<IBiomedicalMaintenanceAlertJob>(sp => sp.GetRequiredService<AssetManagementService>());
        return services;
    }
}

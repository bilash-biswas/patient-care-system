using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Assets.Contracts;

public interface IBiomedicalMaintenanceAlertJob
{
    Task<MaintenanceComplianceSummaryDto> RunDailyComplianceScanAsync(CancellationToken ct = default);
}

public sealed record BiomedicalAssetDto(
    Guid Id,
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
    int CalibrationIntervalDays,
    DateOnly? NextCalibrationDueDate,
    DateOnly? NextPmDueDate,
    string Status);

public sealed record MaintenanceWorkOrderDto(
    Guid Id,
    string WorkOrderNumber,
    Guid BranchId,
    Guid AssetId,
    string WorkOrderType,
    string Priority,
    string Status,
    string Description,
    string? AssignedEngineerName,
    string? ResolutionNotes,
    decimal PartsCost,
    decimal LaborCost,
    Guid? GlJournalEntryId,
    DateTime OpenedAtUtc,
    DateTime? CompletedAtUtc);

public sealed record AssetComplianceAlertDto(
    string AlertType, // CALIBRATION_OVERDUE, CALIBRATION_DUE_SOON, PM_OVERDUE, DOWNTIME
    Guid BranchId,
    Guid AssetId,
    string AssetTag,
    string AssetName,
    DateOnly? DueDate,
    string CurrentStatus);

public sealed record MaintenanceComplianceSummaryDto(
    DateTime CheckedAtUtc,
    int OverdueCalibrationCount,
    int UpcomingCalibrationCount,
    int OverduePmCount,
    int DowntimeAssetCount,
    IReadOnlyList<AssetComplianceAlertDto> Alerts);

public sealed record AssetBreakdownReportedDomainEvent(
    Guid WorkOrderId,
    Guid AssetId,
    Guid BranchId,
    string AssetTag,
    string Priority) : DomainEventBase;

public sealed record MaintenanceWorkOrderCompletedDomainEvent(
    Guid WorkOrderId,
    Guid AssetId,
    Guid BranchId,
    string WorkOrderType,
    decimal TotalCost) : DomainEventBase;

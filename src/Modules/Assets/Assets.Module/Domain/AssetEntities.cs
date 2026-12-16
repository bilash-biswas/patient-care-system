using HospitalErp.Modules.Assets.Contracts;
using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Assets.Module.Domain;

public sealed class BiomedicalAsset : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string AssetTag { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "MONITOR"; // VENTILATOR, IMAGING, DEFIBRILLATOR, LAB_ANALYZER, INFUSION_PUMP, MONITOR
    public string Manufacturer { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string SerialNumber { get; set; } = string.Empty;
    public Guid? DepartmentId { get; set; }
    public string? LocationLabel { get; set; }
    public DateOnly PurchaseDate { get; set; }
    public decimal PurchaseCost { get; set; }
    public DateOnly? WarrantyExpiryDate { get; set; }
    public int CalibrationIntervalDays { get; set; } = 180;
    public DateOnly? NextCalibrationDueDate { get; set; }
    public DateOnly? NextPmDueDate { get; set; }
    public string Status { get; set; } = "OPERATIONAL"; // OPERATIONAL, UNDER_MAINTENANCE, OUT_OF_SERVICE, DECOMMISSIONED

    public ICollection<MaintenanceWorkOrder> WorkOrders { get; set; } = new List<MaintenanceWorkOrder>();
}

public sealed class MaintenanceWorkOrder : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string WorkOrderNumber { get; set; } = string.Empty;
    public Guid AssetId { get; set; }
    public string WorkOrderType { get; set; } = "PREVENTIVE"; // PREVENTIVE, CALIBRATION, BREAKDOWN, SAFETY_INSPECTION
    public string Priority { get; set; } = "MEDIUM"; // LOW, MEDIUM, HIGH, CRITICAL
    public string Status { get; set; } = "OPEN"; // OPEN, IN_PROGRESS, COMPLETED, CANCELLED
    public string Description { get; set; } = string.Empty;
    public string? AssignedEngineerName { get; set; }
    public string? ResolutionNotes { get; set; }
    public decimal PartsCost { get; set; }
    public decimal LaborCost { get; set; }
    public Guid? GlJournalEntryId { get; set; }
    public DateTime OpenedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }

    public BiomedicalAsset Asset { get; set; } = null!;

    public void MarkBreakdown(string assetTag)
    {
        RaiseDomainEvent(new AssetBreakdownReportedDomainEvent(Id, AssetId, BranchId, assetTag, Priority));
    }

    public void MarkCompleted()
    {
        Status = "COMPLETED";
        CompletedAtUtc = DateTime.UtcNow;
        RaiseDomainEvent(new MaintenanceWorkOrderCompletedDomainEvent(Id, AssetId, BranchId, WorkOrderType, PartsCost + LaborCost));
    }
}

public sealed class AssetSequenceCounter
{
    public Guid OrganizationId { get; set; }
    public string Prefix { get; set; } = "WO";
    public int Year { get; set; }
    public long LastValue { get; set; }
}

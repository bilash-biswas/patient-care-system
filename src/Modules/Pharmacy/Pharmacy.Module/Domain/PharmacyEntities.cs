using HospitalErp.Modules.Pharmacy.Contracts;
using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Pharmacy.Module.Domain;

public sealed class DrugFormularyItem : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public string DrugCode { get; set; } = string.Empty;
    public string GenericName { get; set; } = string.Empty;
    public string? BrandName { get; set; }
    public string Strength { get; set; } = string.Empty;
    public string DosageForm { get; set; } = "TABLET"; // TABLET, CAPSULE, SYRUP, INJECTION, INHALER, CREAM
    public string? AtcCode { get; set; }
    public bool IsControlledSubstance { get; set; }
    public int ReorderLevel { get; set; } = 20;
    public decimal DefaultUnitPrice { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class DrugBatch : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid FormularyItemId { get; set; }
    public string StoreLocationCode { get; set; } = "MAIN_PHARMACY";
    public string BatchNumber { get; set; } = string.Empty;
    public DateOnly ExpiryDate { get; set; }
    public decimal QuantityOnHand { get; set; }
    public decimal QuantityReserved { get; set; }
    public decimal UnitCost { get; set; }
    public decimal SellingPrice { get; set; }
    public Guid? SupplierId { get; set; } // Stage 4 Procurement extension seam
    public DateTime ReceivedAtUtc { get; set; } = DateTime.UtcNow;

    public DrugFormularyItem FormularyItem { get; set; } = null!;

    public decimal AvailableQuantity => Math.Max(0m, QuantityOnHand - QuantityReserved);
}

public sealed class DispenseOrder : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string DispenseNumber { get; set; } = string.Empty;
    public Guid PatientId { get; set; }
    public Guid? PrescriptionId { get; set; }
    public Guid? EncounterId { get; set; }
    public Guid? DispensedByUserId { get; set; }
    public Guid? InvoiceId { get; set; }
    public string Status { get; set; } = "DISPENSED"; // DISPENSED, RETURNED
    public decimal TotalAmount { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public DateTime DispensedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<DispenseItem> Items { get; set; } = new List<DispenseItem>();

    public void MarkDispensed()
    {
        RaiseDomainEvent(new MedicationDispensedDomainEvent(Id, BranchId, PatientId, PrescriptionId, EncounterId, DispenseNumber, TotalAmount));
    }
}

public sealed class DispenseItem : Entity
{
    public Guid DispenseOrderId { get; set; }
    public Guid FormularyItemId { get; set; }
    public string DrugCode { get; set; } = string.Empty;
    public string GenericName { get; set; } = string.Empty;
    public Guid DrugBatchId { get; set; }
    public string BatchNumber { get; set; } = string.Empty;
    public DateOnly BatchExpiryDate { get; set; }
    public decimal QuantityDispensed { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }

    public DispenseOrder DispenseOrder { get; set; } = null!;
}

public sealed class StockMovement : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid FormularyItemId { get; set; }
    public Guid DrugBatchId { get; set; }
    public string StoreLocationCode { get; set; } = "MAIN_PHARMACY";
    public string MovementType { get; set; } = "GRN_IN"; // OPENING, GRN_IN, DISPENSE_OUT, RETURN_IN, ADJUSTMENT, EXPIRED_WRITEOFF, TRANSFER
    public decimal QuantityDelta { get; set; }
    public decimal BalanceAfter { get; set; }
    public string ReferenceType { get; set; } = "MANUAL";
    public Guid? ReferenceId { get; set; }
    public string? Notes { get; set; }
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class PharmacyRefillRequest : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PatientId { get; set; }
    public Guid PrescriptionId { get; set; }
    public string Status { get; set; } = "PENDING"; // PENDING, APPROVED, DENIED
    public string? Notes { get; set; }
    public Guid? DecidedByUserId { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
    public string? DecisionNotes { get; set; }
}

public sealed class PharmacySequenceCounter
{
    public Guid OrganizationId { get; set; }
    public string Prefix { get; set; } = "DSP";
    public int Year { get; set; }
    public long LastValue { get; set; }
}

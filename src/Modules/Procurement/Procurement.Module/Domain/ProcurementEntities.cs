using HospitalErp.Modules.Procurement.Contracts;
using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Procurement.Module.Domain;

public sealed class Vendor : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public string VendorCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "MEDICAL_CONSUMABLES"; // PHARMACEUTICAL, MEDICAL_CONSUMABLES, BIOMEDICAL_EQUIPMENT, LAB_REAGENTS
    public string? TaxId { get; set; }
    public int PaymentTermsDays { get; set; } = 30;
    public string? ContactEmail { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class PurchaseRequisition : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string PrNumber { get; set; } = string.Empty;
    public Guid? DepartmentId { get; set; }
    public Guid RequestedByUserId { get; set; }
    public string Status { get; set; } = "SUBMITTED"; // SUBMITTED, APPROVED, REJECTED, CONVERTED_TO_PO
    public string? Notes { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }

    public ICollection<PurchaseRequisitionLine> Lines { get; set; } = new List<PurchaseRequisitionLine>();
}

public sealed class PurchaseRequisitionLine : Entity
{
    public Guid PurchaseRequisitionId { get; set; }
    public string ItemCode { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public string Unit { get; set; } = "BOX";
    public decimal QuantityRequested { get; set; }
    public decimal EstimatedUnitCost { get; set; }

    public PurchaseRequisition Requisition { get; set; } = null!;
}

public sealed class PurchaseOrder : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string PoNumber { get; set; } = string.Empty;
    public Guid VendorId { get; set; }
    public Guid? PurchaseRequisitionId { get; set; }
    public string Status { get; set; } = "ISSUED"; // ISSUED, PARTIALLY_RECEIVED, RECEIVED, CANCELLED
    public decimal SubtotalAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public DateOnly ExpectedDeliveryDate { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7));
    public DateTime IssuedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<PurchaseOrderLine> Lines { get; set; } = new List<PurchaseOrderLine>();

    public void MarkIssued()
    {
        RaiseDomainEvent(new PurchaseOrderIssuedDomainEvent(Id, BranchId, VendorId, PoNumber, TotalAmount));
    }
}

public sealed class PurchaseOrderLine : Entity
{
    public Guid PurchaseOrderId { get; set; }
    public string ItemCode { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    public decimal QuantityOrdered { get; set; }
    public decimal QuantityReceived { get; set; }
    public decimal UnitCost { get; set; }
    public decimal LineTotal { get; set; }

    public PurchaseOrder PurchaseOrder { get; set; } = null!;
}

public sealed class GoodsReceiptNote : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string GrnNumber { get; set; } = string.Empty;
    public Guid PurchaseOrderId { get; set; }
    public Guid VendorId { get; set; }
    public string VendorInvoiceNumber { get; set; } = string.Empty;
    public Guid? ReceivedByUserId { get; set; }
    public decimal TotalReceivedValue { get; set; }
    public Guid? GlJournalEntryId { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public DateTime ReceivedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<GoodsReceiptLine> Lines { get; set; } = new List<GoodsReceiptLine>();

    public void MarkPosted()
    {
        RaiseDomainEvent(new GoodsReceiptPostedDomainEvent(Id, PurchaseOrderId, BranchId, GrnNumber, TotalReceivedValue));
    }
}

public sealed class GoodsReceiptLine : Entity
{
    public Guid GoodsReceiptNoteId { get; set; }
    public Guid PurchaseOrderLineId { get; set; }
    public string ItemCode { get; set; } = string.Empty;
    public string? BatchNumber { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public decimal QuantityReceived { get; set; }
    public decimal UnitCost { get; set; }
    public decimal LineTotal { get; set; }

    public GoodsReceiptNote GoodsReceiptNote { get; set; } = null!;
}

public sealed class ProcurementSequenceCounter
{
    public Guid OrganizationId { get; set; }
    public string Prefix { get; set; } = "PO";
    public int Year { get; set; }
    public long LastValue { get; set; }
}

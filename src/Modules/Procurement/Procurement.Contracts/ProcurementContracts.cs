using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Procurement.Contracts;

public interface IProcurementModuleSeeder
{
    Task SeedAsync(CancellationToken ct = default);
}

public sealed record VendorDto(
    Guid Id,
    Guid OrganizationId,
    string VendorCode,
    string Name,
    string Category,
    string? TaxId,
    int PaymentTermsDays,
    string? ContactEmail,
    bool IsActive);

public sealed record PurchaseRequisitionLineDto(
    Guid Id,
    string ItemCode,
    string ItemName,
    string Unit,
    decimal QuantityRequested,
    decimal EstimatedUnitCost);

public sealed record PurchaseRequisitionDto(
    Guid Id,
    string PrNumber,
    Guid BranchId,
    Guid? DepartmentId,
    Guid RequestedByUserId,
    string Status,
    string? Notes,
    Guid? ApprovedByUserId,
    DateTime? ApprovedAtUtc,
    DateTime CreatedAtUtc,
    IReadOnlyList<PurchaseRequisitionLineDto> Lines);

public sealed record PurchaseOrderLineDto(
    Guid Id,
    string ItemCode,
    string ItemName,
    decimal QuantityOrdered,
    decimal QuantityReceived,
    decimal UnitCost,
    decimal LineTotal);

public sealed record PurchaseOrderDto(
    Guid Id,
    string PoNumber,
    Guid BranchId,
    Guid VendorId,
    Guid? PurchaseRequisitionId,
    string Status,
    decimal SubtotalAmount,
    decimal TaxAmount,
    decimal TotalAmount,
    DateOnly ExpectedDeliveryDate,
    DateTime IssuedAtUtc,
    IReadOnlyList<PurchaseOrderLineDto> Lines);

public sealed record GoodsReceiptLineDto(
    Guid Id,
    Guid PurchaseOrderLineId,
    string ItemCode,
    string? BatchNumber,
    DateOnly? ExpiryDate,
    decimal QuantityReceived,
    decimal UnitCost,
    decimal LineTotal);

public sealed record GoodsReceiptNoteDto(
    Guid Id,
    string GrnNumber,
    Guid BranchId,
    Guid PurchaseOrderId,
    Guid VendorId,
    string VendorInvoiceNumber,
    decimal TotalReceivedValue,
    Guid? GlJournalEntryId,
    DateTime ReceivedAtUtc,
    IReadOnlyList<GoodsReceiptLineDto> Lines);

public sealed record PurchaseOrderIssuedDomainEvent(
    Guid PurchaseOrderId,
    Guid BranchId,
    Guid VendorId,
    string PoNumber,
    decimal TotalAmount) : DomainEventBase;

public sealed record GoodsReceiptPostedDomainEvent(
    Guid GrnId,
    Guid PurchaseOrderId,
    Guid BranchId,
    string GrnNumber,
    decimal TotalReceivedValue) : DomainEventBase;

using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Billing.Contracts;

public interface IBillingModuleSeeder
{
    Task SeedAsync(CancellationToken ct = default);
}

public interface IBillingChargeApi
{
    Task<Guid> PostChargeLineAsync(PostChargeLineRequest request, CancellationToken ct = default);
    Task<ErpInvoiceDto?> GetEncounterInvoiceAsync(Guid encounterId, CancellationToken ct = default);
}

public sealed record PostChargeLineRequest(
    Guid OrganizationId,
    Guid BranchId,
    Guid PatientId,
    Guid? EncounterId,
    Guid? AppointmentId,
    Guid? DepartmentId,
    string SourceModule, // OPD, PHARMACY, LAB, IPD, ER, MANUAL
    Guid? SourceReferenceId,
    string? ChargeMasterCode,
    string Description,
    decimal Quantity,
    decimal? OverrideUnitPrice = null);

public sealed record ChargeMasterItemDto(
    Guid Id,
    Guid OrganizationId,
    Guid? BranchId,
    string ItemCode,
    string Name,
    string ServiceCategory,
    string? CptCode,
    decimal UnitPrice,
    decimal TaxRatePct,
    string? GlRevenueAccountCode,
    bool IsActive);

public sealed record InvoiceLineDto(
    Guid Id,
    string SourceModule,
    Guid? SourceReferenceId,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    decimal TaxAmount,
    decimal LineTotal,
    Guid? DepartmentId);

public sealed record PaymentTransactionDto(
    Guid Id,
    string ReceiptNumber,
    string PaymentMethod,
    string TransactionType,
    decimal Amount,
    string Currency,
    string Status,
    string? ExternalGatewayId,
    DateTime ProcessedAtUtc);

public sealed record ErpInvoiceDto(
    Guid Id,
    string InvoiceNumber,
    Guid BranchId,
    Guid PatientId,
    Guid? EncounterId,
    Guid? AppointmentId,
    string PayerType,
    string Currency,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal TaxAmount,
    decimal TotalAmount,
    decimal InsurancePayable,
    decimal PatientPayable,
    decimal PaidAmount,
    decimal BalanceDue,
    string Status,
    DateOnly DueDate,
    DateTime IssuedAtUtc,
    DateTime? PaidAtUtc,
    IReadOnlyList<InvoiceLineDto> Lines,
    IReadOnlyList<PaymentTransactionDto> Payments);

public sealed record CashierShiftDto(
    Guid Id,
    Guid BranchId,
    Guid CashierUserId,
    DateTime OpenedAtUtc,
    DateTime? ClosedAtUtc,
    decimal OpeningFloat,
    decimal ExpectedCash,
    decimal? CountedCash,
    decimal? Variance,
    string Status);

public sealed record InvoicePaidDomainEvent(
    Guid InvoiceId,
    Guid BranchId,
    Guid PatientId,
    Guid? AppointmentId,
    Guid? EncounterId,
    decimal TotalPaid) : DomainEventBase;

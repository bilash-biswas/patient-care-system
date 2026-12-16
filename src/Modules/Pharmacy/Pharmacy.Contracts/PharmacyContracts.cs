using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Pharmacy.Contracts;

public interface IPharmacyModuleSeeder
{
    Task SeedAsync(CancellationToken ct = default);
}

public interface IFormularyQueryApi
{
    Task<DrugFormularyItemDto?> GetByIdAsync(Guid formularyItemId, CancellationToken ct = default);
    Task<DrugFormularyItemDto?> GetByCodeAsync(Guid organizationId, string drugCode, CancellationToken ct = default);
}

public interface IPharmacyAlertJob
{
    Task<PharmacyAlertSummaryDto> RunDailyAlertsAsync(CancellationToken ct = default);
}

public sealed record DrugFormularyItemDto(
    Guid Id,
    Guid OrganizationId,
    string DrugCode,
    string GenericName,
    string? BrandName,
    string Strength,
    string DosageForm,
    string? AtcCode,
    bool IsControlledSubstance,
    int ReorderLevel,
    decimal DefaultUnitPrice,
    bool IsActive);

public sealed record DrugBatchDto(
    Guid Id,
    Guid BranchId,
    Guid FormularyItemId,
    string DrugCode,
    string GenericName,
    string StoreLocationCode,
    string BatchNumber,
    DateOnly ExpiryDate,
    decimal QuantityOnHand,
    decimal QuantityReserved,
    decimal UnitCost,
    decimal SellingPrice,
    Guid? SupplierId,
    DateTime ReceivedAtUtc);

public sealed record DispenseItemDto(
    Guid Id,
    Guid FormularyItemId,
    string DrugCode,
    string GenericName,
    Guid DrugBatchId,
    string BatchNumber,
    DateOnly BatchExpiryDate,
    decimal QuantityDispensed,
    decimal UnitPrice,
    decimal LineTotal);

public sealed record PharmacyAllergyWarningDto(
    string DrugName,
    string AllergenSubstance,
    string Severity,
    string? Reaction);

public sealed record DispenseOrderDto(
    Guid Id,
    string DispenseNumber,
    Guid BranchId,
    Guid PatientId,
    Guid? PrescriptionId,
    Guid? EncounterId,
    Guid? InvoiceId,
    string Status,
    decimal TotalAmount,
    DateTime DispensedAtUtc,
    IReadOnlyList<DispenseItemDto> Items,
    IReadOnlyList<PharmacyAllergyWarningDto> AllergyWarnings);

public sealed record StockMovementDto(
    Guid Id,
    Guid BranchId,
    Guid FormularyItemId,
    Guid DrugBatchId,
    string StoreLocationCode,
    string MovementType,
    decimal QuantityDelta,
    decimal BalanceAfter,
    string ReferenceType,
    Guid? ReferenceId,
    string? Notes,
    DateTime OccurredAtUtc);

public sealed record PharmacyAlertItemDto(
    string AlertType, // LOW_STOCK, NEAR_EXPIRY, EXPIRED
    Guid BranchId,
    Guid FormularyItemId,
    string DrugCode,
    string GenericName,
    string? BatchNumber,
    DateOnly? ExpiryDate,
    decimal CurrentQuantity,
    int? ReorderLevel);

public sealed record PharmacyAlertSummaryDto(
    DateTime CheckedAtUtc,
    int LowStockCount,
    int NearExpiryCount,
    int ExpiredCount,
    IReadOnlyList<PharmacyAlertItemDto> Alerts);

public sealed record PharmacyRefillRequestDto(
    Guid Id,
    Guid BranchId,
    Guid PatientId,
    Guid PrescriptionId,
    string Status,
    string? Notes,
    Guid? DecidedByUserId,
    DateTime? DecidedAtUtc,
    string? DecisionNotes,
    DateTime CreatedAtUtc);

public sealed record MedicationDispensedDomainEvent(
    Guid DispenseOrderId,
    Guid BranchId,
    Guid PatientId,
    Guid? PrescriptionId,
    Guid? EncounterId,
    string DispenseNumber,
    decimal TotalAmount) : DomainEventBase;

public sealed record LowStockOrExpiryAlertDomainEvent(
    Guid BranchId,
    int LowStockCount,
    int NearExpiryCount,
    int ExpiredCount) : DomainEventBase;

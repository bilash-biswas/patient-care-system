using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Billing.Contracts;
using HospitalErp.Modules.Clinical.Contracts;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Modules.Pharmacy.Contracts;
using HospitalErp.Modules.Pharmacy.Module.Data;
using HospitalErp.Modules.Pharmacy.Module.Domain;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HospitalErp.Modules.Pharmacy.Module.Services;

public sealed class PharmacyModuleSeeder : IPharmacyModuleSeeder
{
    private readonly PharmacyModuleDbContext _db;

    public PharmacyModuleSeeder(PharmacyModuleDbContext db) => _db = db;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var orgId = HttpExecutionContext.DefaultOrganizationId;
        var items = new (string Code, string Generic, string Brand, string Strength, string Form, string Atc, bool Controlled, int Reorder, decimal Price)[]
        {
            ("AMOX-500", "Amoxicillin", "Amoxil", "500mg", "CAPSULE", "J01CA04", false, 50, 0.85m),
            ("PARA-500", "Paracetamol", "Panadol", "500mg", "TABLET", "N02BE01", false, 100, 0.20m),
            ("METF-500", "Metformin", "Glucophage", "500mg", "TABLET", "A10BA02", false, 80, 0.35m),
            ("OMEP-20", "Omeprazole", "Prilosec", "20mg", "CAPSULE", "A02BC01", false, 60, 0.55m),
            ("ATOR-20", "Atorvastatin", "Lipitor", "20mg", "TABLET", "C10AA05", false, 60, 0.70m),
            ("AZIT-500", "Azithromycin", "Zithromax", "500mg", "TABLET", "J01FA10", false, 40, 1.50m),
            ("CEFT-1G", "Ceftriaxone", "Rocephin", "1g", "INJECTION", "J01DD04", false, 25, 6.50m),
            ("SALB-INH", "Salbutamol", "Ventolin", "100mcg", "INHALER", "R03AC02", false, 20, 8.00m)
        };

        foreach (var d in items)
        {
            var exists = await _db.FormularyItems.IgnoreQueryFilters()
                .AnyAsync(f => f.OrganizationId == orgId && f.DrugCode == d.Code, ct);
            if (!exists)
            {
                _db.FormularyItems.Add(new DrugFormularyItem
                {
                    OrganizationId = orgId,
                    DrugCode = d.Code,
                    GenericName = d.Generic,
                    BrandName = d.Brand,
                    Strength = d.Strength,
                    DosageForm = d.Form,
                    AtcCode = d.Atc,
                    IsControlledSubstance = d.Controlled,
                    ReorderLevel = d.Reorder,
                    DefaultUnitPrice = d.Price,
                    IsActive = true
                });
            }
        }

        await _db.SaveChangesAsync(ct);
    }
}

public sealed record ReceiveDrugBatchCommand(
    Guid OrganizationId,
    Guid BranchId,
    Guid FormularyItemId,
    string StoreLocationCode,
    string BatchNumber,
    DateOnly ExpiryDate,
    decimal Quantity,
    decimal UnitCost,
    decimal? SellingPrice = null,
    Guid? SupplierId = null,
    string? Notes = null);

public sealed record DispenseLineInput(Guid FormularyItemId, decimal Quantity);

public sealed record DispenseFefoCommand(
    Guid OrganizationId,
    Guid BranchId,
    Guid PatientId,
    Guid? PrescriptionId,
    Guid? EncounterId,
    Guid? DepartmentId,
    Guid? DispensedByUserId,
    string IdempotencyKey,
    string StoreLocationCode,
    IReadOnlyList<DispenseLineInput> Lines,
    bool OverrideAllergyWarning = false);

public sealed class FefoPharmacyService : IFormularyQueryApi, IPharmacyAlertJob
{
    private readonly PharmacyModuleDbContext _db;
    private readonly IPatientQueryApi _patientQueryApi;
    private readonly IBillingChargeApi _billingChargeApi;
    private readonly IPrescriptionQueryApi _prescriptionQueryApi;
    private readonly ILogger<FefoPharmacyService> _logger;

    public FefoPharmacyService(
        PharmacyModuleDbContext db,
        IPatientQueryApi patientQueryApi,
        IBillingChargeApi billingChargeApi,
        IPrescriptionQueryApi prescriptionQueryApi,
        ILogger<FefoPharmacyService> logger)
    {
        _db = db;
        _patientQueryApi = patientQueryApi;
        _billingChargeApi = billingChargeApi;
        _prescriptionQueryApi = prescriptionQueryApi;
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
            counter = new PharmacySequenceCounter { OrganizationId = organizationId, Prefix = norm, Year = year, LastValue = 1 };
            _db.SequenceCounters.Add(counter);
        }
        else
        {
            counter.LastValue += 1;
        }

        await _db.SaveChangesAsync(ct);
        return $"{norm}-{year}-{counter.LastValue:D6}";
    }

    public async Task<DrugFormularyItemDto?> GetByIdAsync(Guid formularyItemId, CancellationToken ct = default)
    {
        var item = await _db.FormularyItems.AsNoTracking().FirstOrDefaultAsync(f => f.Id == formularyItemId, ct);
        return item == null ? null : MapFormulary(item);
    }

    public async Task<DrugFormularyItemDto?> GetByCodeAsync(Guid organizationId, string drugCode, CancellationToken ct = default)
    {
        var code = drugCode.Trim().ToUpperInvariant();
        var item = await _db.FormularyItems.AsNoTracking()
            .FirstOrDefaultAsync(f => f.OrganizationId == organizationId && f.DrugCode == code, ct);
        return item == null ? null : MapFormulary(item);
    }

    public async Task<Result<DrugBatchDto>> ReceiveBatchAsync(ReceiveDrugBatchCommand cmd, CancellationToken ct = default)
    {
        if (cmd.Quantity <= 0m)
            return Result.Failure<DrugBatchDto>("validation_error", "Received quantity must be positive.");

        var drug = await _db.FormularyItems.AsNoTracking().FirstOrDefaultAsync(f => f.Id == cmd.FormularyItemId, ct);
        if (drug == null)
            return Result.Failure<DrugBatchDto>("not_found", "Drug formulary item not found.");

        var store = string.IsNullOrWhiteSpace(cmd.StoreLocationCode) ? "MAIN_PHARMACY" : cmd.StoreLocationCode.Trim().ToUpperInvariant();
        var batchNo = cmd.BatchNumber.Trim().ToUpperInvariant();

        var batch = await _db.DrugBatches.FirstOrDefaultAsync(
            b => b.BranchId == cmd.BranchId && b.FormularyItemId == cmd.FormularyItemId &&
                 b.StoreLocationCode == store && b.BatchNumber == batchNo, ct);

        string movementType;
        if (batch == null)
        {
            batch = new DrugBatch
            {
                OrganizationId = cmd.OrganizationId,
                BranchId = cmd.BranchId,
                FormularyItemId = cmd.FormularyItemId,
                StoreLocationCode = store,
                BatchNumber = batchNo,
                ExpiryDate = cmd.ExpiryDate,
                QuantityOnHand = cmd.Quantity,
                QuantityReserved = 0m,
                UnitCost = cmd.UnitCost,
                SellingPrice = cmd.SellingPrice ?? drug.DefaultUnitPrice,
                SupplierId = cmd.SupplierId,
                ReceivedAtUtc = DateTime.UtcNow
            };
            _db.DrugBatches.Add(batch);
            movementType = "GRN_IN";
        }
        else
        {
            batch.QuantityOnHand += cmd.Quantity;
            batch.ExpiryDate = cmd.ExpiryDate;
            batch.UnitCost = cmd.UnitCost;
            if (cmd.SellingPrice.HasValue) batch.SellingPrice = cmd.SellingPrice.Value;
            movementType = "GRN_IN";
        }

        _db.StockMovements.Add(new StockMovement
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            FormularyItemId = cmd.FormularyItemId,
            DrugBatchId = batch.Id,
            StoreLocationCode = store,
            MovementType = movementType,
            QuantityDelta = cmd.Quantity,
            BalanceAfter = batch.QuantityOnHand,
            ReferenceType = "BATCH_RECEIPT",
            ReferenceId = batch.Id,
            Notes = cmd.Notes?.Trim() ?? $"Batch {batchNo} received",
            OccurredAtUtc = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        return Result.Success(MapBatch(batch, drug));
    }

    public async Task<Result<DispenseOrderDto>> DispenseFefoAsync(DispenseFefoCommand cmd, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cmd.IdempotencyKey))
            return Result.Failure<DispenseOrderDto>("idempotency_required", "Idempotency-Key is required for dispensing.");
        if (cmd.Lines.Count == 0)
            return Result.Failure<DispenseOrderDto>("validation_error", "At least one medication line is required.");

        var idempKey = cmd.IdempotencyKey.Trim();
        var existingOrder = await _db.DispenseOrders.AsNoTracking()
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.IdempotencyKey == idempKey, ct);
        if (existingOrder != null)
        {
            return Result.Success(MapDispenseOrder(existingOrder, Array.Empty<PharmacyAllergyWarningDto>()));
        }

        var drugIds = cmd.Lines.Select(l => l.FormularyItemId).Distinct().ToList();
        var drugs = await _db.FormularyItems.AsNoTracking()
            .Where(f => drugIds.Contains(f.Id))
            .ToDictionaryAsync(f => f.Id, ct);

        if (drugs.Count != drugIds.Count)
            return Result.Failure<DispenseOrderDto>("not_found", "One or more requested formulary items were not found.");

        // Drug-Allergy safety check against patient MPI
        var allergies = await _patientQueryApi.GetActiveAllergiesAsync(cmd.PatientId, ct);
        var warnings = new List<PharmacyAllergyWarningDto>();
        foreach (var drug in drugs.Values)
        {
            foreach (var allergy in allergies)
            {
                if (string.IsNullOrWhiteSpace(allergy.SubstanceName)) continue;
                var sub = allergy.SubstanceName.Trim();
                if (drug.GenericName.Contains(sub, StringComparison.OrdinalIgnoreCase) ||
                    sub.Contains(drug.GenericName, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(drug.BrandName) && drug.BrandName.Contains(sub, StringComparison.OrdinalIgnoreCase)))
                {
                    warnings.Add(new PharmacyAllergyWarningDto(drug.GenericName, sub, allergy.Severity, allergy.Reaction));
                }
            }
        }

        var hasSevere = warnings.Any(w =>
            string.Equals(w.Severity, "SEVERE", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(w.Severity, "ANAPHYLAXIS", StringComparison.OrdinalIgnoreCase));
        if (hasSevere && !cmd.OverrideAllergyWarning)
        {
            var substances = string.Join(", ", warnings.Select(w => w.AllergenSubstance).Distinct());
            return Result.Failure<DispenseOrderDto>(
                "severe_allergy_blocked",
                $"Dispense blocked due to severe patient allergy match ({substances}). Provide clinical override to proceed.");
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var store = string.IsNullOrWhiteSpace(cmd.StoreLocationCode) ? "MAIN_PHARMACY" : cmd.StoreLocationCode.Trim().ToUpperInvariant();

        // Pre-validate FEFO batch availability across all requested lines before mutating anything
        var plannedAllocations = new List<(DrugFormularyItem Drug, DrugBatch Batch, decimal Qty)>();
        foreach (var line in cmd.Lines)
        {
            if (line.Quantity <= 0m)
                return Result.Failure<DispenseOrderDto>("validation_error", "Dispense quantity must be greater than zero.");

            var drug = drugs[line.FormularyItemId];
            var batches = await _db.DrugBatches
                .Where(b => b.BranchId == cmd.BranchId &&
                            b.FormularyItemId == line.FormularyItemId &&
                            b.StoreLocationCode == store &&
                            b.ExpiryDate >= today &&
                            (b.QuantityOnHand - b.QuantityReserved) > 0m)
                .OrderBy(b => b.ExpiryDate)
                .ThenBy(b => b.ReceivedAtUtc)
                .ToListAsync(ct);

            var remaining = line.Quantity;
            foreach (var batch in batches)
            {
                if (remaining <= 0m) break;
                var take = Math.Min(batch.AvailableQuantity, remaining);
                if (take <= 0m) continue;
                plannedAllocations.Add((drug, batch, take));
                remaining -= take;
            }

            if (remaining > 0m)
            {
                return Result.Failure<DispenseOrderDto>(
                    "insufficient_stock",
                    $"Insufficient unexpired stock for {drug.GenericName} ({drug.DrugCode}). Short by {remaining:0.##}.");
            }
        }

        var dispenseNumber = await NextNumberAsync(cmd.OrganizationId, "DSP", ct);
        var order = new DispenseOrder
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            DispenseNumber = dispenseNumber,
            PatientId = cmd.PatientId,
            PrescriptionId = cmd.PrescriptionId,
            EncounterId = cmd.EncounterId,
            DispensedByUserId = cmd.DispensedByUserId,
            Status = "DISPENSED",
            IdempotencyKey = idempKey,
            DispensedAtUtc = DateTime.UtcNow
        };

        decimal grandTotal = 0m;
        foreach (var alloc in plannedAllocations)
        {
            alloc.Batch.QuantityOnHand -= alloc.Qty;
            var unitPrice = alloc.Batch.SellingPrice > 0m ? alloc.Batch.SellingPrice : alloc.Drug.DefaultUnitPrice;
            var lineTotal = decimal.Round(alloc.Qty * unitPrice, 2, MidpointRounding.AwayFromZero);
            grandTotal += lineTotal;

            order.Items.Add(new DispenseItem
            {
                DispenseOrderId = order.Id,
                FormularyItemId = alloc.Drug.Id,
                DrugCode = alloc.Drug.DrugCode,
                GenericName = alloc.Drug.GenericName,
                DrugBatchId = alloc.Batch.Id,
                BatchNumber = alloc.Batch.BatchNumber,
                BatchExpiryDate = alloc.Batch.ExpiryDate,
                QuantityDispensed = alloc.Qty,
                UnitPrice = unitPrice,
                LineTotal = lineTotal
            });

            _db.StockMovements.Add(new StockMovement
            {
                OrganizationId = cmd.OrganizationId,
                BranchId = cmd.BranchId,
                FormularyItemId = alloc.Drug.Id,
                DrugBatchId = alloc.Batch.Id,
                StoreLocationCode = store,
                MovementType = "DISPENSE_OUT",
                QuantityDelta = -alloc.Qty,
                BalanceAfter = alloc.Batch.QuantityOnHand,
                ReferenceType = "DISPENSE_ORDER",
                ReferenceId = order.Id,
                Notes = $"Dispensed {dispenseNumber} (FEFO batch {alloc.Batch.BatchNumber})",
                OccurredAtUtc = DateTime.UtcNow
            });
        }

        order.TotalAmount = grandTotal;
        order.MarkDispensed();
        _db.DispenseOrders.Add(order);
        await _db.SaveChangesAsync(ct);

        // Post itemized pharmacy charges to the Billing module
        Guid? invoiceId = null;
        foreach (var item in order.Items)
        {
            invoiceId = await _billingChargeApi.PostChargeLineAsync(new PostChargeLineRequest(
                OrganizationId: cmd.OrganizationId,
                BranchId: cmd.BranchId,
                PatientId: cmd.PatientId,
                EncounterId: cmd.EncounterId,
                AppointmentId: null,
                DepartmentId: cmd.DepartmentId,
                SourceModule: "PHARMACY",
                SourceReferenceId: order.Id,
                ChargeMasterCode: null,
                Description: $"{item.GenericName} ({item.DrugCode}) - Batch {item.BatchNumber}",
                Quantity: item.QuantityDispensed,
                OverrideUnitPrice: item.UnitPrice), ct);
        }

        if (invoiceId.HasValue)
        {
            order.InvoiceId = invoiceId;
            await _db.SaveChangesAsync(ct);
        }

        if (cmd.PrescriptionId.HasValue)
        {
            await _prescriptionQueryApi.MarkDispensedAsync(cmd.PrescriptionId.Value, fullyDispensed: true, ct);
        }

        return Result.Success(MapDispenseOrder(order, warnings));
    }

    public async Task<PharmacyAlertSummaryDto> GetAlertsAsync(Guid? branchId, int expiryWarningDays = 30, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var expiryCutoff = today.AddDays(Math.Clamp(expiryWarningDays, 1, 365));

        var batchQuery = _db.DrugBatches.AsNoTracking().Include(b => b.FormularyItem).AsQueryable();
        if (branchId.HasValue)
        {
            batchQuery = batchQuery.Where(b => b.BranchId == branchId.Value);
        }
        else
        {
            batchQuery = batchQuery.IgnoreQueryFilters().Where(b => !b.IsDeleted);
        }

        var batches = await batchQuery.ToListAsync(ct);
        var alerts = new List<PharmacyAlertItemDto>();

        // 1. Expired and Near-Expiry batch alerts
        foreach (var b in batches.Where(b => b.QuantityOnHand > 0m))
        {
            if (b.ExpiryDate < today)
            {
                alerts.Add(new PharmacyAlertItemDto(
                    "EXPIRED", b.BranchId, b.FormularyItemId, b.FormularyItem.DrugCode, b.FormularyItem.GenericName,
                    b.BatchNumber, b.ExpiryDate, b.QuantityOnHand, b.FormularyItem.ReorderLevel));
            }
            else if (b.ExpiryDate <= expiryCutoff)
            {
                alerts.Add(new PharmacyAlertItemDto(
                    "NEAR_EXPIRY", b.BranchId, b.FormularyItemId, b.FormularyItem.DrugCode, b.FormularyItem.GenericName,
                    b.BatchNumber, b.ExpiryDate, b.QuantityOnHand, b.FormularyItem.ReorderLevel));
            }
        }

        // 2. Low-stock alerts (unexpired stock per branch + formulary item <= reorder level)
        var byBranchAndDrug = batches.GroupBy(b => new { b.BranchId, b.FormularyItemId, b.FormularyItem.DrugCode, b.FormularyItem.GenericName, b.FormularyItem.ReorderLevel });
        foreach (var grp in byBranchAndDrug)
        {
            var unexpiredQty = grp.Where(b => b.ExpiryDate >= today).Sum(b => b.AvailableQuantity);
            if (unexpiredQty <= grp.Key.ReorderLevel)
            {
                alerts.Add(new PharmacyAlertItemDto(
                    "LOW_STOCK", grp.Key.BranchId, grp.Key.FormularyItemId, grp.Key.DrugCode, grp.Key.GenericName,
                    null, null, unexpiredQty, grp.Key.ReorderLevel));
            }
        }

        return new PharmacyAlertSummaryDto(
            DateTime.UtcNow,
            alerts.Count(a => a.AlertType == "LOW_STOCK"),
            alerts.Count(a => a.AlertType == "NEAR_EXPIRY"),
            alerts.Count(a => a.AlertType == "EXPIRED"),
            alerts);
    }

    public async Task<PharmacyAlertSummaryDto> RunDailyAlertsAsync(CancellationToken ct = default)
    {
        var summary = await GetAlertsAsync(null, 30, ct);
        _logger.LogInformation(
            "Pharmacy daily alert scan completed: LowStock={LowStock}, NearExpiry={NearExpiry}, Expired={Expired}",
            summary.LowStockCount, summary.NearExpiryCount, summary.ExpiredCount);
        return summary;
    }

    public static DrugFormularyItemDto MapFormulary(DrugFormularyItem f) => new(
        f.Id, f.OrganizationId, f.DrugCode, f.GenericName, f.BrandName, f.Strength,
        f.DosageForm, f.AtcCode, f.IsControlledSubstance, f.ReorderLevel, f.DefaultUnitPrice, f.IsActive);

    public static DrugBatchDto MapBatch(DrugBatch b, DrugFormularyItem drug) => new(
        b.Id, b.BranchId, b.FormularyItemId, drug.DrugCode, drug.GenericName, b.StoreLocationCode,
        b.BatchNumber, b.ExpiryDate, b.QuantityOnHand, b.QuantityReserved, b.UnitCost,
        b.SellingPrice, b.SupplierId, b.ReceivedAtUtc);

    public static DispenseOrderDto MapDispenseOrder(DispenseOrder o, IReadOnlyList<PharmacyAllergyWarningDto> warnings) => new(
        o.Id, o.DispenseNumber, o.BranchId, o.PatientId, o.PrescriptionId, o.EncounterId,
        o.InvoiceId, o.Status, o.TotalAmount, o.DispensedAtUtc,
        o.Items.Select(i => new DispenseItemDto(
            i.Id, i.FormularyItemId, i.DrugCode, i.GenericName, i.DrugBatchId,
            i.BatchNumber, i.BatchExpiryDate, i.QuantityDispensed, i.UnitPrice, i.LineTotal)).ToList(),
        warnings);
}

public static class PharmacyModuleRegistration
{
    public static IServiceCollection AddPharmacyModule(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<PharmacyModuleDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", PharmacyModuleDbContext.Schema));
            options.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });

        services.AddScoped<IPharmacyModuleSeeder, PharmacyModuleSeeder>();
        services.AddScoped<FefoPharmacyService>();
        services.AddScoped<IFormularyQueryApi>(sp => sp.GetRequiredService<FefoPharmacyService>());
        services.AddScoped<IPharmacyAlertJob>(sp => sp.GetRequiredService<FefoPharmacyService>());
        return services;
    }
}

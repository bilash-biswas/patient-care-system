using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Finance.Contracts;
using HospitalErp.Modules.Procurement.Contracts;
using HospitalErp.Modules.Procurement.Module.Data;
using HospitalErp.Modules.Procurement.Module.Domain;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalErp.Modules.Procurement.Module.Services;

public sealed class ProcurementModuleSeeder : IProcurementModuleSeeder
{
    private readonly ProcurementModuleDbContext _db;

    public ProcurementModuleSeeder(ProcurementModuleDbContext db) => _db = db;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var orgId = HttpExecutionContext.DefaultOrganizationId;
        var vendors = new (string Code, string Name, string Category, string Tax, int Terms, string Email)[]
        {
            ("VND-MEDLINE", "Medline Hospital Supplies Inc.", "MEDICAL_CONSUMABLES", "TAX-ML-001", 30, "orders@medline.example"),
            ("VND-PHARMA", "Cardinal Pharma Distributors", "PHARMACEUTICAL", "TAX-CP-002", 45, "supply@cardinalpharma.example")
        };

        foreach (var v in vendors)
        {
            var exists = await _db.Vendors.IgnoreQueryFilters()
                .AnyAsync(x => x.OrganizationId == orgId && x.VendorCode == v.Code, ct);
            if (!exists)
            {
                _db.Vendors.Add(new Vendor
                {
                    OrganizationId = orgId,
                    VendorCode = v.Code,
                    Name = v.Name,
                    Category = v.Category,
                    TaxId = v.Tax,
                    PaymentTermsDays = v.Terms,
                    ContactEmail = v.Email,
                    IsActive = true
                });
            }
        }

        await _db.SaveChangesAsync(ct);
    }
}

public sealed record PrLineInput(string ItemCode, string ItemName, string Unit, decimal QuantityRequested, decimal EstimatedUnitCost);
public sealed record PoLineInput(string ItemCode, string ItemName, decimal QuantityOrdered, decimal UnitCost);
public sealed record GrnLineInput(Guid PurchaseOrderLineId, decimal QuantityReceived, string? BatchNumber = null, DateOnly? ExpiryDate = null);

public sealed record CreatePoCommand(
    Guid OrganizationId,
    Guid BranchId,
    Guid VendorId,
    Guid? PurchaseRequisitionId,
    DateOnly ExpectedDeliveryDate,
    decimal TaxRatePct,
    IReadOnlyList<PoLineInput> Lines);

public sealed record PostGrnCommand(
    Guid PurchaseOrderId,
    string VendorInvoiceNumber,
    string IdempotencyKey,
    IReadOnlyList<GrnLineInput> Lines,
    Guid? ReceivedByUserId = null);

public sealed class ProcurementWorkflowService
{
    private readonly ProcurementModuleDbContext _db;
    private readonly IFinanceGlApi _financeGlApi;

    public ProcurementWorkflowService(ProcurementModuleDbContext db, IFinanceGlApi financeGlApi)
    {
        _db = db;
        _financeGlApi = financeGlApi;
    }

    public async Task<string> NextNumberAsync(Guid organizationId, string prefix, CancellationToken ct = default)
    {
        var year = DateTime.UtcNow.Year;
        var norm = prefix.Trim().ToUpperInvariant();
        var counter = await _db.SequenceCounters.FirstOrDefaultAsync(
            c => c.OrganizationId == organizationId && c.Prefix == norm && c.Year == year, ct);

        if (counter == null)
        {
            counter = new ProcurementSequenceCounter { OrganizationId = organizationId, Prefix = norm, Year = year, LastValue = 1 };
            _db.SequenceCounters.Add(counter);
        }
        else
        {
            counter.LastValue += 1;
        }

        await _db.SaveChangesAsync(ct);
        return $"{norm}-{year}-{counter.LastValue:D6}";
    }

    public async Task<Result<PurchaseRequisitionDto>> CreateRequisitionAsync(
        Guid orgId, Guid branchId, Guid? departmentId, Guid requestedByUserId, string? notes, IReadOnlyList<PrLineInput> lines, CancellationToken ct = default)
    {
        if (lines.Count == 0) return Result.Failure<PurchaseRequisitionDto>("validation_error", "At least one requisition line is required.");

        var prNumber = await NextNumberAsync(orgId, "PR", ct);
        var pr = new PurchaseRequisition
        {
            OrganizationId = orgId,
            BranchId = branchId,
            PrNumber = prNumber,
            DepartmentId = departmentId,
            RequestedByUserId = requestedByUserId,
            Status = "SUBMITTED",
            Notes = notes?.Trim()
        };

        foreach (var l in lines)
        {
            pr.Lines.Add(new PurchaseRequisitionLine
            {
                PurchaseRequisitionId = pr.Id,
                ItemCode = l.ItemCode.Trim().ToUpperInvariant(),
                ItemName = l.ItemName.Trim(),
                Unit = string.IsNullOrWhiteSpace(l.Unit) ? "UNIT" : l.Unit.Trim().ToUpperInvariant(),
                QuantityRequested = Math.Max(0.01m, l.QuantityRequested),
                EstimatedUnitCost = Math.Max(0m, l.EstimatedUnitCost)
            });
        }

        _db.Requisitions.Add(pr);
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapPr(pr));
    }

    public async Task<Result<PurchaseRequisitionDto>> DecideRequisitionAsync(Guid prId, bool approve, Guid actorUserId, CancellationToken ct = default)
    {
        var pr = await _db.Requisitions.Include(r => r.Lines).FirstOrDefaultAsync(r => r.Id == prId, ct);
        if (pr == null) return Result.Failure<PurchaseRequisitionDto>("not_found", "Purchase requisition not found.");
        if (pr.Status != "SUBMITTED")
            return Result.Failure<PurchaseRequisitionDto>("invalid_status", $"Requisition is already '{pr.Status}'.");

        pr.Status = approve ? "APPROVED" : "REJECTED";
        pr.ApprovedByUserId = actorUserId;
        pr.ApprovedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapPr(pr));
    }

    public async Task<Result<PurchaseOrderDto>> IssuePurchaseOrderAsync(CreatePoCommand cmd, CancellationToken ct = default)
    {
        if (cmd.Lines.Count == 0) return Result.Failure<PurchaseOrderDto>("validation_error", "PO requires at least one line.");

        var vendor = await _db.Vendors.AsNoTracking().FirstOrDefaultAsync(v => v.Id == cmd.VendorId && v.IsActive, ct);
        if (vendor == null) return Result.Failure<PurchaseOrderDto>("vendor_not_found", "Vendor not found or inactive.");

        if (cmd.PurchaseRequisitionId.HasValue)
        {
            var pr = await _db.Requisitions.FirstOrDefaultAsync(r => r.Id == cmd.PurchaseRequisitionId.Value, ct);
            if (pr == null) return Result.Failure<PurchaseOrderDto>("pr_not_found", "Linked purchase requisition not found.");
            if (pr.Status != "APPROVED")
                return Result.Failure<PurchaseOrderDto>("pr_not_approved", "Purchase requisition must be APPROVED before issuing a PO.");
            pr.Status = "CONVERTED_TO_PO";
        }

        var poNumber = await NextNumberAsync(cmd.OrganizationId, "PO", ct);
        var po = new PurchaseOrder
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            PoNumber = poNumber,
            VendorId = cmd.VendorId,
            PurchaseRequisitionId = cmd.PurchaseRequisitionId,
            Status = "ISSUED",
            ExpectedDeliveryDate = cmd.ExpectedDeliveryDate == default ? DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7)) : cmd.ExpectedDeliveryDate,
            IssuedAtUtc = DateTime.UtcNow
        };

        decimal subtotal = 0m;
        foreach (var l in cmd.Lines)
        {
            var qty = Math.Max(0.01m, l.QuantityOrdered);
            var lineTotal = decimal.Round(qty * l.UnitCost, 2, MidpointRounding.AwayFromZero);
            subtotal += lineTotal;
            po.Lines.Add(new PurchaseOrderLine
            {
                PurchaseOrderId = po.Id,
                ItemCode = l.ItemCode.Trim().ToUpperInvariant(),
                ItemName = l.ItemName.Trim(),
                QuantityOrdered = qty,
                QuantityReceived = 0m,
                UnitCost = l.UnitCost,
                LineTotal = lineTotal
            });
        }

        po.SubtotalAmount = subtotal;
        po.TaxAmount = decimal.Round(subtotal * (Math.Clamp(cmd.TaxRatePct, 0m, 50m) / 100m), 2, MidpointRounding.AwayFromZero);
        po.TotalAmount = po.SubtotalAmount + po.TaxAmount;
        po.MarkIssued();

        _db.PurchaseOrders.Add(po);
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapPo(po));
    }

    public async Task<Result<GoodsReceiptNoteDto>> PostGoodsReceiptAsync(PostGrnCommand cmd, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cmd.IdempotencyKey))
            return Result.Failure<GoodsReceiptNoteDto>("idempotency_required", "Idempotency-Key is required for GRN posting.");
        if (cmd.Lines.Count == 0)
            return Result.Failure<GoodsReceiptNoteDto>("validation_error", "At least one GRN receipt line is required.");

        var idempKey = cmd.IdempotencyKey.Trim();
        var existing = await _db.GoodsReceipts.AsNoTracking().Include(g => g.Lines)
            .FirstOrDefaultAsync(g => g.IdempotencyKey == idempKey, ct);
        if (existing != null) return Result.Success(MapGrn(existing));

        var po = await _db.PurchaseOrders.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == cmd.PurchaseOrderId, ct);
        if (po == null) return Result.Failure<GoodsReceiptNoteDto>("not_found", "Purchase order not found.");
        if (po.Status is "RECEIVED" or "CANCELLED")
            return Result.Failure<GoodsReceiptNoteDto>("po_closed", $"Purchase order is already '{po.Status}'.");

        var lineMap = po.Lines.ToDictionary(l => l.Id);
        // 3-Way Match validation before mutating quantities
        foreach (var reqLine in cmd.Lines)
        {
            if (reqLine.QuantityReceived <= 0m)
                return Result.Failure<GoodsReceiptNoteDto>("validation_error", "QuantityReceived must be positive.");
            if (!lineMap.TryGetValue(reqLine.PurchaseOrderLineId, out var poLine))
                return Result.Failure<GoodsReceiptNoteDto>("invalid_po_line", "GRN line does not match a valid PO line.");

            var remaining = poLine.QuantityOrdered - poLine.QuantityReceived;
            if (reqLine.QuantityReceived > remaining)
            {
                return Result.Failure<GoodsReceiptNoteDto>(
                    "over_receipt_blocked",
                    $"3-way match violation: Item {poLine.ItemCode} only has {remaining:0.##} units open on {po.PoNumber}, cannot receive {reqLine.QuantityReceived:0.##}.");
            }
        }

        var grnNumber = await NextNumberAsync(po.OrganizationId, "GRN", ct);
        var grn = new GoodsReceiptNote
        {
            OrganizationId = po.OrganizationId,
            BranchId = po.BranchId,
            GrnNumber = grnNumber,
            PurchaseOrderId = po.Id,
            VendorId = po.VendorId,
            VendorInvoiceNumber = cmd.VendorInvoiceNumber.Trim(),
            ReceivedByUserId = cmd.ReceivedByUserId,
            IdempotencyKey = idempKey,
            ReceivedAtUtc = DateTime.UtcNow
        };

        decimal totalVal = 0m;
        foreach (var reqLine in cmd.Lines)
        {
            var poLine = lineMap[reqLine.PurchaseOrderLineId];
            poLine.QuantityReceived += reqLine.QuantityReceived;
            var lineVal = decimal.Round(reqLine.QuantityReceived * poLine.UnitCost, 2, MidpointRounding.AwayFromZero);
            totalVal += lineVal;

            grn.Lines.Add(new GoodsReceiptLine
            {
                GoodsReceiptNoteId = grn.Id,
                PurchaseOrderLineId = poLine.Id,
                ItemCode = poLine.ItemCode,
                BatchNumber = reqLine.BatchNumber?.Trim().ToUpperInvariant(),
                ExpiryDate = reqLine.ExpiryDate,
                QuantityReceived = reqLine.QuantityReceived,
                UnitCost = poLine.UnitCost,
                LineTotal = lineVal
            });
        }

        grn.TotalReceivedValue = totalVal;
        po.Status = po.Lines.All(l => l.QuantityReceived >= l.QuantityOrdered) ? "RECEIVED" : "PARTIALLY_RECEIVED";
        grn.MarkPosted();

        _db.GoodsReceipts.Add(grn);
        await _db.SaveChangesAsync(ct);

        // Post Inventory / Accounts Payable GL entry: DR 1200 Inventory / CR 2000 Accounts Payable
        var glRes = await _financeGlApi.PostJournalEntryAsync(new PostJournalEntryCommand(
            OrganizationId: po.OrganizationId,
            BranchId: po.BranchId,
            EntryDate: DateOnly.FromDateTime(DateTime.UtcNow),
            SourceModule: "PROCUREMENT",
            SourceReferenceId: grn.Id,
            Memo: $"GRN {grnNumber} against {po.PoNumber} (Vendor Inv: {grn.VendorInvoiceNumber})",
            IdempotencyKey: $"GRN-AP-{grn.Id:N}",
            Lines: new[]
            {
                new JournalLineInput("1200", totalVal, 0m, $"Inventory Receipt {grnNumber}"),
                new JournalLineInput("2000", 0m, totalVal, $"Vendor Payable {grn.VendorInvoiceNumber}")
            },
            PostedByUserId: cmd.ReceivedByUserId), ct);

        if (glRes.IsSuccess)
        {
            grn.GlJournalEntryId = glRes.Value!.Id;
            await _db.SaveChangesAsync(ct);
        }

        return Result.Success(MapGrn(grn));
    }

    public static VendorDto MapVendor(Vendor v) => new(
        v.Id, v.OrganizationId, v.VendorCode, v.Name, v.Category, v.TaxId, v.PaymentTermsDays, v.ContactEmail, v.IsActive);

    public static PurchaseRequisitionDto MapPr(PurchaseRequisition r) => new(
        r.Id, r.PrNumber, r.BranchId, r.DepartmentId, r.RequestedByUserId, r.Status, r.Notes,
        r.ApprovedByUserId, r.ApprovedAtUtc, r.CreatedAtUtc,
        r.Lines.Select(l => new PurchaseRequisitionLineDto(l.Id, l.ItemCode, l.ItemName, l.Unit, l.QuantityRequested, l.EstimatedUnitCost)).ToList());

    public static PurchaseOrderDto MapPo(PurchaseOrder p) => new(
        p.Id, p.PoNumber, p.BranchId, p.VendorId, p.PurchaseRequisitionId, p.Status,
        p.SubtotalAmount, p.TaxAmount, p.TotalAmount, p.ExpectedDeliveryDate, p.IssuedAtUtc,
        p.Lines.Select(l => new PurchaseOrderLineDto(l.Id, l.ItemCode, l.ItemName, l.QuantityOrdered, l.QuantityReceived, l.UnitCost, l.LineTotal)).ToList());

    public static GoodsReceiptNoteDto MapGrn(GoodsReceiptNote g) => new(
        g.Id, g.GrnNumber, g.BranchId, g.PurchaseOrderId, g.VendorId, g.VendorInvoiceNumber,
        g.TotalReceivedValue, g.GlJournalEntryId, g.ReceivedAtUtc,
        g.Lines.Select(l => new GoodsReceiptLineDto(l.Id, l.PurchaseOrderLineId, l.ItemCode, l.BatchNumber, l.ExpiryDate, l.QuantityReceived, l.UnitCost, l.LineTotal)).ToList());
}

public static class ProcurementModuleRegistration
{
    public static IServiceCollection AddProcurementModule(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<ProcurementModuleDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", ProcurementModuleDbContext.Schema));
            options.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });

        services.AddScoped<IProcurementModuleSeeder, ProcurementModuleSeeder>();
        services.AddScoped<ProcurementWorkflowService>();
        return services;
    }
}

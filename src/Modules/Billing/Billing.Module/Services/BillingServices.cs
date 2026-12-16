using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Billing.Contracts;
using HospitalErp.Modules.Billing.Module.Data;
using HospitalErp.Modules.Billing.Module.Domain;
using HospitalErp.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalErp.Modules.Billing.Module.Services;

public sealed class BillingModuleSeeder : IBillingModuleSeeder
{
    private readonly BillingModuleDbContext _db;

    public BillingModuleSeeder(BillingModuleDbContext db) => _db = db;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var orgId = HttpExecutionContext.DefaultOrganizationId;
        var defaults = new (string Code, string Name, string Category, string Cpt, decimal Price, string Gl)[]
        {
            ("OPD-CONSULT-GEN", "General Physician OPD Consultation", "CONSULTATION", "99203", 50.00m, "4010-OPD"),
            ("OPD-CONSULT-SPEC", "Specialist OPD Consultation", "CONSULTATION", "99204", 95.00m, "4010-OPD"),
            ("OPD-FOLLOWUP", "OPD Follow-Up Visit", "CONSULTATION", "99212", 30.00m, "4010-OPD"),
            ("LAB-CBC", "Complete Blood Count (CBC)", "LAB", "85025", 25.00m, "4020-LAB"),
            ("LAB-GLUCOSE-F", "Fasting Blood Glucose", "LAB", "82947", 15.00m, "4020-LAB"),
            ("LAB-HBA1C", "Hemoglobin A1c (HbA1c)", "LAB", "83036", 35.00m, "4020-LAB"),
            ("LAB-LIPID", "Lipid Profile Panel", "LAB", "80061", 45.00m, "4020-LAB"),
            ("LAB-CREAT", "Serum Creatinine", "LAB", "82565", 18.00m, "4020-LAB"),
            ("BED-GEN-DAILY", "General Ward Bed Charge (Per Day)", "BED_CHARGE", "0110", 120.00m, "4050-IPD"),
            ("BED-ICU-DAILY", "ICU Bed & Monitoring Charge (Per Day)", "BED_CHARGE", "0200", 450.00m, "4050-IPD")
        };

        foreach (var d in defaults)
        {
            var exists = await _db.ChargeMasterItems.IgnoreQueryFilters()
                .AnyAsync(c => c.OrganizationId == orgId && c.BranchId == null && c.ItemCode == d.Code, ct);
            if (!exists)
            {
                _db.ChargeMasterItems.Add(new ChargeMasterItem
                {
                    OrganizationId = orgId,
                    BranchId = null,
                    ItemCode = d.Code,
                    Name = d.Name,
                    ServiceCategory = d.Category,
                    CptCode = d.Cpt,
                    UnitPrice = d.Price,
                    TaxRatePct = 0m,
                    GlRevenueAccountCode = d.Gl,
                    IsActive = true
                });
            }
        }
        await _db.SaveChangesAsync(ct);
    }
}

public sealed class BillingChargeService : IBillingChargeApi
{
    private readonly BillingModuleDbContext _db;

    public BillingChargeService(BillingModuleDbContext db) => _db = db;

    public async Task<string> NextNumberAsync(Guid organizationId, string prefix, CancellationToken ct = default)
    {
        var year = DateTime.UtcNow.Year;
        var normalized = prefix.Trim().ToUpperInvariant();
        var counter = await _db.SequenceCounters
            .FirstOrDefaultAsync(c => c.OrganizationId == organizationId && c.Prefix == normalized && c.Year == year, ct);

        if (counter == null)
        {
            counter = new BillingSequenceCounter { OrganizationId = organizationId, Prefix = normalized, Year = year, LastValue = 1 };
            _db.SequenceCounters.Add(counter);
        }
        else
        {
            counter.LastValue += 1;
        }

        await _db.SaveChangesAsync(ct);
        return $"{normalized}-{year}-{counter.LastValue:D6}";
    }

    public async Task<Guid> PostChargeLineAsync(PostChargeLineRequest request, CancellationToken ct = default)
    {
        // Locate existing open/partial invoice for the Encounter or Appointment, or open a new itemized invoice
        ErpInvoice? invoice = null;
        if (request.EncounterId.HasValue)
        {
            invoice = await _db.Invoices
                .Include(i => i.Lines)
                .Include(i => i.Payments)
                .FirstOrDefaultAsync(i => i.EncounterId == request.EncounterId.Value && i.Status != "VOID", ct);
        }
        else if (request.AppointmentId.HasValue)
        {
            invoice = await _db.Invoices
                .Include(i => i.Lines)
                .Include(i => i.Payments)
                .FirstOrDefaultAsync(i => i.AppointmentId == request.AppointmentId.Value && i.Status != "VOID", ct);
        }

        if (invoice == null)
        {
            var invNumber = await NextNumberAsync(request.OrganizationId, "INV", ct);
            invoice = new ErpInvoice
            {
                OrganizationId = request.OrganizationId,
                BranchId = request.BranchId,
                InvoiceNumber = invNumber,
                PatientId = request.PatientId,
                EncounterId = request.EncounterId,
                AppointmentId = request.AppointmentId,
                Currency = "USD",
                Status = "OPEN",
                IssuedAtUtc = DateTime.UtcNow,
                DueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7))
            };
            _db.Invoices.Add(invoice);
        }

        ChargeMasterItem? tariff = null;
        if (!string.IsNullOrWhiteSpace(request.ChargeMasterCode))
        {
            var code = request.ChargeMasterCode.Trim().ToUpperInvariant();
            tariff = await _db.ChargeMasterItems.AsNoTracking()
                .Where(c => c.OrganizationId == request.OrganizationId && c.ItemCode == code && c.IsActive &&
                            (c.BranchId == request.BranchId || c.BranchId == null))
                .OrderByDescending(c => c.BranchId != null) // Branch override takes precedence over org default
                .FirstOrDefaultAsync(ct);
        }

        var unitPrice = request.OverrideUnitPrice ?? tariff?.UnitPrice ?? 0m;
        var qty = Math.Max(0.01m, request.Quantity);
        var taxRate = tariff?.TaxRatePct ?? 0m;
        var rawSub = decimal.Round(qty * unitPrice, 2, MidpointRounding.AwayFromZero);
        var tax = decimal.Round(rawSub * (taxRate / 100m), 2, MidpointRounding.AwayFromZero);

        var line = new InvoiceLine
        {
            InvoiceId = invoice.Id,
            SourceModule = request.SourceModule.Trim().ToUpperInvariant(),
            SourceReferenceId = request.SourceReferenceId,
            ChargeMasterId = tariff?.Id,
            Description = string.IsNullOrWhiteSpace(request.Description) ? (tariff?.Name ?? "Hospital Service") : request.Description.Trim(),
            Quantity = qty,
            UnitPrice = unitPrice,
            DiscountAmount = 0m,
            TaxAmount = tax,
            LineTotal = rawSub + tax,
            DepartmentId = request.DepartmentId
        };

        invoice.Lines.Add(line);
        _db.InvoiceLines.Add(line);
        invoice.RecalculateTotals();

        await _db.SaveChangesAsync(ct);
        return invoice.Id;
    }

    public async Task<ErpInvoiceDto?> GetEncounterInvoiceAsync(Guid encounterId, CancellationToken ct = default)
    {
        var invoice = await _db.Invoices.AsNoTracking()
            .Include(i => i.Lines)
            .Include(i => i.Payments)
            .FirstOrDefaultAsync(i => i.EncounterId == encounterId && i.Status != "VOID", ct);

        return invoice == null ? null : MapInvoice(invoice);
    }

    public static ErpInvoiceDto MapInvoice(ErpInvoice i) => new(
        i.Id, i.InvoiceNumber, i.BranchId, i.PatientId, i.EncounterId, i.AppointmentId,
        i.PayerType, i.Currency, i.Subtotal, i.DiscountAmount, i.TaxAmount, i.TotalAmount,
        i.InsurancePayable, i.PatientPayable, i.PaidAmount, i.BalanceDue, i.Status,
        i.DueDate, i.IssuedAtUtc, i.PaidAtUtc,
        i.Lines.OrderBy(l => l.CreatedAtUtc).Select(l => new InvoiceLineDto(
            l.Id, l.SourceModule, l.SourceReferenceId, l.Description, l.Quantity,
            l.UnitPrice, l.DiscountAmount, l.TaxAmount, l.LineTotal, l.DepartmentId)).ToList(),
        i.Payments.OrderBy(p => p.ProcessedAtUtc).Select(p => new PaymentTransactionDto(
            p.Id, p.ReceiptNumber, p.PaymentMethod, p.TransactionType, p.Amount,
            p.Currency, p.Status, p.ExternalGatewayId, p.ProcessedAtUtc)).ToList());
}

public static class BillingModuleRegistration
{
    public static IServiceCollection AddBillingModule(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<BillingModuleDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", BillingModuleDbContext.Schema));
            options.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });

        services.AddScoped<IBillingModuleSeeder, BillingModuleSeeder>();
        services.AddScoped<BillingChargeService>();
        services.AddScoped<IBillingChargeApi>(sp => sp.GetRequiredService<BillingChargeService>());
        return services;
    }
}

using System.ComponentModel.DataAnnotations;
using HospitalErp.Infrastructure.Documents;
using HospitalErp.Modules.Billing.Contracts;
using HospitalErp.Modules.Billing.Module.Data;
using HospitalErp.Modules.Billing.Module.Domain;
using HospitalErp.Modules.Billing.Module.Services;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Stripe;

namespace HospitalErp.Modules.Billing.Module.Controllers;

[ApiController]
[Route("api/v1/billing")]
public sealed class BillingV1Controller : ControllerBase
{
    private readonly BillingModuleDbContext _db;
    private readonly BillingChargeService _chargeService;
    private readonly IBranchQueryApi _branchQueryApi;
    private readonly IPatientQueryApi _patientQueryApi;
    private readonly IErpPdfGenerator _pdfGenerator;
    private readonly IExecutionContext _executionContext;
    private readonly IConfiguration? _configuration;

    public BillingV1Controller(
        BillingModuleDbContext db,
        BillingChargeService chargeService,
        IBranchQueryApi branchQueryApi,
        IPatientQueryApi patientQueryApi,
        IErpPdfGenerator pdfGenerator,
        IExecutionContext executionContext,
        IConfiguration? configuration = null)
    {
        _db = db;
        _chargeService = chargeService;
        _branchQueryApi = branchQueryApi;
        _patientQueryApi = patientQueryApi;
        _pdfGenerator = pdfGenerator;
        _executionContext = executionContext;
        _configuration = configuration;
    }

    [HttpGet("charge-master")]
    [HasPermission(Permissions.Billing.InvoiceRead)]
    public async Task<IActionResult> GetChargeMaster([FromQuery] string? category = null, CancellationToken ct = default)
    {
        var query = _db.ChargeMasterItems.AsNoTracking()
            .Where(c => c.OrganizationId == _executionContext.OrganizationId && c.IsActive);

        if (!string.IsNullOrWhiteSpace(category))
        {
            var cat = category.Trim().ToUpperInvariant();
            query = query.Where(c => c.ServiceCategory == cat);
        }

        var items = await query.OrderBy(c => c.ServiceCategory).ThenBy(c => c.ItemCode)
            .Select(c => new ChargeMasterItemDto(
                c.Id, c.OrganizationId, c.BranchId, c.ItemCode, c.Name,
                c.ServiceCategory, c.CptCode, c.UnitPrice, c.TaxRatePct, c.GlRevenueAccountCode, c.IsActive))
            .ToListAsync(ct);

        return Ok(new { success = true, data = items });
    }

    [HttpPost("charge-master")]
    [HasPermission(Permissions.Billing.TariffManage)]
    public async Task<IActionResult> UpsertChargeMasterItem([FromBody] CreateChargeMasterDto dto, CancellationToken ct = default)
    {
        var code = dto.ItemCode.Trim().ToUpperInvariant();
        var existing = await _db.ChargeMasterItems.FirstOrDefaultAsync(
            c => c.OrganizationId == _executionContext.OrganizationId && c.BranchId == dto.BranchId && c.ItemCode == code, ct);

        if (existing != null)
        {
            existing.Name = dto.Name.Trim();
            existing.ServiceCategory = dto.ServiceCategory.Trim().ToUpperInvariant();
            existing.CptCode = dto.CptCode?.Trim();
            existing.UnitPrice = dto.UnitPrice;
            existing.TaxRatePct = dto.TaxRatePct;
            existing.GlRevenueAccountCode = dto.GlRevenueAccountCode?.Trim();
            existing.IsActive = true;
        }
        else
        {
            existing = new ChargeMasterItem
            {
                OrganizationId = _executionContext.OrganizationId,
                BranchId = dto.BranchId,
                ItemCode = code,
                Name = dto.Name.Trim(),
                ServiceCategory = dto.ServiceCategory.Trim().ToUpperInvariant(),
                CptCode = dto.CptCode?.Trim(),
                UnitPrice = dto.UnitPrice,
                TaxRatePct = dto.TaxRatePct,
                GlRevenueAccountCode = dto.GlRevenueAccountCode?.Trim(),
                IsActive = true
            };
            _db.ChargeMasterItems.Add(existing);
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new
        {
            success = true,
            data = new ChargeMasterItemDto(
                existing.Id, existing.OrganizationId, existing.BranchId, existing.ItemCode, existing.Name,
                existing.ServiceCategory, existing.CptCode, existing.UnitPrice, existing.TaxRatePct, existing.GlRevenueAccountCode, existing.IsActive)
        });
    }

    [HttpGet("invoices")]
    [HasPermission(Permissions.Billing.InvoiceRead)]
    public async Task<IActionResult> GetInvoices(
        [FromQuery] Guid? patientId = null,
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Invoices.AsNoTracking()
            .Include(i => i.Lines)
            .Include(i => i.Payments)
            .AsQueryable();

        if (patientId.HasValue) query = query.Where(i => i.PatientId == patientId.Value);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(i => i.Status == status.Trim().ToUpperInvariant());

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(i => i.IssuedAtUtc)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return Ok(new
        {
            success = true,
            data = new PagedResult<ErpInvoiceDto>(rows.Select(BillingChargeService.MapInvoice).ToList(), page, pageSize, total)
        });
    }

    [HttpGet("invoices/{id:guid}")]
    [HasPermission(Permissions.Billing.InvoiceRead)]
    public async Task<IActionResult> GetInvoiceById(Guid id, CancellationToken ct = default)
    {
        var invoice = await _db.Invoices.AsNoTracking()
            .Include(i => i.Lines)
            .Include(i => i.Payments)
            .FirstOrDefaultAsync(i => i.Id == id, ct);

        if (invoice == null) return NotFound(new { success = false, message = "Invoice not found." });
        return Ok(new { success = true, data = BillingChargeService.MapInvoice(invoice) });
    }

    [HttpPost("invoices")]
    [HasPermission(Permissions.Billing.InvoiceCreate)]
    public async Task<IActionResult> CreateInvoiceWithLines([FromBody] CreateErpInvoiceDto dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        Guid invoiceId = Guid.Empty;

        foreach (var line in dto.Lines)
        {
            invoiceId = await _chargeService.PostChargeLineAsync(new PostChargeLineRequest(
                OrganizationId: _executionContext.OrganizationId,
                BranchId: branchId,
                PatientId: dto.PatientId,
                EncounterId: dto.EncounterId,
                AppointmentId: dto.AppointmentId,
                DepartmentId: line.DepartmentId,
                SourceModule: "MANUAL",
                SourceReferenceId: null,
                ChargeMasterCode: line.ChargeMasterCode,
                Description: line.Description ?? string.Empty,
                Quantity: line.Quantity,
                OverrideUnitPrice: line.OverrideUnitPrice), ct);
        }

        var invoice = await _db.Invoices.AsNoTracking()
            .Include(i => i.Lines)
            .Include(i => i.Payments)
            .FirstAsync(i => i.Id == invoiceId, ct);

        return CreatedAtAction(nameof(GetInvoiceById), new { id = invoice.Id },
            new { success = true, data = BillingChargeService.MapInvoice(invoice) });
    }

    [HttpPost("invoices/{id:guid}/discount")]
    [HasPermission(Permissions.Billing.DiscountApprove)]
    public async Task<IActionResult> ApplyDiscount(Guid id, [FromBody] ApplyDiscountDto dto, CancellationToken ct = default)
    {
        var invoice = await _db.Invoices.Include(i => i.Lines).Include(i => i.Payments)
            .FirstOrDefaultAsync(i => i.Id == id, ct);
        if (invoice == null) return NotFound(new { success = false, message = "Invoice not found." });
        if (invoice.Status is "PAID" or "VOID")
            return BadRequest(new { success = false, message = "Cannot apply discount to a paid or void invoice." });

        invoice.DiscountAmount = Math.Min(dto.Amount, invoice.Subtotal);
        invoice.RecalculateTotals();
        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true, data = BillingChargeService.MapInvoice(invoice) });
    }

    [HttpPost("invoices/{id:guid}/payments")]
    [HasPermission(Permissions.Billing.PaymentCollect)]
    public async Task<IActionResult> CollectPayment(Guid id, [FromBody] CollectPaymentDto dto, CancellationToken ct = default)
    {
        var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault() ?? dto.IdempotencyKey;
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return BadRequest(new { success = false, message = "Idempotency-Key header or field is required for payment collection." });

        // Return existing transaction cleanly on idempotent retry
        var existingTx = await _db.PaymentTransactions.AsNoTracking()
            .FirstOrDefaultAsync(p => p.IdempotencyKey == idempotencyKey, ct);
        if (existingTx != null)
        {
            var existingInv = await _db.Invoices.AsNoTracking().Include(i => i.Lines).Include(i => i.Payments)
                .FirstAsync(i => i.Id == existingTx.InvoiceId, ct);
            return Ok(new { success = true, idempotentReplay = true, data = BillingChargeService.MapInvoice(existingInv) });
        }

        var invoice = await _db.Invoices.Include(i => i.Lines).Include(i => i.Payments)
            .FirstOrDefaultAsync(i => i.Id == id, ct);
        if (invoice == null) return NotFound(new { success = false, message = "Invoice not found." });
        if (invoice.Status is "PAID" or "VOID")
            return BadRequest(new { success = false, message = $"Invoice status '{invoice.Status}' cannot accept payments." });
        if (dto.Amount > invoice.BalanceDue)
            return BadRequest(new { success = false, message = $"Payment amount exceeds balance due ({invoice.BalanceDue:0.00})." });

        CashierShift? activeShift = null;
        if (dto.CashierShiftId.HasValue)
        {
            activeShift = await _db.CashierShifts.FirstOrDefaultAsync(s => s.Id == dto.CashierShiftId.Value && s.Status == "OPEN", ct);
            if (activeShift == null)
                return BadRequest(new { success = false, message = "Specified cashier shift is not open." });
        }

        var receiptNo = await _chargeService.NextNumberAsync(invoice.OrganizationId, "RCP", ct);
        var method = dto.PaymentMethod.Trim().ToUpperInvariant();
        var tx = new PaymentTransaction
        {
            OrganizationId = invoice.OrganizationId,
            BranchId = invoice.BranchId,
            ReceiptNumber = receiptNo,
            InvoiceId = invoice.Id,
            CashierShiftId = activeShift?.Id,
            PaymentMethod = method,
            TransactionType = "PAYMENT",
            Amount = dto.Amount,
            Currency = invoice.Currency,
            Status = "SUCCEEDED",
            ExternalGatewayId = dto.ExternalReference?.Trim(),
            IdempotencyKey = idempotencyKey.Trim(),
            ProcessedByUserId = _executionContext.UserId,
            ProcessedAtUtc = DateTime.UtcNow
        };

        if (activeShift != null && method == "CASH")
        {
            activeShift.ExpectedCash += dto.Amount;
        }

        invoice.Payments.Add(tx);
        _db.PaymentTransactions.Add(tx);
        invoice.RecalculateTotals();
        await _db.SaveChangesAsync(ct);

        return Ok(new { success = true, data = BillingChargeService.MapInvoice(invoice) });
    }

    [HttpPost("invoices/{id:guid}/refunds")]
    [HasPermission(Permissions.Billing.RefundApprove)]
    public async Task<IActionResult> RefundPayment(Guid id, [FromBody] CollectPaymentDto dto, CancellationToken ct = default)
    {
        var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault() ?? dto.IdempotencyKey;
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return BadRequest(new { success = false, message = "Idempotency-Key is required for refunds." });

        var invoice = await _db.Invoices.Include(i => i.Lines).Include(i => i.Payments)
            .FirstOrDefaultAsync(i => i.Id == id, ct);
        if (invoice == null) return NotFound(new { success = false, message = "Invoice not found." });
        if (dto.Amount > invoice.PaidAmount)
            return BadRequest(new { success = false, message = "Refund exceeds net paid amount." });

        var receiptNo = await _chargeService.NextNumberAsync(invoice.OrganizationId, "RFD", ct);
        var tx = new PaymentTransaction
        {
            OrganizationId = invoice.OrganizationId,
            BranchId = invoice.BranchId,
            ReceiptNumber = receiptNo,
            InvoiceId = invoice.Id,
            PaymentMethod = dto.PaymentMethod.Trim().ToUpperInvariant(),
            TransactionType = "REFUND",
            Amount = dto.Amount,
            Currency = invoice.Currency,
            Status = "SUCCEEDED",
            IdempotencyKey = idempotencyKey.Trim(),
            ProcessedByUserId = _executionContext.UserId,
            ProcessedAtUtc = DateTime.UtcNow
        };

        invoice.Payments.Add(tx);
        _db.PaymentTransactions.Add(tx);
        invoice.RecalculateTotals();
        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true, data = BillingChargeService.MapInvoice(invoice) });
    }

    [HttpPost("invoices/{id:guid}/stripe-intent")]
    [HasPermission(Permissions.Billing.PaymentCollect)]
    public async Task<IActionResult> CreateStripePaymentIntent(Guid id, CancellationToken ct = default)
    {
        var secretKey = _configuration?["Stripe:SecretKey"];
        if (string.IsNullOrWhiteSpace(secretKey))
            return StatusCode(503, new { success = false, message = "Stripe SecretKey is not configured on this environment." });

        var invoice = await _db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);
        if (invoice == null) return NotFound(new { success = false, message = "Invoice not found." });
        if (invoice.Status is "PAID" or "VOID" || invoice.BalanceDue <= 0m)
            return BadRequest(new { success = false, message = "Invoice has no payable balance." });

        var client = new StripeClient(secretKey);
        var service = new PaymentIntentService(client);
        var intent = await service.CreateAsync(new PaymentIntentCreateOptions
        {
            Amount = (long)decimal.Round(invoice.BalanceDue * 100m, 0, MidpointRounding.AwayFromZero),
            Currency = invoice.Currency.ToLowerInvariant(),
            AutomaticPaymentMethods = new PaymentIntentAutomaticPaymentMethodsOptions { Enabled = true },
            Metadata = new Dictionary<string, string>
            {
                ["erp_invoice_id"] = invoice.Id.ToString(),
                ["erp_invoice_number"] = invoice.InvoiceNumber
            }
        }, cancellationToken: ct);

        return Ok(new { success = true, data = new { clientSecret = intent.ClientSecret, paymentIntentId = intent.Id } });
    }

    [HttpPost("webhooks/stripe")]
    [AllowAnonymous]
    public async Task<IActionResult> HandleStripeWebhook(CancellationToken ct = default)
    {
        var webhookSecret = _configuration?["Stripe:WebhookSecret"];
        var signature = Request.Headers["Stripe-Signature"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(webhookSecret) || string.IsNullOrWhiteSpace(signature))
            return BadRequest(new { success = false, message = "Stripe webhook secret or signature missing." });

        using var reader = new StreamReader(Request.Body);
        var payload = await reader.ReadToEndAsync(ct);

        Event stripeEvent;
        try
        {
            stripeEvent = EventUtility.ConstructEvent(payload, signature, webhookSecret);
        }
        catch (StripeException)
        {
            return BadRequest(new { success = false, message = "Invalid Stripe webhook signature." });
        }

        if (stripeEvent.Type != "payment_intent.succeeded" || stripeEvent.Data.Object is not PaymentIntent intent)
        {
            return Ok(new { received = true, ignored = true });
        }

        if (!intent.Metadata.TryGetValue("erp_invoice_id", out var rawInvoiceId) || !Guid.TryParse(rawInvoiceId, out var invoiceId))
        {
            return Ok(new { received = true, ignored = true });
        }

        var idempKey = $"stripe:{stripeEvent.Id}";
        if (await _db.PaymentTransactions.IgnoreQueryFilters().AnyAsync(p => p.IdempotencyKey == idempKey, ct))
        {
            return Ok(new { received = true, idempotentReplay = true });
        }

        var invoice = await _db.Invoices.IgnoreQueryFilters()
            .Include(i => i.Lines).Include(i => i.Payments)
            .FirstOrDefaultAsync(i => i.Id == invoiceId && !i.IsDeleted, ct);
        if (invoice == null) return Ok(new { received = true, notFound = true });

        var paidAmount = decimal.Round((intent.AmountReceived > 0 ? intent.AmountReceived : intent.Amount) / 100m, 2, MidpointRounding.AwayFromZero);
        var receiptNo = await _chargeService.NextNumberAsync(invoice.OrganizationId, "RCP", ct);
        var tx = new PaymentTransaction
        {
            OrganizationId = invoice.OrganizationId,
            BranchId = invoice.BranchId,
            ReceiptNumber = receiptNo,
            InvoiceId = invoice.Id,
            PaymentMethod = "STRIPE_ONLINE",
            TransactionType = "PAYMENT",
            Amount = paidAmount,
            Currency = invoice.Currency,
            Status = "SUCCEEDED",
            ExternalGatewayId = intent.Id,
            IdempotencyKey = idempKey,
            ProcessedAtUtc = DateTime.UtcNow
        };

        invoice.Payments.Add(tx);
        _db.PaymentTransactions.Add(tx);
        invoice.RecalculateTotals();
        await _db.SaveChangesAsync(ct);

        return Ok(new { received = true, invoiceId = invoice.Id, status = invoice.Status });
    }

    [HttpGet("invoices/{id:guid}/pdf")]
    [HasPermission(Permissions.Billing.InvoiceRead)]
    public async Task<IActionResult> DownloadInvoicePdf(Guid id, CancellationToken ct = default)
    {
        var invoice = await _db.Invoices.AsNoTracking()
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.Id == id, ct);
        if (invoice == null) return NotFound();

        var patient = await _patientQueryApi.GetByIdAsync(invoice.PatientId, ct);
        var branch = await _branchQueryApi.GetBranchByIdAsync(invoice.BranchId, ct);

        var bytes = _pdfGenerator.RenderInvoicePdf(new InvoicePdfModel(
            HospitalName: "PatientCare Health Network",
            BranchName: branch?.Name ?? "Hospital Branch",
            InvoiceNumber: invoice.InvoiceNumber,
            IssuedAtUtc: invoice.IssuedAtUtc,
            Status: invoice.Status,
            PatientName: patient != null ? $"{patient.FirstName} {patient.LastName}" : invoice.PatientId.ToString(),
            PatientMrn: patient?.Mrn ?? "N/A",
            Currency: invoice.Currency,
            Lines: invoice.Lines.Select(l => new InvoicePdfLine(l.Description, l.Quantity, l.UnitPrice, l.DiscountAmount, l.TaxAmount, l.LineTotal)).ToList(),
            Subtotal: invoice.Subtotal,
            DiscountAmount: invoice.DiscountAmount,
            TaxAmount: invoice.TaxAmount,
            TotalAmount: invoice.TotalAmount,
            PaidAmount: invoice.PaidAmount,
            BalanceDue: invoice.BalanceDue));

        return File(bytes, "application/pdf", $"{invoice.InvoiceNumber}.pdf");
    }

    [HttpPost("shifts/open")]
    [HasPermission(Permissions.Billing.ShiftManage)]
    public async Task<IActionResult> OpenShift([FromBody] OpenCashierShiftDto dto, CancellationToken ct = default)
    {
        if (!_executionContext.UserId.HasValue) return Unauthorized();
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);

        var hasOpen = await _db.CashierShifts.AnyAsync(
            s => s.BranchId == branchId && s.CashierUserId == _executionContext.UserId.Value && s.Status == "OPEN", ct);
        if (hasOpen) return BadRequest(new { success = false, message = "You already have an open cashier shift on this branch." });

        var shift = new CashierShift
        {
            OrganizationId = _executionContext.OrganizationId,
            BranchId = branchId,
            CashierUserId = _executionContext.UserId.Value,
            OpeningFloat = dto.OpeningFloat,
            ExpectedCash = dto.OpeningFloat,
            Status = "OPEN"
        };

        _db.CashierShifts.Add(shift);
        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true, data = MapShift(shift) });
    }

    [HttpPost("shifts/{id:guid}/close")]
    [HasPermission(Permissions.Billing.ShiftManage)]
    public async Task<IActionResult> CloseShift(Guid id, [FromBody] CloseCashierShiftDto dto, CancellationToken ct = default)
    {
        var shift = await _db.CashierShifts.FirstOrDefaultAsync(s => s.Id == id && s.Status == "OPEN", ct);
        if (shift == null) return NotFound(new { success = false, message = "Open shift not found." });

        shift.CountedCash = dto.CountedCash;
        shift.Variance = dto.CountedCash - shift.ExpectedCash;
        shift.ClosedAtUtc = DateTime.UtcNow;
        shift.Status = "CLOSED";
        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true, data = MapShift(shift) });
    }

    private static CashierShiftDto MapShift(CashierShift s) => new(
        s.Id, s.BranchId, s.CashierUserId, s.OpenedAtUtc, s.ClosedAtUtc,
        s.OpeningFloat, s.ExpectedCash, s.CountedCash, s.Variance, s.Status);
}

public sealed class CreateChargeMasterDto
{
    public Guid? BranchId { get; set; }
    [Required, MaxLength(40)] public string ItemCode { get; set; } = string.Empty;
    [Required, MaxLength(200)] public string Name { get; set; } = string.Empty;
    [Required, MaxLength(30)] public string ServiceCategory { get; set; } = "CONSULTATION";
    [MaxLength(20)] public string? CptCode { get; set; }
    [Range(0, 1000000)] public decimal UnitPrice { get; set; }
    [Range(0, 50)] public decimal TaxRatePct { get; set; }
    [MaxLength(30)] public string? GlRevenueAccountCode { get; set; }
}

public sealed class CreateInvoiceLineRequestDto
{
    public string? ChargeMasterCode { get; set; }
    [MaxLength(300)] public string? Description { get; set; }
    [Range(0.01, 10000)] public decimal Quantity { get; set; } = 1m;
    [Range(0, 1000000)] public decimal? OverrideUnitPrice { get; set; }
    public Guid? DepartmentId { get; set; }
}

public sealed class CreateErpInvoiceDto
{
    public Guid? BranchId { get; set; }
    [Required] public Guid PatientId { get; set; }
    public Guid? EncounterId { get; set; }
    public Guid? AppointmentId { get; set; }
    [Required, MinLength(1)] public List<CreateInvoiceLineRequestDto> Lines { get; set; } = new();
}

public sealed class ApplyDiscountDto
{
    [Range(0, 1000000)] public decimal Amount { get; set; }
}

public sealed class CollectPaymentDto
{
    [Range(0.01, 1000000)] public decimal Amount { get; set; }
    [Required, MaxLength(20)] public string PaymentMethod { get; set; } = "CASH";
    public Guid? CashierShiftId { get; set; }
    [MaxLength(120)] public string? ExternalReference { get; set; }
    [MaxLength(100)] public string? IdempotencyKey { get; set; }
}

public sealed class OpenCashierShiftDto
{
    public Guid? BranchId { get; set; }
    [Range(0, 1000000)] public decimal OpeningFloat { get; set; }
}

public sealed class CloseCashierShiftDto
{
    [Range(0, 1000000)] public decimal CountedCash { get; set; }
}

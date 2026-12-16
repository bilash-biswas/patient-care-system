using System.ComponentModel.DataAnnotations;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Modules.Procurement.Module.Data;
using HospitalErp.Modules.Procurement.Module.Domain;
using HospitalErp.Modules.Procurement.Module.Services;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalErp.Modules.Procurement.Module.Controllers;

[ApiController]
[Route("api/v1/procurement")]
public sealed class ProcurementV1Controller : ControllerBase
{
    private readonly ProcurementModuleDbContext _db;
    private readonly ProcurementWorkflowService _workflow;
    private readonly IBranchQueryApi _branchQueryApi;
    private readonly IExecutionContext _executionContext;

    public ProcurementV1Controller(
        ProcurementModuleDbContext db,
        ProcurementWorkflowService workflow,
        IBranchQueryApi branchQueryApi,
        IExecutionContext executionContext)
    {
        _db = db;
        _workflow = workflow;
        _branchQueryApi = branchQueryApi;
        _executionContext = executionContext;
    }

    [HttpGet("vendors")]
    [HasPermission(Permissions.Procurement.RequisitionCreate)]
    public async Task<IActionResult> GetVendors(CancellationToken ct = default)
    {
        var rows = await _db.Vendors.AsNoTracking()
            .Where(v => v.OrganizationId == _executionContext.OrganizationId && v.IsActive)
            .OrderBy(v => v.Name).ToListAsync(ct);

        return Ok(new { success = true, data = rows.Select(ProcurementWorkflowService.MapVendor).ToList() });
    }

    [HttpPost("vendors")]
    [HasPermission(Permissions.Procurement.VendorManage)]
    public async Task<IActionResult> UpsertVendor([FromBody] UpsertVendorRequest dto, CancellationToken ct = default)
    {
        var code = dto.VendorCode.Trim().ToUpperInvariant();
        var vendor = await _db.Vendors.FirstOrDefaultAsync(
            v => v.OrganizationId == _executionContext.OrganizationId && v.VendorCode == code, ct);

        if (vendor == null)
        {
            vendor = new Vendor
            {
                OrganizationId = _executionContext.OrganizationId,
                VendorCode = code,
                Name = dto.Name.Trim(),
                Category = dto.Category.Trim().ToUpperInvariant(),
                TaxId = dto.TaxId?.Trim(),
                PaymentTermsDays = Math.Max(0, dto.PaymentTermsDays),
                ContactEmail = dto.ContactEmail?.Trim(),
                IsActive = true
            };
            _db.Vendors.Add(vendor);
        }
        else
        {
            vendor.Name = dto.Name.Trim();
            vendor.Category = dto.Category.Trim().ToUpperInvariant();
            vendor.TaxId = dto.TaxId?.Trim();
            vendor.PaymentTermsDays = Math.Max(0, dto.PaymentTermsDays);
            vendor.ContactEmail = dto.ContactEmail?.Trim();
            vendor.IsActive = true;
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true, data = ProcurementWorkflowService.MapVendor(vendor) });
    }

    [HttpGet("requisitions")]
    [HasPermission(Permissions.Procurement.RequisitionCreate)]
    public async Task<IActionResult> GetRequisitions([FromQuery] string? status = null, CancellationToken ct = default)
    {
        var query = _db.Requisitions.AsNoTracking().Include(r => r.Lines).AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(r => r.Status == status.Trim().ToUpperInvariant());
        var rows = await query.OrderByDescending(r => r.CreatedAtUtc).Take(50).ToListAsync(ct);
        return Ok(new { success = true, data = rows.Select(ProcurementWorkflowService.MapPr).ToList() });
    }

    [HttpPost("requisitions")]
    [HasPermission(Permissions.Procurement.RequisitionCreate)]
    public async Task<IActionResult> CreateRequisition([FromBody] CreatePrRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var res = await _workflow.CreateRequisitionAsync(
            _executionContext.OrganizationId, branchId, dto.DepartmentId,
            _executionContext.UserId ?? Guid.Empty, dto.Notes, dto.Lines, ct);

        if (res.IsFailure) return BadRequest(new { success = false, message = res.Error?.Message });
        return Ok(new { success = true, data = res.Value });
    }

    [HttpPatch("requisitions/{id:guid}/decision")]
    [HasPermission(Permissions.Procurement.RequisitionApprove)]
    public async Task<IActionResult> DecideRequisition(Guid id, [FromBody] DecidePrRequest dto, CancellationToken ct = default)
    {
        var res = await _workflow.DecideRequisitionAsync(id, dto.Approve, _executionContext.UserId ?? Guid.Empty, ct);
        if (res.IsFailure) return BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });
        return Ok(new { success = true, data = res.Value });
    }

    [HttpGet("purchase-orders")]
    [HasPermission(Permissions.Procurement.PurchaseOrderManage)]
    public async Task<IActionResult> GetPurchaseOrders([FromQuery] string? status = null, CancellationToken ct = default)
    {
        var query = _db.PurchaseOrders.AsNoTracking().Include(p => p.Lines).AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(p => p.Status == status.Trim().ToUpperInvariant());
        var rows = await query.OrderByDescending(p => p.IssuedAtUtc).Take(50).ToListAsync(ct);
        return Ok(new { success = true, data = rows.Select(ProcurementWorkflowService.MapPo).ToList() });
    }

    [HttpPost("purchase-orders")]
    [HasPermission(Permissions.Procurement.PurchaseOrderManage)]
    public async Task<IActionResult> IssuePurchaseOrder([FromBody] CreatePoRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var res = await _workflow.IssuePurchaseOrderAsync(new CreatePoCommand(
            _executionContext.OrganizationId, branchId, dto.VendorId, dto.PurchaseRequisitionId,
            dto.ExpectedDeliveryDate, dto.TaxRatePct, dto.Lines), ct);

        if (res.IsFailure) return BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });
        return Ok(new { success = true, data = res.Value });
    }

    [HttpPost("purchase-orders/{id:guid}/grn")]
    [HasPermission(Permissions.Procurement.GrnReceive)]
    public async Task<IActionResult> PostGrn(Guid id, [FromBody] PostGrnRequest dto, CancellationToken ct = default)
    {
        var idempKey = Request.Headers["Idempotency-Key"].FirstOrDefault() ?? dto.IdempotencyKey;
        if (string.IsNullOrWhiteSpace(idempKey))
            return BadRequest(new { success = false, code = "idempotency_required", message = "Idempotency-Key header is required." });

        var res = await _workflow.PostGoodsReceiptAsync(new PostGrnCommand(
            id, dto.VendorInvoiceNumber, idempKey, dto.Lines, _executionContext.UserId), ct);

        if (res.IsFailure)
            return res.Error?.Code == "over_receipt_blocked"
                ? Conflict(new { success = false, code = res.Error.Code, message = res.Error.Message })
                : BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }
}

public sealed record UpsertVendorRequest(
    [Required, MaxLength(30)] string VendorCode,
    [Required, MaxLength(200)] string Name,
    string Category = "MEDICAL_CONSUMABLES",
    [MaxLength(50)] string? TaxId = null,
    int PaymentTermsDays = 30,
    [MaxLength(150)] string? ContactEmail = null);

public sealed record CreatePrRequest(
    Guid? BranchId,
    Guid? DepartmentId,
    [MaxLength(500)] string? Notes,
    [Required, MinLength(1)] List<PrLineInput> Lines);

public sealed record DecidePrRequest(bool Approve);

public sealed record CreatePoRequest(
    Guid? BranchId,
    [Required] Guid VendorId,
    Guid? PurchaseRequisitionId,
    DateOnly ExpectedDeliveryDate,
    [Range(0, 50)] decimal TaxRatePct = 0m,
    [Required, MinLength(1)] List<PoLineInput> Lines = null!);

public sealed record PostGrnRequest(
    [Required, MaxLength(80)] string VendorInvoiceNumber,
    string? IdempotencyKey,
    [Required, MinLength(1)] List<GrnLineInput> Lines);

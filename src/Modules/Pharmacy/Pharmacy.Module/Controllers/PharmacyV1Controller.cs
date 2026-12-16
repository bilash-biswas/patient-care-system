using System.ComponentModel.DataAnnotations;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Modules.Pharmacy.Contracts;
using HospitalErp.Modules.Pharmacy.Module.Data;
using HospitalErp.Modules.Pharmacy.Module.Domain;
using HospitalErp.Modules.Pharmacy.Module.Services;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalErp.Modules.Pharmacy.Module.Controllers;

[ApiController]
[Route("api/v1/pharmacy")]
public sealed class PharmacyV1Controller : ControllerBase
{
    private readonly PharmacyModuleDbContext _db;
    private readonly FefoPharmacyService _service;
    private readonly IBranchQueryApi _branchQueryApi;
    private readonly IExecutionContext _executionContext;

    public PharmacyV1Controller(
        PharmacyModuleDbContext db,
        FefoPharmacyService service,
        IBranchQueryApi branchQueryApi,
        IExecutionContext executionContext)
    {
        _db = db;
        _service = service;
        _branchQueryApi = branchQueryApi;
        _executionContext = executionContext;
    }

    [HttpGet("formulary")]
    [HasPermission(Permissions.Pharmacy.FormularyRead)]
    public async Task<IActionResult> GetFormulary([FromQuery] string? q = null, CancellationToken ct = default)
    {
        var query = _db.FormularyItems.AsNoTracking()
            .Where(f => f.OrganizationId == _executionContext.OrganizationId && f.IsActive);

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(f =>
                EF.Functions.ILike(f.DrugCode, $"%{term}%") ||
                EF.Functions.ILike(f.GenericName, $"%{term}%") ||
                (f.BrandName != null && EF.Functions.ILike(f.BrandName, $"%{term}%")));
        }

        var items = await query.OrderBy(f => f.GenericName)
            .Select(f => FefoPharmacyService.MapFormulary(f))
            .ToListAsync(ct);

        return Ok(new { success = true, data = items });
    }

    [HttpPost("formulary")]
    [HasPermission(Permissions.Pharmacy.FormularyManage)]
    public async Task<IActionResult> UpsertFormularyItem([FromBody] UpsertFormularyRequest dto, CancellationToken ct = default)
    {
        var code = dto.DrugCode.Trim().ToUpperInvariant();
        var item = await _db.FormularyItems.FirstOrDefaultAsync(
            f => f.OrganizationId == _executionContext.OrganizationId && f.DrugCode == code, ct);

        if (item == null)
        {
            item = new DrugFormularyItem
            {
                OrganizationId = _executionContext.OrganizationId,
                DrugCode = code,
                GenericName = dto.GenericName.Trim(),
                BrandName = dto.BrandName?.Trim(),
                Strength = dto.Strength.Trim(),
                DosageForm = dto.DosageForm.Trim().ToUpperInvariant(),
                AtcCode = dto.AtcCode?.Trim(),
                IsControlledSubstance = dto.IsControlledSubstance,
                ReorderLevel = Math.Max(0, dto.ReorderLevel),
                DefaultUnitPrice = dto.DefaultUnitPrice,
                IsActive = true
            };
            _db.FormularyItems.Add(item);
        }
        else
        {
            item.GenericName = dto.GenericName.Trim();
            item.BrandName = dto.BrandName?.Trim();
            item.Strength = dto.Strength.Trim();
            item.DosageForm = dto.DosageForm.Trim().ToUpperInvariant();
            item.AtcCode = dto.AtcCode?.Trim();
            item.IsControlledSubstance = dto.IsControlledSubstance;
            item.ReorderLevel = Math.Max(0, dto.ReorderLevel);
            item.DefaultUnitPrice = dto.DefaultUnitPrice;
            item.IsActive = true;
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true, data = FefoPharmacyService.MapFormulary(item) });
    }

    [HttpGet("batches")]
    [HasPermission(Permissions.Pharmacy.FormularyRead)]
    public async Task<IActionResult> GetBatches([FromQuery] Guid? formularyItemId = null, CancellationToken ct = default)
    {
        var query = _db.DrugBatches.AsNoTracking().Include(b => b.FormularyItem).AsQueryable();
        if (formularyItemId.HasValue) query = query.Where(b => b.FormularyItemId == formularyItemId.Value);

        var items = await query.OrderBy(b => b.ExpiryDate)
            .Select(b => FefoPharmacyService.MapBatch(b, b.FormularyItem))
            .ToListAsync(ct);

        return Ok(new { success = true, data = items });
    }

    [HttpPost("batches")]
    [HasPermission(Permissions.Pharmacy.BatchManage)]
    public async Task<IActionResult> ReceiveBatch([FromBody] ReceiveBatchRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var result = await _service.ReceiveBatchAsync(new ReceiveDrugBatchCommand(
            _executionContext.OrganizationId, branchId, dto.FormularyItemId,
            dto.StoreLocationCode, dto.BatchNumber, dto.ExpiryDate, dto.Quantity,
            dto.UnitCost, dto.SellingPrice, dto.SupplierId, dto.Notes), ct);

        if (result.IsFailure)
            return BadRequest(new { success = false, code = result.Error?.Code, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpGet("alerts")]
    [HasPermission(Permissions.Pharmacy.FormularyRead)]
    public async Task<IActionResult> GetAlerts([FromQuery] int expiryDays = 30, CancellationToken ct = default)
    {
        var branchId = _executionContext.BranchId;
        var summary = await _service.GetAlertsAsync(branchId, expiryDays, ct);
        return Ok(new { success = true, data = summary });
    }

    [HttpPost("dispense")]
    [HasPermission(Permissions.Pharmacy.DispenseExecute)]
    public async Task<IActionResult> Dispense([FromBody] DispenseRequest dto, CancellationToken ct = default)
    {
        var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault() ?? dto.IdempotencyKey;
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return BadRequest(new { success = false, code = "idempotency_required", message = "Idempotency-Key header is required." });

        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var result = await _service.DispenseFefoAsync(new DispenseFefoCommand(
            _executionContext.OrganizationId, branchId, dto.PatientId, dto.PrescriptionId,
            dto.EncounterId, dto.DepartmentId, _executionContext.UserId, idempotencyKey,
            dto.StoreLocationCode, dto.Lines, dto.OverrideAllergyWarning), ct);

        if (result.IsFailure)
            return result.Error?.Code == "severe_allergy_blocked" || result.Error?.Code == "insufficient_stock"
                ? Conflict(new { success = false, code = result.Error.Code, message = result.Error.Message })
                : BadRequest(new { success = false, code = result.Error?.Code, message = result.Error?.Message });

        return Ok(new { success = true, data = result.Value });
    }

    [HttpGet("stock-movements")]
    [HasPermission(Permissions.Pharmacy.FormularyRead)]
    public async Task<IActionResult> GetStockMovements(
        [FromQuery] Guid? formularyItemId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 30,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.StockMovements.AsNoTracking().AsQueryable();
        if (formularyItemId.HasValue) query = query.Where(m => m.FormularyItemId == formularyItemId.Value);

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(m => m.OccurredAtUtc)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(m => new StockMovementDto(
                m.Id, m.BranchId, m.FormularyItemId, m.DrugBatchId, m.StoreLocationCode,
                m.MovementType, m.QuantityDelta, m.BalanceAfter, m.ReferenceType,
                m.ReferenceId, m.Notes, m.OccurredAtUtc))
            .ToListAsync(ct);

        return Ok(new { success = true, data = new PagedResult<StockMovementDto>(items, page, pageSize, total) });
    }

    [HttpGet("refills")]
    [HasPermission(Permissions.Pharmacy.RefillRead)]
    public async Task<IActionResult> GetRefillRequests([FromQuery] string? status = null, CancellationToken ct = default)
    {
        var query = _db.RefillRequests.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim().ToUpperInvariant();
            query = query.Where(r => r.Status == st);
        }

        var items = await query.OrderByDescending(r => r.CreatedAtUtc)
            .Select(r => new PharmacyRefillRequestDto(
                r.Id, r.BranchId, r.PatientId, r.PrescriptionId, r.Status,
                r.Notes, r.DecidedByUserId, r.DecidedAtUtc, r.DecisionNotes, r.CreatedAtUtc))
            .ToListAsync(ct);

        return Ok(new { success = true, data = items });
    }

    [HttpPost("refills")]
    [HasPermission(Permissions.Pharmacy.RefillRead)]
    public async Task<IActionResult> CreateRefillRequest([FromBody] CreateRefillRequestDto dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var refill = new PharmacyRefillRequest
        {
            OrganizationId = _executionContext.OrganizationId,
            BranchId = branchId,
            PatientId = dto.PatientId,
            PrescriptionId = dto.PrescriptionId,
            Status = "PENDING",
            Notes = dto.Notes?.Trim()
        };
        _db.RefillRequests.Add(refill);
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            success = true,
            data = new PharmacyRefillRequestDto(
                refill.Id, refill.BranchId, refill.PatientId, refill.PrescriptionId, refill.Status,
                refill.Notes, refill.DecidedByUserId, refill.DecidedAtUtc, refill.DecisionNotes, refill.CreatedAtUtc)
        });
    }

    [HttpPatch("refills/{id:guid}/decision")]
    [HasPermission(Permissions.Pharmacy.RefillDecide)]
    public async Task<IActionResult> DecideRefill(Guid id, [FromBody] DecideRefillRequest dto, CancellationToken ct = default)
    {
        var refill = await _db.RefillRequests.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (refill == null) return NotFound(new { success = false, message = "Refill request not found." });
        if (refill.Status != "PENDING")
            return Conflict(new { success = false, message = $"Refill request is already {refill.Status}." });

        refill.Status = dto.Approve ? "APPROVED" : "DENIED";
        refill.DecidedByUserId = _executionContext.UserId;
        refill.DecidedAtUtc = DateTime.UtcNow;
        refill.DecisionNotes = dto.DecisionNotes?.Trim();
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            success = true,
            data = new PharmacyRefillRequestDto(
                refill.Id, refill.BranchId, refill.PatientId, refill.PrescriptionId, refill.Status,
                refill.Notes, refill.DecidedByUserId, refill.DecidedAtUtc, refill.DecisionNotes, refill.CreatedAtUtc)
        });
    }
}

public sealed record UpsertFormularyRequest(
    [Required, MaxLength(40)] string DrugCode,
    [Required, MaxLength(200)] string GenericName,
    [MaxLength(200)] string? BrandName,
    [Required, MaxLength(60)] string Strength,
    [Required, MaxLength(40)] string DosageForm,
    [MaxLength(20)] string? AtcCode,
    bool IsControlledSubstance = false,
    int ReorderLevel = 20,
    [Range(0, 1000000)] decimal DefaultUnitPrice = 1m);

public sealed record ReceiveBatchRequest(
    Guid? BranchId,
    [Required] Guid FormularyItemId,
    string StoreLocationCode = "MAIN_PHARMACY",
    [Required, MaxLength(60)] string BatchNumber = "",
    DateOnly ExpiryDate = default,
    [Range(0.01, 10000000)] decimal Quantity = 1m,
    [Range(0, 1000000)] decimal UnitCost = 0m,
    decimal? SellingPrice = null,
    Guid? SupplierId = null,
    [MaxLength(500)] string? Notes = null);

public sealed record DispenseRequest(
    Guid? BranchId,
    [Required] Guid PatientId,
    Guid? PrescriptionId,
    Guid? EncounterId,
    Guid? DepartmentId,
    string? IdempotencyKey,
    string StoreLocationCode = "MAIN_PHARMACY",
    [Required, MinLength(1)] List<DispenseLineInput> Lines = null!,
    bool OverrideAllergyWarning = false);

public sealed record CreateRefillRequestDto(
    Guid? BranchId,
    [Required] Guid PatientId,
    [Required] Guid PrescriptionId,
    [MaxLength(500)] string? Notes = null);

public sealed record DecideRefillRequest(bool Approve, [MaxLength(500)] string? DecisionNotes = null);

using System.ComponentModel.DataAnnotations;
using HospitalErp.Modules.Assets.Module.Data;
using HospitalErp.Modules.Assets.Module.Services;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalErp.Modules.Assets.Module.Controllers;

[ApiController]
[Route("api/v1/assets")]
public sealed class AssetsV1Controller : ControllerBase
{
    private readonly AssetsModuleDbContext _db;
    private readonly AssetManagementService _service;
    private readonly IBranchQueryApi _branchQueryApi;
    private readonly IExecutionContext _executionContext;

    public AssetsV1Controller(
        AssetsModuleDbContext db,
        AssetManagementService service,
        IBranchQueryApi branchQueryApi,
        IExecutionContext executionContext)
    {
        _db = db;
        _service = service;
        _branchQueryApi = branchQueryApi;
        _executionContext = executionContext;
    }

    [HttpGet("registry")]
    [HasPermission(Permissions.Assets.AssetRead)]
    public async Task<IActionResult> GetAssets([FromQuery] string? category = null, [FromQuery] string? status = null, CancellationToken ct = default)
    {
        var query = _db.Assets.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(a => a.Category == category.Trim().ToUpperInvariant());
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(a => a.Status == status.Trim().ToUpperInvariant());

        var rows = await query.OrderBy(a => a.AssetTag).ToListAsync(ct);
        return Ok(new { success = true, data = rows.Select(AssetManagementService.MapAsset).ToList() });
    }

    [HttpPost("registry")]
    [HasPermission(Permissions.Assets.AssetManage)]
    public async Task<IActionResult> RegisterAsset([FromBody] RegisterAssetRequest dto, CancellationToken ct = default)
    {
        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var res = await _service.RegisterAssetAsync(new RegisterAssetCommand(
            _executionContext.OrganizationId, branchId, dto.AssetTag, dto.Name, dto.Category,
            dto.Manufacturer, dto.Model, dto.SerialNumber, dto.DepartmentId, dto.LocationLabel,
            dto.PurchaseDate, dto.PurchaseCost, dto.WarrantyExpiryDate, dto.CalibrationIntervalDays,
            dto.NextCalibrationDueDate, dto.NextPmDueDate), ct);

        if (res.IsFailure)
            return res.Error?.Code == "duplicate_tag"
                ? Conflict(new { success = false, code = res.Error.Code, message = res.Error.Message })
                : BadRequest(new { success = false, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }

    [HttpGet("compliance-alerts")]
    [HasPermission(Permissions.Assets.AssetRead)]
    public async Task<IActionResult> GetComplianceAlerts([FromQuery] int daysAhead = 14, CancellationToken ct = default)
    {
        var summary = await _service.GetComplianceAlertsAsync(_executionContext.BranchId, daysAhead, ct);
        return Ok(new { success = true, data = summary });
    }

    [HttpGet("work-orders")]
    [HasPermission(Permissions.Assets.AssetRead)]
    public async Task<IActionResult> GetWorkOrders([FromQuery] string? status = null, CancellationToken ct = default)
    {
        var query = _db.WorkOrders.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(w => w.Status == status.Trim().ToUpperInvariant());
        var rows = await query.OrderByDescending(w => w.OpenedAtUtc).Take(50).ToListAsync(ct);
        return Ok(new { success = true, data = rows.Select(AssetManagementService.MapWorkOrder).ToList() });
    }

    [HttpPost("work-orders")]
    [HasPermission(Permissions.Assets.MaintenanceExecute)]
    public async Task<IActionResult> OpenWorkOrder([FromBody] OpenWorkOrderRequest dto, CancellationToken ct = default)
    {
        var res = await _service.OpenWorkOrderAsync(new OpenWorkOrderCommand(
            dto.AssetId, dto.WorkOrderType, dto.Priority, dto.Description, dto.AssignedEngineerName), ct);

        if (res.IsFailure) return NotFound(new { success = false, message = res.Error?.Message });
        return Ok(new { success = true, data = res.Value });
    }

    [HttpPost("work-orders/{id:guid}/complete")]
    [HasPermission(Permissions.Assets.MaintenanceExecute)]
    public async Task<IActionResult> CompleteWorkOrder(Guid id, [FromBody] CompleteWorkOrderRequest dto, CancellationToken ct = default)
    {
        var res = await _service.CompleteWorkOrderAsync(new CompleteWorkOrderCommand(
            id, dto.ResolutionNotes, dto.PartsCost, dto.LaborCost, _executionContext.UserId), ct);

        if (res.IsFailure)
            return res.Error?.Code == "already_completed"
                ? Conflict(new { success = false, code = res.Error.Code, message = res.Error.Message })
                : NotFound(new { success = false, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }
}

public sealed record RegisterAssetRequest(
    Guid? BranchId,
    [Required, MaxLength(40)] string AssetTag,
    [Required, MaxLength(200)] string Name,
    string Category = "MONITOR",
    [Required, MaxLength(120)] string Manufacturer = "",
    [Required, MaxLength(120)] string Model = "",
    [Required, MaxLength(120)] string SerialNumber = "",
    Guid? DepartmentId = null,
    [MaxLength(120)] string? LocationLabel = null,
    DateOnly PurchaseDate = default,
    [Range(0, 100000000)] decimal PurchaseCost = 0m,
    DateOnly? WarrantyExpiryDate = null,
    int CalibrationIntervalDays = 180,
    DateOnly? NextCalibrationDueDate = null,
    DateOnly? NextPmDueDate = null);

public sealed record OpenWorkOrderRequest(
    [Required] Guid AssetId,
    string WorkOrderType = "PREVENTIVE",
    string Priority = "MEDIUM",
    [Required, MaxLength(1000)] string Description = "",
    [MaxLength(150)] string? AssignedEngineerName = null);

public sealed record CompleteWorkOrderRequest(
    [Required, MaxLength(1000)] string ResolutionNotes,
    [Range(0, 10000000)] decimal PartsCost = 0m,
    [Range(0, 10000000)] decimal LaborCost = 0m);

using System.ComponentModel.DataAnnotations;
using HospitalErp.Modules.Finance.Contracts;
using HospitalErp.Modules.Finance.Module.Data;
using HospitalErp.Modules.Finance.Module.Domain;
using HospitalErp.Modules.Finance.Module.Services;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalErp.Modules.Finance.Module.Controllers;

[ApiController]
[Route("api/v1/finance")]
public sealed class FinanceV1Controller : ControllerBase
{
    private readonly FinanceModuleDbContext _db;
    private readonly FinanceGlService _gl;
    private readonly IBranchQueryApi _branchQueryApi;
    private readonly IExecutionContext _executionContext;

    public FinanceV1Controller(
        FinanceModuleDbContext db,
        FinanceGlService gl,
        IBranchQueryApi branchQueryApi,
        IExecutionContext executionContext)
    {
        _db = db;
        _gl = gl;
        _branchQueryApi = branchQueryApi;
        _executionContext = executionContext;
    }

    [HttpGet("accounts")]
    [HasPermission(Permissions.Finance.JournalRead)]
    public async Task<IActionResult> GetChartOfAccounts([FromQuery] string? accountType = null, CancellationToken ct = default)
    {
        var query = _db.Accounts.AsNoTracking()
            .Where(a => a.OrganizationId == _executionContext.OrganizationId && a.IsActive);

        if (!string.IsNullOrWhiteSpace(accountType))
            query = query.Where(a => a.AccountType == accountType.Trim().ToUpperInvariant());

        var rows = await query.OrderBy(a => a.AccountCode).ToListAsync(ct);
        return Ok(new { success = true, data = rows.Select(FinanceGlService.MapAccount).ToList() });
    }

    [HttpPost("accounts")]
    [HasPermission(Permissions.Finance.AccountManage)]
    public async Task<IActionResult> UpsertAccount([FromBody] UpsertGlAccountRequest dto, CancellationToken ct = default)
    {
        var code = dto.AccountCode.Trim().ToUpperInvariant();
        var acct = await _db.Accounts.FirstOrDefaultAsync(
            a => a.OrganizationId == _executionContext.OrganizationId && a.AccountCode == code, ct);

        var type = dto.AccountType.Trim().ToUpperInvariant();
        var normal = type is "ASSET" or "EXPENSE" ? "DEBIT" : "CREDIT";

        if (acct == null)
        {
            acct = new GlAccount
            {
                OrganizationId = _executionContext.OrganizationId,
                AccountCode = code,
                Name = dto.Name.Trim(),
                AccountType = type,
                NormalBalance = normal,
                IsActive = true
            };
            _db.Accounts.Add(acct);
        }
        else
        {
            acct.Name = dto.Name.Trim();
            acct.AccountType = type;
            acct.NormalBalance = normal;
            acct.IsActive = true;
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true, data = FinanceGlService.MapAccount(acct) });
    }

    [HttpGet("journals")]
    [HasPermission(Permissions.Finance.JournalRead)]
    public async Task<IActionResult> GetJournals(
        [FromQuery] string? sourceModule = null,
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.JournalEntries.AsNoTracking().Include(j => j.Lines).AsQueryable();
        if (!string.IsNullOrWhiteSpace(sourceModule)) query = query.Where(j => j.SourceModule == sourceModule.Trim().ToUpperInvariant());
        if (fromDate.HasValue) query = query.Where(j => j.EntryDate >= fromDate.Value);
        if (toDate.HasValue) query = query.Where(j => j.EntryDate <= toDate.Value);

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(j => j.EntryDate).ThenByDescending(j => j.PostedAtUtc)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return Ok(new
        {
            success = true,
            data = new PagedResult<JournalEntryDto>(rows.Select(FinanceGlService.MapEntry).ToList(), page, pageSize, total)
        });
    }

    [HttpPost("journals")]
    [HasPermission(Permissions.Finance.JournalPost)]
    public async Task<IActionResult> PostJournal([FromBody] PostJournalRequest dto, CancellationToken ct = default)
    {
        var idempKey = Request.Headers["Idempotency-Key"].FirstOrDefault() ?? dto.IdempotencyKey;
        if (string.IsNullOrWhiteSpace(idempKey))
            return BadRequest(new { success = false, code = "idempotency_required", message = "Idempotency-Key header is required." });

        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var res = await _gl.PostJournalEntryAsync(new PostJournalEntryCommand(
            _executionContext.OrganizationId, branchId, dto.EntryDate ?? DateOnly.FromDateTime(DateTime.UtcNow),
            dto.SourceModule, dto.SourceReferenceId, dto.Memo, idempKey, dto.Lines, _executionContext.UserId), ct);

        if (res.IsFailure)
            return res.Error?.Code is "unbalanced_journal" or "period_closed"
                ? Conflict(new { success = false, code = res.Error.Code, message = res.Error.Message })
                : BadRequest(new { success = false, code = res.Error?.Code, message = res.Error?.Message });

        return Ok(new { success = true, data = res.Value });
    }

    [HttpPost("periods/close")]
    [HasPermission(Permissions.Finance.PeriodClose)]
    public async Task<IActionResult> ClosePeriod([FromBody] CloseFiscalPeriodRequest dto, CancellationToken ct = default)
    {
        var res = await _gl.CloseFiscalPeriodAsync(_executionContext.OrganizationId, dto.Year, dto.Month, _executionContext.UserId, ct);
        if (res.IsFailure) return BadRequest(new { success = false, message = res.Error?.Message });
        return Ok(new { success = true, data = res.Value });
    }

    [HttpGet("reports/trial-balance")]
    [HasPermission(Permissions.Finance.ReportRead)]
    public async Task<IActionResult> GetTrialBalance([FromQuery] DateOnly? asOfDate = null, CancellationToken ct = default)
    {
        var target = asOfDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var tb = await _gl.GetTrialBalanceAsync(_executionContext.OrganizationId, _executionContext.BranchId, target, ct);
        return Ok(new { success = true, data = tb });
    }

    [HttpGet("reports/income-statement")]
    [HasPermission(Permissions.Finance.ReportRead)]
    public async Task<IActionResult> GetIncomeStatement(
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var from = fromDate ?? new DateOnly(today.Year, today.Month, 1);
        var to = toDate ?? today;
        var pnl = await _gl.GetIncomeStatementAsync(_executionContext.OrganizationId, _executionContext.BranchId, from, to, ct);
        return Ok(new { success = true, data = pnl });
    }
}

public sealed record UpsertGlAccountRequest(
    [Required, MaxLength(30)] string AccountCode,
    [Required, MaxLength(200)] string Name,
    [Required, MaxLength(20)] string AccountType);

public sealed record PostJournalRequest(
    Guid? BranchId,
    DateOnly? EntryDate,
    string SourceModule = "MANUAL",
    Guid? SourceReferenceId = null,
    [Required, MaxLength(500)] string Memo = "",
    string? IdempotencyKey = null,
    [Required, MinLength(2)] List<JournalLineInput> Lines = null!);

public sealed record CloseFiscalPeriodRequest([Range(2000, 2100)] int Year, [Range(1, 12)] int Month);

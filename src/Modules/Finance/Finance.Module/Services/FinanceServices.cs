using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Finance.Contracts;
using HospitalErp.Modules.Finance.Module.Data;
using HospitalErp.Modules.Finance.Module.Domain;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalErp.Modules.Finance.Module.Services;

public sealed class FinanceModuleSeeder : IFinanceModuleSeeder
{
    private readonly FinanceModuleDbContext _db;

    public FinanceModuleSeeder(FinanceModuleDbContext db) => _db = db;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var orgId = HttpExecutionContext.DefaultOrganizationId;
        var accounts = new (string Code, string Name, string Type, string Normal)[]
        {
            ("1000", "Cash & Bank Operating Account", "ASSET", "DEBIT"),
            ("1100", "Patient Accounts Receivable", "ASSET", "DEBIT"),
            ("1120", "Insurance & TPA Receivable", "ASSET", "DEBIT"),
            ("1200", "Pharmacy & Medical Supplies Inventory", "ASSET", "DEBIT"),
            ("1500", "Biomedical Equipment & Fixed Assets", "ASSET", "DEBIT"),
            ("2000", "Accounts Payable - Trade Vendors", "LIABILITY", "CREDIT"),
            ("2100", "Salaries & Payroll Payable", "LIABILITY", "CREDIT"),
            ("3000", "Hospital Equity & Retained Earnings", "EQUITY", "CREDIT"),
            ("4010", "OPD Consultation Revenue", "REVENUE", "CREDIT"),
            ("4020", "Laboratory & Diagnostics Revenue", "REVENUE", "CREDIT"),
            ("4030", "Pharmacy Sales Revenue", "REVENUE", "CREDIT"),
            ("4040", "Radiology Imaging Revenue", "REVENUE", "CREDIT"),
            ("4050", "Inpatient Bed & Ward Revenue", "REVENUE", "CREDIT"),
            ("5010", "Cost of Pharmaceuticals & Consumables", "EXPENSE", "DEBIT"),
            ("5100", "Staff Salaries & Wages Expense", "EXPENSE", "DEBIT"),
            ("5200", "Biomedical Maintenance & Operations Expense", "EXPENSE", "DEBIT")
        };

        foreach (var a in accounts)
        {
            var exists = await _db.Accounts.IgnoreQueryFilters()
                .AnyAsync(x => x.OrganizationId == orgId && x.AccountCode == a.Code, ct);
            if (!exists)
            {
                _db.Accounts.Add(new GlAccount
                {
                    OrganizationId = orgId,
                    AccountCode = a.Code,
                    Name = a.Name,
                    AccountType = a.Type,
                    NormalBalance = a.Normal,
                    IsActive = true
                });
            }
        }

        await _db.SaveChangesAsync(ct);
    }
}

public sealed class FinanceGlService : IFinanceGlApi
{
    private readonly FinanceModuleDbContext _db;

    public FinanceGlService(FinanceModuleDbContext db) => _db = db;

    public async Task<string> NextNumberAsync(Guid organizationId, string prefix, CancellationToken ct = default)
    {
        var year = DateTime.UtcNow.Year;
        var norm = prefix.Trim().ToUpperInvariant();
        var counter = await _db.SequenceCounters.FirstOrDefaultAsync(
            c => c.OrganizationId == organizationId && c.Prefix == norm && c.Year == year, ct);

        if (counter == null)
        {
            counter = new FinanceSequenceCounter { OrganizationId = organizationId, Prefix = norm, Year = year, LastValue = 1 };
            _db.SequenceCounters.Add(counter);
        }
        else
        {
            counter.LastValue += 1;
        }

        await _db.SaveChangesAsync(ct);
        return $"{norm}-{year}-{counter.LastValue:D6}";
    }

    public async Task<Result<JournalEntryDto>> PostJournalEntryAsync(PostJournalEntryCommand cmd, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cmd.IdempotencyKey))
            return Result.Failure<JournalEntryDto>("idempotency_required", "IdempotencyKey is required for GL journal entries.");
        if (cmd.Lines.Count < 2)
            return Result.Failure<JournalEntryDto>("validation_error", "Double-entry journal requires at least 2 lines.");

        var idempKey = cmd.IdempotencyKey.Trim();
        var existing = await _db.JournalEntries.AsNoTracking()
            .Include(j => j.Lines)
            .FirstOrDefaultAsync(j => j.IdempotencyKey == idempKey, ct);
        if (existing != null)
        {
            return Result.Success(MapEntry(existing));
        }

        // Reject posting into a closed fiscal period
        var closedPeriod = await _db.FiscalPeriods.AsNoTracking().AnyAsync(
            p => p.OrganizationId == cmd.OrganizationId &&
                 p.Year == cmd.EntryDate.Year &&
                 p.Month == cmd.EntryDate.Month &&
                 p.Status == "CLOSED", ct);
        if (closedPeriod)
        {
            return Result.Failure<JournalEntryDto>("period_closed", $"Fiscal period {cmd.EntryDate:yyyy-MM} is closed.");
        }

        decimal totalDebit = 0m;
        decimal totalCredit = 0m;
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in cmd.Lines)
        {
            if (line.Debit < 0m || line.Credit < 0m)
                return Result.Failure<JournalEntryDto>("validation_error", "Debit and Credit amounts cannot be negative.");
            if (line.Debit == 0m && line.Credit == 0m)
                return Result.Failure<JournalEntryDto>("validation_error", "Each journal line must have either a Debit or Credit amount.");
            if (line.Debit > 0m && line.Credit > 0m)
                return Result.Failure<JournalEntryDto>("validation_error", "A single journal line cannot have both Debit and Credit > 0.");

            totalDebit += decimal.Round(line.Debit, 2, MidpointRounding.AwayFromZero);
            totalCredit += decimal.Round(line.Credit, 2, MidpointRounding.AwayFromZero);
            codes.Add(line.AccountCode.Trim().ToUpperInvariant());
        }

        if (totalDebit <= 0m || totalDebit != totalCredit)
        {
            return Result.Failure<JournalEntryDto>(
                "unbalanced_journal",
                $"Double-entry violation: Total Debit ({totalDebit:0.00}) must equal Total Credit ({totalCredit:0.00}).");
        }

        var accounts = await _db.Accounts.AsNoTracking()
            .Where(a => a.OrganizationId == cmd.OrganizationId && codes.Contains(a.AccountCode) && a.IsActive)
            .ToDictionaryAsync(a => a.AccountCode, StringComparer.OrdinalIgnoreCase, ct);

        foreach (var code in codes)
        {
            if (!accounts.ContainsKey(code))
                return Result.Failure<JournalEntryDto>("invalid_account", $"GL Account '{code}' does not exist or is inactive.");
        }

        var entryNumber = await NextNumberAsync(cmd.OrganizationId, "JE", ct);
        var entry = new JournalEntry
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            EntryNumber = entryNumber,
            EntryDate = cmd.EntryDate,
            SourceModule = string.IsNullOrWhiteSpace(cmd.SourceModule) ? "MANUAL" : cmd.SourceModule.Trim().ToUpperInvariant(),
            SourceReferenceId = cmd.SourceReferenceId,
            Memo = cmd.Memo.Trim(),
            TotalDebit = totalDebit,
            TotalCredit = totalCredit,
            Status = "POSTED",
            IdempotencyKey = idempKey,
            PostedByUserId = cmd.PostedByUserId,
            PostedAtUtc = DateTime.UtcNow
        };

        foreach (var line in cmd.Lines)
        {
            var acct = accounts[line.AccountCode.Trim().ToUpperInvariant()];
            entry.Lines.Add(new JournalLine
            {
                JournalEntryId = entry.Id,
                GlAccountId = acct.Id,
                AccountCode = acct.AccountCode,
                AccountName = acct.Name,
                Debit = decimal.Round(line.Debit, 2, MidpointRounding.AwayFromZero),
                Credit = decimal.Round(line.Credit, 2, MidpointRounding.AwayFromZero),
                Description = line.Description?.Trim(),
                DepartmentId = line.DepartmentId
            });
        }

        entry.MarkPosted();
        _db.JournalEntries.Add(entry);
        await _db.SaveChangesAsync(ct);

        return Result.Success(MapEntry(entry));
    }

    public async Task<Result<FiscalPeriodDto>> CloseFiscalPeriodAsync(Guid orgId, int year, int month, Guid? actorUserId, CancellationToken ct = default)
    {
        if (month is < 1 or > 12)
            return Result.Failure<FiscalPeriodDto>("validation_error", "Month must be between 1 and 12.");

        var period = await _db.FiscalPeriods.FirstOrDefaultAsync(p => p.OrganizationId == orgId && p.Year == year && p.Month == month, ct);
        if (period == null)
        {
            period = new FiscalPeriod
            {
                OrganizationId = orgId,
                Year = year,
                Month = month,
                Status = "CLOSED",
                ClosedByUserId = actorUserId,
                ClosedAtUtc = DateTime.UtcNow
            };
            _db.FiscalPeriods.Add(period);
        }
        else
        {
            period.Status = "CLOSED";
            period.ClosedByUserId = actorUserId;
            period.ClosedAtUtc = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
        return Result.Success(new FiscalPeriodDto(period.Id, period.Year, period.Month, period.Status, period.ClosedAtUtc));
    }

    public async Task<TrialBalanceDto> GetTrialBalanceAsync(Guid orgId, Guid? branchId, DateOnly asOfDate, CancellationToken ct = default)
    {
        var accounts = await _db.Accounts.AsNoTracking()
            .Where(a => a.OrganizationId == orgId && a.IsActive)
            .OrderBy(a => a.AccountCode)
            .ToDictionaryAsync(a => a.AccountCode, StringComparer.OrdinalIgnoreCase, ct);

        var entryQuery = _db.JournalEntries.AsNoTracking()
            .Include(j => j.Lines)
            .Where(j => j.OrganizationId == orgId && j.Status == "POSTED" && j.EntryDate <= asOfDate);
        if (branchId.HasValue) entryQuery = entryQuery.Where(j => j.BranchId == branchId.Value);

        var entries = await entryQuery.ToListAsync(ct);
        var sums = entries.SelectMany(e => e.Lines)
            .GroupBy(l => l.AccountCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (Debit: g.Sum(x => x.Debit), Credit: g.Sum(x => x.Credit)), StringComparer.OrdinalIgnoreCase);

        var rows = new List<TrialBalanceRowDto>();
        foreach (var acct in accounts.Values)
        {
            if (!sums.TryGetValue(acct.AccountCode, out var s)) continue;
            var net = acct.NormalBalance == "DEBIT" ? s.Debit - s.Credit : s.Credit - s.Debit;
            rows.Add(new TrialBalanceRowDto(acct.AccountCode, acct.Name, acct.AccountType, s.Debit, s.Credit, net));
        }

        var grandDebit = rows.Sum(r => r.TotalDebit);
        var grandCredit = rows.Sum(r => r.TotalCredit);
        return new TrialBalanceDto(asOfDate, grandDebit, grandCredit, grandDebit == grandCredit, rows);
    }

    public async Task<IncomeStatementDto> GetIncomeStatementAsync(Guid orgId, Guid? branchId, DateOnly fromDate, DateOnly toDate, CancellationToken ct = default)
    {
        var accounts = await _db.Accounts.AsNoTracking()
            .Where(a => a.OrganizationId == orgId && (a.AccountType == "REVENUE" || a.AccountType == "EXPENSE"))
            .OrderBy(a => a.AccountCode)
            .ToDictionaryAsync(a => a.AccountCode, StringComparer.OrdinalIgnoreCase, ct);

        var entryQuery = _db.JournalEntries.AsNoTracking()
            .Include(j => j.Lines)
            .Where(j => j.OrganizationId == orgId && j.Status == "POSTED" && j.EntryDate >= fromDate && j.EntryDate <= toDate);
        if (branchId.HasValue) entryQuery = entryQuery.Where(j => j.BranchId == branchId.Value);

        var entries = await entryQuery.ToListAsync(ct);
        var sums = entries.SelectMany(e => e.Lines)
            .GroupBy(l => l.AccountCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (Debit: g.Sum(x => x.Debit), Credit: g.Sum(x => x.Credit)), StringComparer.OrdinalIgnoreCase);

        var revRows = new List<TrialBalanceRowDto>();
        var expRows = new List<TrialBalanceRowDto>();

        foreach (var acct in accounts.Values)
        {
            if (!sums.TryGetValue(acct.AccountCode, out var s)) continue;
            if (acct.AccountType == "REVENUE")
            {
                revRows.Add(new TrialBalanceRowDto(acct.AccountCode, acct.Name, acct.AccountType, s.Debit, s.Credit, s.Credit - s.Debit));
            }
            else
            {
                expRows.Add(new TrialBalanceRowDto(acct.AccountCode, acct.Name, acct.AccountType, s.Debit, s.Credit, s.Debit - s.Credit));
            }
        }

        var totalRev = revRows.Sum(r => r.NetBalance);
        var totalExp = expRows.Sum(r => r.NetBalance);
        return new IncomeStatementDto(fromDate, toDate, totalRev, totalExp, totalRev - totalExp, revRows, expRows);
    }

    public static GlAccountDto MapAccount(GlAccount a) => new(
        a.Id, a.OrganizationId, a.AccountCode, a.Name, a.AccountType, a.NormalBalance, a.IsActive);

    public static JournalEntryDto MapEntry(JournalEntry j) => new(
        j.Id, j.EntryNumber, j.BranchId, j.EntryDate, j.SourceModule, j.SourceReferenceId,
        j.Memo, j.TotalDebit, j.TotalCredit, j.Status, j.PostedAtUtc,
        j.Lines.Select(l => new JournalLineDto(
            l.Id, l.AccountCode, l.AccountName, l.Debit, l.Credit, l.Description, l.DepartmentId)).ToList());
}

public static class FinanceModuleRegistration
{
    public static IServiceCollection AddFinanceModule(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<FinanceModuleDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", FinanceModuleDbContext.Schema));
            options.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });

        services.AddScoped<IFinanceModuleSeeder, FinanceModuleSeeder>();
        services.AddScoped<FinanceGlService>();
        services.AddScoped<IFinanceGlApi>(sp => sp.GetRequiredService<FinanceGlService>());
        services.AddScoped<HospitalErp.SharedKernel.Domain.IOutboxEventHandler, FinanceInvoicePaidOutboxHandler>();
        return services;
    }
}

using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Finance.Contracts;
using HospitalErp.Modules.Hr.Contracts;
using HospitalErp.Modules.Hr.Module.Data;
using HospitalErp.Modules.Hr.Module.Domain;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalErp.Modules.Hr.Module.Services;

public sealed class HrModuleSeeder : IHrModuleSeeder
{
    private readonly HrModuleDbContext _db;

    public HrModuleSeeder(HrModuleDbContext db) => _db = db;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var orgId = HttpExecutionContext.DefaultOrganizationId;
        var shifts = new (string Code, string Name, TimeOnly Start, TimeOnly End, decimal NightDiff)[]
        {
            ("SHIFT-DAY", "Day Shift (07:00 - 15:00)", new TimeOnly(7, 0), new TimeOnly(15, 0), 0m),
            ("SHIFT-EVE", "Evening Shift (15:00 - 23:00)", new TimeOnly(15, 0), new TimeOnly(23, 0), 5m),
            ("SHIFT-NIGHT", "Night Duty Shift (23:00 - 07:00)", new TimeOnly(23, 0), new TimeOnly(7, 0), 15m)
        };

        foreach (var s in shifts)
        {
            var exists = await _db.ShiftTemplates.IgnoreQueryFilters()
                .AnyAsync(x => x.OrganizationId == orgId && x.Code == s.Code, ct);
            if (!exists)
            {
                _db.ShiftTemplates.Add(new ShiftTemplate
                {
                    OrganizationId = orgId,
                    Code = s.Code,
                    Name = s.Name,
                    StartTime = s.Start,
                    EndTime = s.End,
                    NightDifferentialPct = s.NightDiff,
                    IsActive = true
                });
            }
        }

        await _db.SaveChangesAsync(ct);
    }
}

public sealed class HrWorkflowService
{
    private readonly HrModuleDbContext _db;
    private readonly IFinanceGlApi _financeGlApi;

    public HrWorkflowService(HrModuleDbContext db, IFinanceGlApi financeGlApi)
    {
        _db = db;
        _financeGlApi = financeGlApi;
    }

    public async Task<Result<StaffRosterAssignmentDto>> AssignShiftAsync(
        Guid orgId, Guid branchId, Guid staffUserId, Guid departmentId, Guid shiftTemplateId,
        DateOnly shiftDate, string? notes, CancellationToken ct = default)
    {
        var shift = await _db.ShiftTemplates.AsNoTracking().FirstOrDefaultAsync(s => s.Id == shiftTemplateId && s.IsActive, ct);
        if (shift == null) return Result.Failure<StaffRosterAssignmentDto>("shift_not_found", "Shift template not found.");

        var onLeave = await _db.LeaveRequests.AsNoTracking().AnyAsync(
            l => l.BranchId == branchId && l.StaffUserId == staffUserId && l.Status == "APPROVED" &&
                 l.FromDate <= shiftDate && l.ToDate >= shiftDate, ct);
        if (onLeave)
            return Result.Failure<StaffRosterAssignmentDto>("staff_on_leave", "Staff member has approved leave on this date.");

        var conflict = await _db.RosterAssignments.AsNoTracking().AnyAsync(
            r => r.BranchId == branchId && r.StaffUserId == staffUserId && r.ShiftDate == shiftDate &&
                 r.ShiftTemplateId == shiftTemplateId && r.Status != "SWAPPED", ct);
        if (conflict)
            return Result.Failure<StaffRosterAssignmentDto>("shift_conflict", "Staff member is already rostered for this shift on this date.");

        var assignment = new StaffRosterAssignment
        {
            OrganizationId = orgId,
            BranchId = branchId,
            StaffUserId = staffUserId,
            DepartmentId = departmentId,
            ShiftTemplateId = shiftTemplateId,
            ShiftDate = shiftDate,
            Status = "SCHEDULED",
            Notes = notes?.Trim()
        };
        _db.RosterAssignments.Add(assignment);
        await _db.SaveChangesAsync(ct);

        return Result.Success(new StaffRosterAssignmentDto(
            assignment.Id, assignment.BranchId, assignment.StaffUserId, assignment.DepartmentId,
            assignment.ShiftTemplateId, shift.Code, assignment.ShiftDate, assignment.Status, assignment.Notes));
    }

    public async Task<Result<StaffLeaveRequestDto>> RequestLeaveAsync(
        Guid orgId, Guid branchId, Guid staffUserId, string leaveType, DateOnly fromDate, DateOnly toDate, string? reason, CancellationToken ct = default)
    {
        if (toDate < fromDate)
            return Result.Failure<StaffLeaveRequestDto>("validation_error", "ToDate cannot be before FromDate.");

        var req = new StaffLeaveRequest
        {
            OrganizationId = orgId,
            BranchId = branchId,
            StaffUserId = staffUserId,
            LeaveType = string.IsNullOrWhiteSpace(leaveType) ? "ANNUAL" : leaveType.Trim().ToUpperInvariant(),
            FromDate = fromDate,
            ToDate = toDate,
            Status = "PENDING",
            Reason = reason?.Trim()
        };
        _db.LeaveRequests.Add(req);
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapLeave(req));
    }

    public async Task<Result<StaffLeaveRequestDto>> DecideLeaveAsync(Guid leaveId, bool approve, Guid actorUserId, CancellationToken ct = default)
    {
        var req = await _db.LeaveRequests.FirstOrDefaultAsync(l => l.Id == leaveId, ct);
        if (req == null) return Result.Failure<StaffLeaveRequestDto>("not_found", "Leave request not found.");
        if (req.Status != "PENDING")
            return Result.Failure<StaffLeaveRequestDto>("invalid_status", $"Leave request is already '{req.Status}'.");

        req.Status = approve ? "APPROVED" : "REJECTED";
        req.DecidedByUserId = actorUserId;
        req.DecidedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapLeave(req));
    }

    public async Task<Result<PayrollRunDto>> GeneratePayrollRunAsync(
        Guid orgId, Guid branchId, int year, int month, CancellationToken ct = default)
    {
        if (month is < 1 or > 12) return Result.Failure<PayrollRunDto>("validation_error", "Month must be 1..12.");

        var existing = await _db.PayrollRuns.AsNoTracking().AnyAsync(r => r.BranchId == branchId && r.Year == year && r.Month == month, ct);
        if (existing) return Result.Failure<PayrollRunDto>("duplicate_payroll", $"Payroll run for {year}-{month:D2} already exists on this branch.");

        var profiles = await _db.CompensationProfiles.AsNoTracking()
            .Where(p => p.BranchId == branchId && p.IsActive).ToListAsync(ct);
        if (profiles.Count == 0)
            return Result.Failure<PayrollRunDto>("no_staff", "No active staff compensation profiles found for this branch.");

        var monthStart = new DateOnly(year, month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var daysInMonth = DateTime.DaysInMonth(year, month);

        var shifts = await _db.RosterAssignments.AsNoTracking()
            .Include(r => r.ShiftTemplate)
            .Where(r => r.BranchId == branchId && r.ShiftDate >= monthStart && r.ShiftDate <= monthEnd && r.Status != "ABSENT")
            .ToListAsync(ct);

        var unpaidLeaves = await _db.LeaveRequests.AsNoTracking()
            .Where(l => l.BranchId == branchId && l.Status == "APPROVED" && l.LeaveType == "UNPAID" &&
                        l.FromDate <= monthEnd && l.ToDate >= monthStart)
            .ToListAsync(ct);

        var runNumber = $"PAY-{year}{month:D2}-{branchId.ToString("N")[..6].ToUpperInvariant()}";
        var run = new PayrollRun
        {
            OrganizationId = orgId,
            BranchId = branchId,
            RunNumber = runNumber,
            Year = year,
            Month = month,
            Status = "DRAFT"
        };

        foreach (var prof in profiles)
        {
            var dailyBase = prof.BaseMonthlySalary / 30m;

            // Compute night/evening shift differential bonus
            var staffShifts = shifts.Where(s => s.StaffUserId == prof.StaffUserId && s.ShiftTemplate.NightDifferentialPct > 0m).ToList();
            decimal diffBonus = staffShifts.Sum(s =>
                decimal.Round(dailyBase * (s.ShiftTemplate.NightDifferentialPct / 100m), 2, MidpointRounding.AwayFromZero));

            // Compute unpaid leave days overlapping this month
            int unpaidDays = 0;
            foreach (var leave in unpaidLeaves.Where(l => l.StaffUserId == prof.StaffUserId))
            {
                var start = leave.FromDate < monthStart ? monthStart : leave.FromDate;
                var end = leave.ToDate > monthEnd ? monthEnd : leave.ToDate;
                if (end >= start) unpaidDays += (end.DayNumber - start.DayNumber) + 1;
            }
            unpaidDays = Math.Min(unpaidDays, daysInMonth);
            var unpaidDeduction = decimal.Round(dailyBase * unpaidDays, 2, MidpointRounding.AwayFromZero);

            var allowances = prof.HousingAllowance + prof.MedicalAllowance;
            var gross = Math.Max(0m, prof.BaseMonthlySalary + allowances + diffBonus);
            var taxable = Math.Max(0m, gross - unpaidDeduction);
            var tax = decimal.Round(taxable * (prof.TaxRatePct / 100m), 2, MidpointRounding.AwayFromZero);
            var net = Math.Max(0m, gross - unpaidDeduction - tax);

            run.Payslips.Add(new Payslip
            {
                PayrollRunId = run.Id,
                StaffUserId = prof.StaffUserId,
                EmployeeCode = prof.EmployeeCode,
                EmployeeName = prof.EmployeeName,
                BaseSalary = prof.BaseMonthlySalary,
                Allowances = allowances,
                ShiftDifferentialBonus = diffBonus,
                GrossPay = gross,
                TaxDeduction = tax,
                UnpaidLeaveDeduction = unpaidDeduction,
                NetPay = net
            });
        }

        run.TotalGross = run.Payslips.Sum(p => p.GrossPay);
        run.TotalDeductions = run.Payslips.Sum(p => p.TaxDeduction + p.UnpaidLeaveDeduction);
        run.TotalNet = run.Payslips.Sum(p => p.NetPay);

        _db.PayrollRuns.Add(run);
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapPayrollRun(run));
    }

    public async Task<Result<PayrollRunDto>> ApprovePayrollRunAsync(Guid payrollRunId, Guid approverUserId, CancellationToken ct = default)
    {
        var run = await _db.PayrollRuns.Include(r => r.Payslips).FirstOrDefaultAsync(r => r.Id == payrollRunId, ct);
        if (run == null) return Result.Failure<PayrollRunDto>("not_found", "Payroll run not found.");
        if (run.Status != "DRAFT")
            return Result.Failure<PayrollRunDto>("already_approved", $"Payroll run is already '{run.Status}'.");

        run.MarkApproved(approverUserId);

        // Post Payroll GL entry: DR 5100 Salaries Expense / CR 2100 Payroll Payable (+ CR 2000 Tax/Deductions)
        if (run.TotalGross > 0m)
        {
            var lines = new List<JournalLineInput>
            {
                new("5100", run.TotalGross, 0m, $"Staff Salaries {run.Year}-{run.Month:D2}"),
                new("2100", 0m, run.TotalNet, $"Net Payroll Payable {run.RunNumber}")
            };
            if (run.TotalDeductions > 0m)
            {
                lines.Add(new("2000", 0m, run.TotalDeductions, $"Payroll Tax & Leave Deductions {run.RunNumber}"));
            }

            var glRes = await _financeGlApi.PostJournalEntryAsync(new PostJournalEntryCommand(
                OrganizationId: run.OrganizationId,
                BranchId: run.BranchId,
                EntryDate: DateOnly.FromDateTime(DateTime.UtcNow),
                SourceModule: "HR",
                SourceReferenceId: run.Id,
                Memo: $"Approved Monthly Payroll {run.RunNumber} ({run.Year}-{run.Month:D2})",
                IdempotencyKey: $"PAYROLL-GL-{run.Id:N}",
                Lines: lines,
                PostedByUserId: approverUserId), ct);

            if (glRes.IsSuccess) run.GlJournalEntryId = glRes.Value!.Id;
        }

        await _db.SaveChangesAsync(ct);
        return Result.Success(MapPayrollRun(run));
    }

    public static ShiftTemplateDto MapShift(ShiftTemplate s) => new(
        s.Id, s.OrganizationId, s.Code, s.Name, s.StartTime, s.EndTime, s.NightDifferentialPct, s.IsActive);

    public static StaffRosterAssignmentDto MapRoster(StaffRosterAssignment r) => new(
        r.Id, r.BranchId, r.StaffUserId, r.DepartmentId, r.ShiftTemplateId,
        r.ShiftTemplate?.Code ?? "-", r.ShiftDate, r.Status, r.Notes);

    public static StaffLeaveRequestDto MapLeave(StaffLeaveRequest l) => new(
        l.Id, l.BranchId, l.StaffUserId, l.LeaveType, l.FromDate, l.ToDate,
        l.Status, l.Reason, l.DecidedByUserId, l.DecidedAtUtc);

    public static StaffCompensationProfileDto MapProfile(StaffCompensationProfile p) => new(
        p.Id, p.BranchId, p.StaffUserId, p.EmployeeCode, p.EmployeeName, p.DepartmentId,
        p.BaseMonthlySalary, p.HousingAllowance, p.MedicalAllowance, p.TaxRatePct, p.IsActive);

    public static PayrollRunDto MapPayrollRun(PayrollRun r) => new(
        r.Id, r.RunNumber, r.BranchId, r.Year, r.Month, r.Status, r.TotalGross,
        r.TotalDeductions, r.TotalNet, r.GlJournalEntryId, r.CreatedAtUtc, r.ApprovedAtUtc,
        r.Payslips.Select(p => new PayslipDto(
            p.Id, p.StaffUserId, p.EmployeeCode, p.EmployeeName, p.BaseSalary, p.Allowances,
            p.ShiftDifferentialBonus, p.GrossPay, p.TaxDeduction, p.UnpaidLeaveDeduction, p.NetPay)).ToList());
}

public static class HrModuleRegistration
{
    public static IServiceCollection AddHrModule(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<HrModuleDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", HrModuleDbContext.Schema));
            options.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });

        services.AddScoped<IHrModuleSeeder, HrModuleSeeder>();
        services.AddScoped<HrWorkflowService>();
        return services;
    }
}

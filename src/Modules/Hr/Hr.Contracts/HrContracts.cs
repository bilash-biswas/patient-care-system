using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Hr.Contracts;

public interface IHrModuleSeeder
{
    Task SeedAsync(CancellationToken ct = default);
}

public sealed record ShiftTemplateDto(
    Guid Id,
    Guid OrganizationId,
    string Code,
    string Name,
    TimeOnly StartTime,
    TimeOnly EndTime,
    decimal NightDifferentialPct,
    bool IsActive);

public sealed record StaffRosterAssignmentDto(
    Guid Id,
    Guid BranchId,
    Guid StaffUserId,
    Guid DepartmentId,
    Guid ShiftTemplateId,
    string ShiftCode,
    DateOnly ShiftDate,
    string Status,
    string? Notes);

public sealed record StaffLeaveRequestDto(
    Guid Id,
    Guid BranchId,
    Guid StaffUserId,
    string LeaveType,
    DateOnly FromDate,
    DateOnly ToDate,
    string Status,
    string? Reason,
    Guid? DecidedByUserId,
    DateTime? DecidedAtUtc);

public sealed record StaffCompensationProfileDto(
    Guid Id,
    Guid BranchId,
    Guid StaffUserId,
    string EmployeeCode,
    string EmployeeName,
    Guid? DepartmentId,
    decimal BaseMonthlySalary,
    decimal HousingAllowance,
    decimal MedicalAllowance,
    decimal TaxRatePct,
    bool IsActive);

public sealed record PayslipDto(
    Guid Id,
    Guid StaffUserId,
    string EmployeeCode,
    string EmployeeName,
    decimal BaseSalary,
    decimal Allowances,
    decimal ShiftDifferentialBonus,
    decimal GrossPay,
    decimal TaxDeduction,
    decimal UnpaidLeaveDeduction,
    decimal NetPay);

public sealed record PayrollRunDto(
    Guid Id,
    string RunNumber,
    Guid BranchId,
    int Year,
    int Month,
    string Status,
    decimal TotalGross,
    decimal TotalDeductions,
    decimal TotalNet,
    Guid? GlJournalEntryId,
    DateTime CreatedAtUtc,
    DateTime? ApprovedAtUtc,
    IReadOnlyList<PayslipDto> Payslips);

public sealed record PayrollRunApprovedDomainEvent(
    Guid PayrollRunId,
    Guid BranchId,
    string RunNumber,
    int Year,
    int Month,
    decimal TotalGross,
    decimal TotalNet) : DomainEventBase;

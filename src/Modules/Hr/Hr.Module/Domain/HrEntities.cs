using HospitalErp.Modules.Hr.Contracts;
using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Hr.Module.Domain;

public sealed class ShiftTemplate : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public decimal NightDifferentialPct { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class StaffRosterAssignment : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid StaffUserId { get; set; }
    public Guid DepartmentId { get; set; }
    public Guid ShiftTemplateId { get; set; }
    public DateOnly ShiftDate { get; set; }
    public string Status { get; set; } = "SCHEDULED"; // SCHEDULED, COMPLETED, ABSENT, SWAPPED
    public string? Notes { get; set; }

    public ShiftTemplate ShiftTemplate { get; set; } = null!;
}

public sealed class StaffLeaveRequest : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid StaffUserId { get; set; }
    public string LeaveType { get; set; } = "ANNUAL"; // ANNUAL, SICK, EMERGENCY, MATERNITY, UNPAID
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public string Status { get; set; } = "PENDING"; // PENDING, APPROVED, REJECTED
    public string? Reason { get; set; }
    public Guid? DecidedByUserId { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
}

public sealed class StaffCompensationProfile : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid StaffUserId { get; set; }
    public string EmployeeCode { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public Guid? DepartmentId { get; set; }
    public decimal BaseMonthlySalary { get; set; }
    public decimal HousingAllowance { get; set; }
    public decimal MedicalAllowance { get; set; }
    public decimal TaxRatePct { get; set; } = 10m;
    public bool IsActive { get; set; } = true;
}

public sealed class PayrollRun : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string RunNumber { get; set; } = string.Empty;
    public int Year { get; set; }
    public int Month { get; set; }
    public string Status { get; set; } = "DRAFT"; // DRAFT, APPROVED, PAID
    public decimal TotalGross { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal TotalNet { get; set; }
    public Guid? GlJournalEntryId { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }

    public ICollection<Payslip> Payslips { get; set; } = new List<Payslip>();

    public void MarkApproved(Guid approverUserId)
    {
        Status = "APPROVED";
        ApprovedByUserId = approverUserId;
        ApprovedAtUtc = DateTime.UtcNow;
        RaiseDomainEvent(new PayrollRunApprovedDomainEvent(Id, BranchId, RunNumber, Year, Month, TotalGross, TotalNet));
    }
}

public sealed class Payslip : Entity
{
    public Guid PayrollRunId { get; set; }
    public Guid StaffUserId { get; set; }
    public string EmployeeCode { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public decimal BaseSalary { get; set; }
    public decimal Allowances { get; set; }
    public decimal ShiftDifferentialBonus { get; set; }
    public decimal GrossPay { get; set; }
    public decimal TaxDeduction { get; set; }
    public decimal UnpaidLeaveDeduction { get; set; }
    public decimal NetPay { get; set; }

    public PayrollRun PayrollRun { get; set; } = null!;
}

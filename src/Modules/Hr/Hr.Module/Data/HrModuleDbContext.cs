using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Hr.Module.Domain;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HospitalErp.Modules.Hr.Module.Data;

public sealed class HrModuleDbContext : ModuleDbContextBase
{
    public const string Schema = "hr";
    protected override string SchemaName => Schema;

    public HrModuleDbContext(
        DbContextOptions<HrModuleDbContext> options,
        IExecutionContext? executionContext = null)
        : base(options, executionContext)
    {
    }

    public DbSet<ShiftTemplate> ShiftTemplates => Set<ShiftTemplate>();
    public DbSet<StaffRosterAssignment> RosterAssignments => Set<StaffRosterAssignment>();
    public DbSet<StaffLeaveRequest> LeaveRequests => Set<StaffLeaveRequest>();
    public DbSet<StaffCompensationProfile> CompensationProfiles => Set<StaffCompensationProfile>();
    public DbSet<PayrollRun> PayrollRuns => Set<PayrollRun>();
    public DbSet<Payslip> Payslips => Set<Payslip>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ShiftTemplate>(entity =>
        {
            entity.ToTable("shift_templates");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Code).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(120).IsRequired();
            entity.Property(e => e.NightDifferentialPct).HasPrecision(5, 2);
            entity.HasIndex(e => new { e.OrganizationId, e.Code }).IsUnique();
        });

        modelBuilder.Entity<StaffRosterAssignment>(entity =>
        {
            entity.ToTable("staff_roster_assignments");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(300);
            entity.HasIndex(e => new { e.BranchId, e.StaffUserId, e.ShiftDate, e.ShiftTemplateId }).IsUnique();
            entity.HasOne(e => e.ShiftTemplate)
                .WithMany()
                .HasForeignKey(e => e.ShiftTemplateId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StaffLeaveRequest>(entity =>
        {
            entity.ToTable("staff_leave_requests");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.LeaveType).HasMaxLength(25).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Reason).HasMaxLength(500);
            entity.HasIndex(e => new { e.BranchId, e.StaffUserId, e.FromDate, e.ToDate });
        });

        modelBuilder.Entity<StaffCompensationProfile>(entity =>
        {
            entity.ToTable("staff_compensation_profiles");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.EmployeeCode).HasMaxLength(40).IsRequired();
            entity.Property(e => e.EmployeeName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.BaseMonthlySalary).HasPrecision(18, 2);
            entity.Property(e => e.HousingAllowance).HasPrecision(18, 2);
            entity.Property(e => e.MedicalAllowance).HasPrecision(18, 2);
            entity.Property(e => e.TaxRatePct).HasPrecision(5, 2);
            entity.HasIndex(e => new { e.BranchId, e.StaffUserId }).IsUnique();
        });

        modelBuilder.Entity<PayrollRun>(entity =>
        {
            entity.ToTable("payroll_runs");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.RunNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.TotalGross).HasPrecision(18, 2);
            entity.Property(e => e.TotalDeductions).HasPrecision(18, 2);
            entity.Property(e => e.TotalNet).HasPrecision(18, 2);
            entity.HasIndex(e => e.RunNumber).IsUnique();
            entity.HasIndex(e => new { e.BranchId, e.Year, e.Month }).IsUnique();
        });

        modelBuilder.Entity<Payslip>(entity =>
        {
            entity.ToTable("payslips");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.EmployeeCode).HasMaxLength(40).IsRequired();
            entity.Property(e => e.EmployeeName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.BaseSalary).HasPrecision(18, 2);
            entity.Property(e => e.Allowances).HasPrecision(18, 2);
            entity.Property(e => e.ShiftDifferentialBonus).HasPrecision(18, 2);
            entity.Property(e => e.GrossPay).HasPrecision(18, 2);
            entity.Property(e => e.TaxDeduction).HasPrecision(18, 2);
            entity.Property(e => e.UnpaidLeaveDeduction).HasPrecision(18, 2);
            entity.Property(e => e.NetPay).HasPrecision(18, 2);
            entity.HasOne(e => e.PayrollRun)
                .WithMany(r => r.Payslips)
                .HasForeignKey(e => e.PayrollRunId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}

public sealed class HrModuleDbContextFactory : IDesignTimeDbContextFactory<HrModuleDbContext>
{
    public HrModuleDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<HrModuleDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=PatientManagementDb;Username=postgres;Password=postgres;Port=5432;";
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", HrModuleDbContext.Schema));
        return new HrModuleDbContext(optionsBuilder.Options);
    }
}

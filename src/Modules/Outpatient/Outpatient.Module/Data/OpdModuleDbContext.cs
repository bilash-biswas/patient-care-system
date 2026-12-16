using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Outpatient.Module.Domain;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HospitalErp.Modules.Outpatient.Module.Data;

public sealed class OpdModuleDbContext : ModuleDbContextBase
{
    public const string Schema = "opd";
    protected override string SchemaName => Schema;

    public OpdModuleDbContext(
        DbContextOptions<OpdModuleDbContext> options,
        IExecutionContext? executionContext = null)
        : base(options, executionContext)
    {
    }

    public DbSet<DoctorSchedule> DoctorSchedules => Set<DoctorSchedule>();
    public DbSet<DoctorLeave> DoctorLeaves => Set<DoctorLeave>();
    public DbSet<OpdAppointment> Appointments => Set<OpdAppointment>();
    public DbSet<OpdQueueToken> QueueTokens => Set<OpdQueueToken>();
    public DbSet<OpdQueueCounter> QueueCounters => Set<OpdQueueCounter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<DoctorSchedule>(entity =>
        {
            entity.ToTable("doctor_schedules");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.BranchId, e.DoctorStaffId, e.DayOfWeek });
        });

        modelBuilder.Entity<DoctorLeave>(entity =>
        {
            entity.ToTable("doctor_leaves");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Reason).HasMaxLength(300);
            entity.HasIndex(e => new { e.BranchId, e.DoctorStaffId, e.FromDate, e.ToDate });
        });

        modelBuilder.Entity<OpdAppointment>(entity =>
        {
            entity.ToTable("appointments");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.VisitType).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(25).IsRequired();
            entity.Property(e => e.ChiefComplaint).HasMaxLength(500);
            entity.HasIndex(e => new { e.BranchId, e.DoctorStaffId, e.AppointmentDate, e.StartTime });
            entity.HasIndex(e => new { e.BranchId, e.PatientId, e.AppointmentDate });
            entity.HasIndex(e => new { e.BranchId, e.Status });
        });

        modelBuilder.Entity<OpdQueueToken>(entity =>
        {
            entity.ToTable("queue_tokens");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.TokenNumber).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.RoomLabel).HasMaxLength(50);
            entity.HasIndex(e => new { e.BranchId, e.DepartmentId, e.QueueDate, e.TokenNumber }).IsUnique();
            entity.HasIndex(e => new { e.BranchId, e.DepartmentId, e.QueueDate, e.Status, e.Priority });
        });

        modelBuilder.Entity<OpdQueueCounter>(entity =>
        {
            entity.ToTable("queue_counters");
            entity.HasKey(e => new { e.BranchId, e.DepartmentId, e.QueueDate });
        });
    }
}

public sealed class OpdModuleDbContextFactory : IDesignTimeDbContextFactory<OpdModuleDbContext>
{
    public OpdModuleDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<OpdModuleDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=PatientManagementDb;Username=postgres;Password=postgres;Port=5432;";
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", OpdModuleDbContext.Schema));
        return new OpdModuleDbContext(optionsBuilder.Options);
    }
}

using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Emergency.Module.Domain;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HospitalErp.Modules.Emergency.Module.Data;

public sealed class ErModuleDbContext : ModuleDbContextBase
{
    public const string Schema = "er";
    protected override string SchemaName => Schema;

    public ErModuleDbContext(
        DbContextOptions<ErModuleDbContext> options,
        IExecutionContext? executionContext = null)
        : base(options, executionContext)
    {
    }

    public DbSet<ErVisit> ErVisits => Set<ErVisit>();
    public DbSet<ErTriageAssessment> TriageAssessments => Set<ErTriageAssessment>();
    public DbSet<ErSequenceCounter> SequenceCounters => Set<ErSequenceCounter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ErVisit>(entity =>
        {
            entity.ToTable("er_visits");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.VisitNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.TemporaryAlias).HasMaxLength(100);
            entity.Property(e => e.ArrivalMode).HasMaxLength(25).IsRequired();
            entity.Property(e => e.ChiefComplaint).HasMaxLength(500).IsRequired();
            entity.Property(e => e.AssignedBay).HasMaxLength(40);
            entity.Property(e => e.Status).HasMaxLength(25).IsRequired();
            entity.Property(e => e.Disposition).HasMaxLength(25);
            entity.HasIndex(e => e.VisitNumber).IsUnique();
            entity.HasIndex(e => new { e.BranchId, e.Status, e.EsiTriageLevel });
            entity.HasIndex(e => new { e.BranchId, e.PatientId });
        });

        modelBuilder.Entity<ErTriageAssessment>(entity =>
        {
            entity.ToTable("er_triage_assessments");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ChiefComplaint).HasMaxLength(500).IsRequired();
            entity.Property(e => e.AirwayStatus).HasMaxLength(100);
            entity.Property(e => e.BreathingStatus).HasMaxLength(100);
            entity.Property(e => e.CirculationStatus).HasMaxLength(100);
            entity.Property(e => e.TempC).HasPrecision(4, 1);
            entity.Property(e => e.Spo2Pct).HasPrecision(4, 1);
            entity.HasOne(e => e.ErVisit)
                .WithMany(v => v.TriageAssessments)
                .HasForeignKey(e => e.ErVisitId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ErSequenceCounter>(entity =>
        {
            entity.ToTable("sequence_counters");
            entity.HasKey(e => new { e.OrganizationId, e.Prefix, e.Year });
            entity.Property(e => e.Prefix).HasMaxLength(10);
        });
    }
}

public sealed class ErModuleDbContextFactory : IDesignTimeDbContextFactory<ErModuleDbContext>
{
    public ErModuleDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<ErModuleDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=PatientManagementDb;Username=postgres;Password=postgres;Port=5432;";
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", ErModuleDbContext.Schema));
        return new ErModuleDbContext(optionsBuilder.Options);
    }
}

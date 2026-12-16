using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Ipd.Module.Domain;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HospitalErp.Modules.Ipd.Module.Data;

public sealed class IpdModuleDbContext : ModuleDbContextBase
{
    public const string Schema = "ipd";
    protected override string SchemaName => Schema;

    public IpdModuleDbContext(
        DbContextOptions<IpdModuleDbContext> options,
        IExecutionContext? executionContext = null)
        : base(options, executionContext)
    {
    }

    public DbSet<Ward> Wards => Set<Ward>();
    public DbSet<Bed> Beds => Set<Bed>();
    public DbSet<Admission> Admissions => Set<Admission>();
    public DbSet<BedTransfer> BedTransfers => Set<BedTransfer>();
    public DbSet<MarAdministration> MarAdministrations => Set<MarAdministration>();
    public DbSet<NursingNote> NursingNotes => Set<NursingNote>();
    public DbSet<DischargeSummary> DischargeSummaries => Set<DischargeSummary>();
    public DbSet<DailyBedChargeLog> DailyBedChargeLogs => Set<DailyBedChargeLog>();
    public DbSet<IpdSequenceCounter> SequenceCounters => Set<IpdSequenceCounter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Ward>(entity =>
        {
            entity.ToTable("wards");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Code).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(150).IsRequired();
            entity.Property(e => e.WardType).HasMaxLength(30).IsRequired();
            entity.Property(e => e.FloorLabel).HasMaxLength(50);
            entity.Property(e => e.DefaultDailyRate).HasPrecision(18, 2);
            entity.Property(e => e.ChargeMasterCode).HasMaxLength(40);
            entity.HasIndex(e => new { e.BranchId, e.Code }).IsUnique();
        });

        modelBuilder.Entity<Bed>(entity =>
        {
            entity.ToTable("beds");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.BedNumber).HasMaxLength(30).IsRequired();
            entity.Property(e => e.BedType).HasMaxLength(30).IsRequired();
            entity.Property(e => e.DailyRateOverride).HasPrecision(18, 2);
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.HasIndex(e => new { e.BranchId, e.WardId, e.BedNumber }).IsUnique();
            entity.HasIndex(e => new { e.BranchId, e.Status });
            entity.HasOne(e => e.Ward)
                .WithMany(w => w.Beds)
                .HasForeignKey(e => e.WardId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Admission>(entity =>
        {
            entity.ToTable("admissions");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.AdmissionNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.AdmissionType).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(25).IsRequired();
            entity.Property(e => e.AdmittingDiagnosis).HasMaxLength(500).IsRequired();
            entity.HasIndex(e => e.AdmissionNumber).IsUnique();
            entity.HasIndex(e => new { e.BranchId, e.Status });
            entity.HasIndex(e => new { e.BranchId, e.PatientId });
            entity.HasOne(e => e.CurrentWard)
                .WithMany()
                .HasForeignKey(e => e.CurrentWardId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.CurrentBed)
                .WithMany()
                .HasForeignKey(e => e.CurrentBedId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BedTransfer>(entity =>
        {
            entity.ToTable("bed_transfers");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Reason).HasMaxLength(300).IsRequired();
            entity.HasOne(e => e.Admission)
                .WithMany(a => a.Transfers)
                .HasForeignKey(e => e.AdmissionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<MarAdministration>(entity =>
        {
            entity.ToTable("mar_administrations");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.MedicationName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Dosage).HasMaxLength(80).IsRequired();
            entity.Property(e => e.Route).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.ClinicalNotes).HasMaxLength(500);
            entity.HasIndex(e => new { e.AdmissionId, e.ScheduledTimeUtc });
            entity.HasOne(e => e.Admission)
                .WithMany(a => a.MarEntries)
                .HasForeignKey(e => e.AdmissionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<NursingNote>(entity =>
        {
            entity.ToTable("nursing_notes");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Shift).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Category).HasMaxLength(30).IsRequired();
            entity.Property(e => e.NoteText).IsRequired();
            entity.HasOne(e => e.Admission)
                .WithMany(a => a.NursingNotes)
                .HasForeignKey(e => e.AdmissionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DischargeSummary>(entity =>
        {
            entity.ToTable("discharge_summaries");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Disposition).HasMaxLength(30).IsRequired();
            entity.Property(e => e.FinalDiagnosis).HasMaxLength(500).IsRequired();
            entity.Property(e => e.HospitalCourseSummary).IsRequired();
            entity.HasIndex(e => e.AdmissionId).IsUnique();
            entity.HasOne(e => e.Admission)
                .WithOne(a => a.DischargeSummary)
                .HasForeignKey<DischargeSummary>(e => e.AdmissionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DailyBedChargeLog>(entity =>
        {
            entity.ToTable("daily_bed_charge_logs");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ChargedAmount).HasPrecision(18, 2);
            entity.HasIndex(e => new { e.AdmissionId, e.BillingDate }).IsUnique();
        });

        modelBuilder.Entity<IpdSequenceCounter>(entity =>
        {
            entity.ToTable("sequence_counters");
            entity.HasKey(e => new { e.OrganizationId, e.Prefix, e.Year });
            entity.Property(e => e.Prefix).HasMaxLength(10);
        });
    }
}

public sealed class IpdModuleDbContextFactory : IDesignTimeDbContextFactory<IpdModuleDbContext>
{
    public IpdModuleDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<IpdModuleDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=PatientManagementDb;Username=postgres;Password=postgres;Port=5432;";
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", IpdModuleDbContext.Schema));
        return new IpdModuleDbContext(optionsBuilder.Options);
    }
}

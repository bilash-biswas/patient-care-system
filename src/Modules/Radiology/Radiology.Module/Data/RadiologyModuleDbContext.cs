using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Radiology.Module.Domain;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HospitalErp.Modules.Radiology.Module.Data;

public sealed class RadiologyModuleDbContext : ModuleDbContextBase
{
    public const string Schema = "radiology";
    protected override string SchemaName => Schema;

    public RadiologyModuleDbContext(
        DbContextOptions<RadiologyModuleDbContext> options,
        IExecutionContext? executionContext = null)
        : base(options, executionContext)
    {
    }

    public DbSet<RadiologyProcedure> Procedures => Set<RadiologyProcedure>();
    public DbSet<RadiologyOrder> Orders => Set<RadiologyOrder>();
    public DbSet<DicomStudyLink> DicomStudies => Set<DicomStudyLink>();
    public DbSet<RadiologyReport> Reports => Set<RadiologyReport>();
    public DbSet<RadiologySequenceCounter> SequenceCounters => Set<RadiologySequenceCounter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<RadiologyProcedure>(entity =>
        {
            entity.ToTable("procedures");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ProcedureCode).HasMaxLength(40).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Modality).HasMaxLength(15).IsRequired();
            entity.Property(e => e.BodyPart).HasMaxLength(80).IsRequired();
            entity.Property(e => e.CptCode).HasMaxLength(20);
            entity.Property(e => e.DefaultPrice).HasPrecision(18, 2);
            entity.HasIndex(e => new { e.OrganizationId, e.ProcedureCode }).IsUnique();
        });

        modelBuilder.Entity<RadiologyOrder>(entity =>
        {
            entity.ToTable("orders");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.OrderNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.AccessionNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.ProcedureCode).HasMaxLength(40).IsRequired();
            entity.Property(e => e.ProcedureName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Modality).HasMaxLength(15).IsRequired();
            entity.Property(e => e.Priority).HasMaxLength(15).IsRequired();
            entity.Property(e => e.ClinicalIndication).HasMaxLength(500);
            entity.Property(e => e.Status).HasMaxLength(25).IsRequired();
            entity.HasIndex(e => e.OrderNumber).IsUnique();
            entity.HasIndex(e => e.AccessionNumber).IsUnique();
            entity.HasIndex(e => new { e.BranchId, e.PatientId, e.OrderedAtUtc });
            entity.HasIndex(e => new { e.BranchId, e.Status });
        });

        modelBuilder.Entity<DicomStudyLink>(entity =>
        {
            entity.ToTable("dicom_studies");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.StudyInstanceUid).HasMaxLength(128).IsRequired();
            entity.Property(e => e.OrthancStudyId).HasMaxLength(128);
            entity.Property(e => e.Modality).HasMaxLength(15).IsRequired();
            entity.Property(e => e.ViewerUrl).HasMaxLength(500).IsRequired();
            entity.HasIndex(e => e.RadiologyOrderId).IsUnique();
            entity.HasIndex(e => e.StudyInstanceUid);
            entity.HasOne(e => e.RadiologyOrder)
                .WithOne(o => o.Study)
                .HasForeignKey<DicomStudyLink>(e => e.RadiologyOrderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RadiologyReport>(entity =>
        {
            entity.ToTable("reports");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Findings).IsRequired();
            entity.Property(e => e.Impression).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.AddendumReason).HasMaxLength(500);
            entity.HasIndex(e => new { e.RadiologyOrderId, e.Version }).IsUnique();
            entity.HasOne(e => e.RadiologyOrder)
                .WithMany(o => o.Reports)
                .HasForeignKey(e => e.RadiologyOrderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RadiologySequenceCounter>(entity =>
        {
            entity.ToTable("sequence_counters");
            entity.HasKey(e => new { e.OrganizationId, e.Prefix, e.Year });
            entity.Property(e => e.Prefix).HasMaxLength(10);
        });
    }
}

public sealed class RadiologyModuleDbContextFactory : IDesignTimeDbContextFactory<RadiologyModuleDbContext>
{
    public RadiologyModuleDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<RadiologyModuleDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=PatientManagementDb;Username=postgres;Password=postgres;Port=5432;";
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", RadiologyModuleDbContext.Schema));
        return new RadiologyModuleDbContext(optionsBuilder.Options);
    }
}

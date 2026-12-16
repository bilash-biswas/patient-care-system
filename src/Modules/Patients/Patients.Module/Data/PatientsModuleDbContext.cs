using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Patients.Module.Domain;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HospitalErp.Modules.Patients.Module.Data;

public sealed class PatientsModuleDbContext : ModuleDbContextBase
{
    public const string Schema = "patients";
    protected override string SchemaName => Schema;

    public PatientsModuleDbContext(
        DbContextOptions<PatientsModuleDbContext> options,
        IExecutionContext? executionContext = null)
        : base(options, executionContext)
    {
    }

    public DbSet<MpiPatient> Patients => Set<MpiPatient>();
    public DbSet<PatientAllergy> Allergies => Set<PatientAllergy>();
    public DbSet<PatientConsent> Consents => Set<PatientConsent>();
    public DbSet<MrnCounter> MrnCounters => Set<MrnCounter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<MpiPatient>(entity =>
        {
            entity.ToTable("patients");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Mrn).HasMaxLength(32).IsRequired();
            entity.Property(e => e.FirstName).HasMaxLength(60).IsRequired();
            entity.Property(e => e.MiddleName).HasMaxLength(60);
            entity.Property(e => e.LastName).HasMaxLength(60).IsRequired();
            entity.Property(e => e.Gender).HasMaxLength(20).IsRequired();
            entity.Property(e => e.BloodGroup).HasMaxLength(10);
            entity.Property(e => e.Phone).HasMaxLength(25);
            entity.Property(e => e.Email).HasMaxLength(100);
            entity.Property(e => e.PrimaryPayerType).HasMaxLength(20).IsRequired();

            entity.HasIndex(e => new { e.OrganizationId, e.Mrn }).IsUnique();
            entity.HasIndex(e => e.UserId).IsUnique();
            entity.HasIndex(e => new { e.OrganizationId, e.LastName, e.FirstName });
            entity.HasIndex(e => e.Phone);
        });

        modelBuilder.Entity<PatientAllergy>(entity =>
        {
            entity.ToTable("patient_allergies");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.AllergenType).HasMaxLength(20).IsRequired();
            entity.Property(e => e.SubstanceName).HasMaxLength(150).IsRequired();
            entity.Property(e => e.Severity).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Reaction).HasMaxLength(500);
            entity.HasIndex(e => e.PatientId);
            entity.HasOne(e => e.Patient)
                .WithMany(p => p.Allergies)
                .HasForeignKey(e => e.PatientId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PatientConsent>(entity =>
        {
            entity.ToTable("patient_consents");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ConsentType).HasMaxLength(40).IsRequired();
            entity.Property(e => e.SignedByName).HasMaxLength(120).IsRequired();
            entity.Property(e => e.DocumentUrl).HasMaxLength(500);
            entity.HasIndex(e => e.PatientId);
            entity.HasOne(e => e.Patient)
                .WithMany(p => p.Consents)
                .HasForeignKey(e => e.PatientId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<MrnCounter>(entity =>
        {
            entity.ToTable("mrn_counters");
            entity.HasKey(e => new { e.OrganizationId, e.Year });
        });
    }
}

public sealed class PatientsModuleDbContextFactory : IDesignTimeDbContextFactory<PatientsModuleDbContext>
{
    public PatientsModuleDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<PatientsModuleDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=PatientManagementDb;Username=postgres;Password=postgres;Port=5432;";
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", PatientsModuleDbContext.Schema));
        return new PatientsModuleDbContext(optionsBuilder.Options);
    }
}

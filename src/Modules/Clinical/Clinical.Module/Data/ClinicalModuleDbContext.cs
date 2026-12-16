using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Clinical.Module.Domain;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HospitalErp.Modules.Clinical.Module.Data;

public sealed class ClinicalModuleDbContext : ModuleDbContextBase
{
    public const string Schema = "clinical";
    protected override string SchemaName => Schema;

    public ClinicalModuleDbContext(
        DbContextOptions<ClinicalModuleDbContext> options,
        IExecutionContext? executionContext = null)
        : base(options, executionContext)
    {
    }

    public DbSet<Encounter> Encounters => Set<Encounter>();
    public DbSet<VitalsRecord> VitalsRecords => Set<VitalsRecord>();
    public DbSet<ClinicalNote> ClinicalNotes => Set<ClinicalNote>();
    public DbSet<NoteAddendum> NoteAddenda => Set<NoteAddendum>();
    public DbSet<Icd10Code> Icd10Codes => Set<Icd10Code>();
    public DbSet<EncounterDiagnosis> EncounterDiagnoses => Set<EncounterDiagnosis>();
    public DbSet<ClinicalPrescription> Prescriptions => Set<ClinicalPrescription>();
    public DbSet<PrescriptionItem> PrescriptionItems => Set<PrescriptionItem>();
    public DbSet<ClinicalSequenceCounter> SequenceCounters => Set<ClinicalSequenceCounter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Encounter>(entity =>
        {
            entity.ToTable("encounters");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.EncounterNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.EncounterType).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.HasIndex(e => e.EncounterNumber).IsUnique();
            entity.HasIndex(e => new { e.BranchId, e.PatientId, e.StartedAtUtc });
            entity.HasIndex(e => e.AppointmentId);
        });

        modelBuilder.Entity<VitalsRecord>(entity =>
        {
            entity.ToTable("vitals_records");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.HeightCm).HasPrecision(5, 2);
            entity.Property(e => e.WeightKg).HasPrecision(5, 2);
            entity.Property(e => e.Bmi).HasPrecision(4, 1);
            entity.Property(e => e.TempC).HasPrecision(4, 1);
            entity.Property(e => e.Spo2Pct).HasPrecision(4, 1);
            entity.HasOne(e => e.Encounter)
                .WithMany(enc => enc.Vitals)
                .HasForeignKey(e => e.EncounterId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ClinicalNote>(entity =>
        {
            entity.ToTable("clinical_notes");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.NoteType).HasMaxLength(30).IsRequired();
            entity.HasOne(e => e.Encounter)
                .WithMany(enc => enc.Notes)
                .HasForeignKey(e => e.EncounterId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<NoteAddendum>(entity =>
        {
            entity.ToTable("note_addenda");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.AddendumText).IsRequired();
            entity.HasOne(e => e.ClinicalNote)
                .WithMany(n => n.Addenda)
                .HasForeignKey(e => e.ClinicalNoteId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Icd10Code>(entity =>
        {
            entity.ToTable("icd10_codes");
            entity.HasKey(e => e.Code);
            entity.Property(e => e.Code).HasMaxLength(16);
            entity.Property(e => e.Description).HasMaxLength(300).IsRequired();
            entity.Property(e => e.Category).HasMaxLength(100).IsRequired();
        });

        modelBuilder.Entity<EncounterDiagnosis>(entity =>
        {
            entity.ToTable("encounter_diagnoses");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Icd10Code).HasMaxLength(16).IsRequired();
            entity.Property(e => e.DiagnosisType).HasMaxLength(20).IsRequired();
            entity.Property(e => e.ClinicalNotes).HasMaxLength(500);
            entity.HasOne(e => e.Encounter)
                .WithMany(enc => enc.Diagnoses)
                .HasForeignKey(e => e.EncounterId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ClinicalPrescription>(entity =>
        {
            entity.ToTable("prescriptions");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.PrescriptionNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(25).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.HasIndex(e => e.PrescriptionNumber).IsUnique();
            entity.HasIndex(e => new { e.BranchId, e.PatientId, e.IssuedAtUtc });
            entity.HasOne(e => e.Encounter)
                .WithMany(enc => enc.Prescriptions)
                .HasForeignKey(e => e.EncounterId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PrescriptionItem>(entity =>
        {
            entity.ToTable("prescription_items");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.MedicationName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Dosage).HasMaxLength(80).IsRequired();
            entity.Property(e => e.Route).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Frequency).HasMaxLength(80).IsRequired();
            entity.Property(e => e.QuantityPrescribed).HasPrecision(10, 2);
            entity.Property(e => e.Instructions).HasMaxLength(500);
            entity.HasOne(e => e.Prescription)
                .WithMany(p => p.Items)
                .HasForeignKey(e => e.PrescriptionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ClinicalSequenceCounter>(entity =>
        {
            entity.ToTable("sequence_counters");
            entity.HasKey(e => new { e.OrganizationId, e.Prefix, e.Year });
            entity.Property(e => e.Prefix).HasMaxLength(10);
        });
    }
}

public sealed class ClinicalModuleDbContextFactory : IDesignTimeDbContextFactory<ClinicalModuleDbContext>
{
    public ClinicalModuleDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<ClinicalModuleDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=PatientManagementDb;Username=postgres;Password=postgres;Port=5432;";
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", ClinicalModuleDbContext.Schema));
        return new ClinicalModuleDbContext(optionsBuilder.Options);
    }
}

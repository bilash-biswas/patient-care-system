using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Insurance.Module.Domain;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HospitalErp.Modules.Insurance.Module.Data;

public sealed class InsuranceModuleDbContext : ModuleDbContextBase
{
    public const string Schema = "insurance";
    protected override string SchemaName => Schema;

    public InsuranceModuleDbContext(
        DbContextOptions<InsuranceModuleDbContext> options,
        IExecutionContext? executionContext = null)
        : base(options, executionContext)
    {
    }

    public DbSet<InsurancePayer> Payers => Set<InsurancePayer>();
    public DbSet<PatientInsurancePolicy> PatientPolicies => Set<PatientInsurancePolicy>();
    public DbSet<PreAuthorizationRequest> PreAuthorizations => Set<PreAuthorizationRequest>();
    public DbSet<InsuranceClaim> Claims => Set<InsuranceClaim>();
    public DbSet<InsuranceSequenceCounter> SequenceCounters => Set<InsuranceSequenceCounter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<InsurancePayer>(entity =>
        {
            entity.ToTable("payers");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.PayerCode).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.PayerType).HasMaxLength(25).IsRequired();
            entity.Property(e => e.DefaultCoPayPct).HasPrecision(5, 2);
            entity.Property(e => e.ContactEmail).HasMaxLength(150);
            entity.HasIndex(e => new { e.OrganizationId, e.PayerCode }).IsUnique();
        });

        modelBuilder.Entity<PatientInsurancePolicy>(entity =>
        {
            entity.ToTable("patient_policies");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.PolicyNumber).HasMaxLength(80).IsRequired();
            entity.Property(e => e.MemberId).HasMaxLength(80).IsRequired();
            entity.Property(e => e.GroupNumber).HasMaxLength(80);
            entity.Property(e => e.CoverageLimit).HasPrecision(18, 2);
            entity.Property(e => e.CoPayPct).HasPrecision(5, 2);
            entity.HasIndex(e => new { e.OrganizationId, e.PatientId, e.PolicyNumber }).IsUnique();
            entity.HasOne(e => e.Payer)
                .WithMany()
                .HasForeignKey(e => e.PayerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PreAuthorizationRequest>(entity =>
        {
            entity.ToTable("pre_authorizations");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.PreAuthNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.ProcedureSummary).HasMaxLength(500).IsRequired();
            entity.Property(e => e.EstimatedAmount).HasPrecision(18, 2);
            entity.Property(e => e.ApprovedAmount).HasPrecision(18, 2);
            entity.Property(e => e.Status).HasMaxLength(25).IsRequired();
            entity.Property(e => e.ExternalAuthCode).HasMaxLength(80);
            entity.Property(e => e.DecisionNotes).HasMaxLength(500);
            entity.HasIndex(e => e.PreAuthNumber).IsUnique();
        });

        modelBuilder.Entity<InsuranceClaim>(entity =>
        {
            entity.ToTable("claims");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ClaimNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.PrimaryIcd10Code).HasMaxLength(16);
            entity.Property(e => e.ClaimedAmount).HasPrecision(18, 2);
            entity.Property(e => e.PatientCoPayAmount).HasPrecision(18, 2);
            entity.Property(e => e.ApprovedAmount).HasPrecision(18, 2);
            entity.Property(e => e.SettledAmount).HasPrecision(18, 2);
            entity.Property(e => e.WriteOffAmount).HasPrecision(18, 2);
            entity.Property(e => e.Status).HasMaxLength(25).IsRequired();
            entity.Property(e => e.DenialReason).HasMaxLength(500);
            entity.Property(e => e.RemittanceRef).HasMaxLength(100);
            entity.HasIndex(e => e.ClaimNumber).IsUnique();
            entity.HasIndex(e => new { e.BranchId, e.Status });
        });

        modelBuilder.Entity<InsuranceSequenceCounter>(entity =>
        {
            entity.ToTable("sequence_counters");
            entity.HasKey(e => new { e.OrganizationId, e.Prefix, e.Year });
            entity.Property(e => e.Prefix).HasMaxLength(10);
        });
    }
}

public sealed class InsuranceModuleDbContextFactory : IDesignTimeDbContextFactory<InsuranceModuleDbContext>
{
    public InsuranceModuleDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<InsuranceModuleDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=PatientManagementDb;Username=postgres;Password=postgres;Port=5432;";
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", InsuranceModuleDbContext.Schema));
        return new InsuranceModuleDbContext(optionsBuilder.Options);
    }
}

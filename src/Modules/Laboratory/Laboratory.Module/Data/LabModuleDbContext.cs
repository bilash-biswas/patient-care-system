using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Laboratory.Module.Domain;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HospitalErp.Modules.Laboratory.Module.Data;

public sealed class LabModuleDbContext : ModuleDbContextBase
{
    public const string Schema = "lab";
    protected override string SchemaName => Schema;

    public LabModuleDbContext(
        DbContextOptions<LabModuleDbContext> options,
        IExecutionContext? executionContext = null)
        : base(options, executionContext)
    {
    }

    public DbSet<LabTestCatalogItem> TestCatalog => Set<LabTestCatalogItem>();
    public DbSet<LabReferenceRange> ReferenceRanges => Set<LabReferenceRange>();
    public DbSet<LabOrder> LabOrders => Set<LabOrder>();
    public DbSet<LabOrderItem> LabOrderItems => Set<LabOrderItem>();
    public DbSet<LabSample> LabSamples => Set<LabSample>();
    public DbSet<LabResult> LabResults => Set<LabResult>();
    public DbSet<LabSequenceCounter> SequenceCounters => Set<LabSequenceCounter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<LabTestCatalogItem>(entity =>
        {
            entity.ToTable("test_catalog");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.TestCode).HasMaxLength(40).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Department).HasMaxLength(40).IsRequired();
            entity.Property(e => e.SampleType).HasMaxLength(30).IsRequired();
            entity.Property(e => e.LoincCode).HasMaxLength(20);
            entity.Property(e => e.ChargeMasterCode).HasMaxLength(40);
            entity.Property(e => e.DefaultPrice).HasPrecision(18, 2);
            entity.Property(e => e.Unit).HasMaxLength(30).IsRequired();
            entity.HasIndex(e => new { e.OrganizationId, e.TestCode }).IsUnique();
        });

        modelBuilder.Entity<LabReferenceRange>(entity =>
        {
            entity.ToTable("reference_ranges");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Gender).HasMaxLength(10).IsRequired();
            entity.Property(e => e.NormalLow).HasPrecision(12, 4);
            entity.Property(e => e.NormalHigh).HasPrecision(12, 4);
            entity.Property(e => e.CriticalLow).HasPrecision(12, 4);
            entity.Property(e => e.CriticalHigh).HasPrecision(12, 4);
            entity.Property(e => e.DisplayText).HasMaxLength(120);
            entity.HasOne(e => e.TestCatalogItem)
                .WithMany(t => t.ReferenceRanges)
                .HasForeignKey(e => e.LabTestCatalogItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<LabOrder>(entity =>
        {
            entity.ToTable("lab_orders");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.OrderNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.Priority).HasMaxLength(15).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(25).IsRequired();
            entity.Property(e => e.ClinicalIndication).HasMaxLength(500);
            entity.HasIndex(e => e.OrderNumber).IsUnique();
            entity.HasIndex(e => new { e.BranchId, e.PatientId, e.OrderedAtUtc });
            entity.HasIndex(e => new { e.BranchId, e.Status });
        });

        modelBuilder.Entity<LabOrderItem>(entity =>
        {
            entity.ToTable("lab_order_items");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.TestCode).HasMaxLength(40).IsRequired();
            entity.Property(e => e.TestName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Unit).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(25).IsRequired();
            entity.HasOne(e => e.LabOrder)
                .WithMany(o => o.Items)
                .HasForeignKey(e => e.LabOrderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<LabSample>(entity =>
        {
            entity.ToTable("lab_samples");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Barcode).HasMaxLength(32).IsRequired();
            entity.Property(e => e.SampleType).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.RejectionReason).HasMaxLength(300);
            entity.HasIndex(e => e.Barcode).IsUnique();
            entity.HasOne(e => e.LabOrder)
                .WithMany(o => o.Samples)
                .HasForeignKey(e => e.LabOrderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<LabResult>(entity =>
        {
            entity.ToTable("lab_results");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.NumericValue).HasPrecision(12, 4);
            entity.Property(e => e.TextValue).HasMaxLength(500);
            entity.Property(e => e.Unit).HasMaxLength(30).IsRequired();
            entity.Property(e => e.ReferenceRangeText).HasMaxLength(120).IsRequired();
            entity.Property(e => e.Flag).HasMaxLength(20).IsRequired();
            entity.Property(e => e.AmendmentReason).HasMaxLength(500);
            entity.HasIndex(e => new { e.LabOrderItemId, e.Version }).IsUnique();
            entity.HasOne(e => e.OrderItem)
                .WithMany(i => i.Results)
                .HasForeignKey(e => e.LabOrderItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<LabSequenceCounter>(entity =>
        {
            entity.ToTable("sequence_counters");
            entity.HasKey(e => new { e.OrganizationId, e.Prefix, e.Year });
            entity.Property(e => e.Prefix).HasMaxLength(10);
        });
    }
}

public sealed class LabModuleDbContextFactory : IDesignTimeDbContextFactory<LabModuleDbContext>
{
    public LabModuleDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<LabModuleDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=PatientManagementDb;Username=postgres;Password=postgres;Port=5432;";
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", LabModuleDbContext.Schema));
        return new LabModuleDbContext(optionsBuilder.Options);
    }
}

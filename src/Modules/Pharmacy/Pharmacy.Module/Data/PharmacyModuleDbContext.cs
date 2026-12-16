using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Pharmacy.Module.Domain;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HospitalErp.Modules.Pharmacy.Module.Data;

public sealed class PharmacyModuleDbContext : ModuleDbContextBase
{
    public const string Schema = "pharmacy";
    protected override string SchemaName => Schema;

    public PharmacyModuleDbContext(
        DbContextOptions<PharmacyModuleDbContext> options,
        IExecutionContext? executionContext = null)
        : base(options, executionContext)
    {
    }

    public DbSet<DrugFormularyItem> FormularyItems => Set<DrugFormularyItem>();
    public DbSet<DrugBatch> DrugBatches => Set<DrugBatch>();
    public DbSet<DispenseOrder> DispenseOrders => Set<DispenseOrder>();
    public DbSet<DispenseItem> DispenseItems => Set<DispenseItem>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<PharmacyRefillRequest> RefillRequests => Set<PharmacyRefillRequest>();
    public DbSet<PharmacySequenceCounter> SequenceCounters => Set<PharmacySequenceCounter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<DrugFormularyItem>(entity =>
        {
            entity.ToTable("drug_formulary");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.DrugCode).HasMaxLength(40).IsRequired();
            entity.Property(e => e.GenericName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.BrandName).HasMaxLength(200);
            entity.Property(e => e.Strength).HasMaxLength(60).IsRequired();
            entity.Property(e => e.DosageForm).HasMaxLength(40).IsRequired();
            entity.Property(e => e.AtcCode).HasMaxLength(20);
            entity.Property(e => e.DefaultUnitPrice).HasPrecision(18, 2);
            entity.HasIndex(e => new { e.OrganizationId, e.DrugCode }).IsUnique();
        });

        modelBuilder.Entity<DrugBatch>(entity =>
        {
            entity.ToTable("drug_batches");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.StoreLocationCode).HasMaxLength(40).IsRequired();
            entity.Property(e => e.BatchNumber).HasMaxLength(60).IsRequired();
            entity.Property(e => e.QuantityOnHand).HasPrecision(12, 2);
            entity.Property(e => e.QuantityReserved).HasPrecision(12, 2);
            entity.Property(e => e.UnitCost).HasPrecision(18, 2);
            entity.Property(e => e.SellingPrice).HasPrecision(18, 2);
            entity.HasIndex(e => new { e.BranchId, e.FormularyItemId, e.StoreLocationCode, e.BatchNumber }).IsUnique();
            entity.HasIndex(e => new { e.BranchId, e.FormularyItemId, e.ExpiryDate });
            entity.HasOne(e => e.FormularyItem)
                .WithMany()
                .HasForeignKey(e => e.FormularyItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DispenseOrder>(entity =>
        {
            entity.ToTable("dispense_orders");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.DispenseNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.TotalAmount).HasPrecision(18, 2);
            entity.Property(e => e.IdempotencyKey).HasMaxLength(100).IsRequired();
            entity.HasIndex(e => e.DispenseNumber).IsUnique();
            entity.HasIndex(e => e.IdempotencyKey).IsUnique();
            entity.HasIndex(e => new { e.BranchId, e.PatientId, e.DispensedAtUtc });
        });

        modelBuilder.Entity<DispenseItem>(entity =>
        {
            entity.ToTable("dispense_items");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.DrugCode).HasMaxLength(40).IsRequired();
            entity.Property(e => e.GenericName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.BatchNumber).HasMaxLength(60).IsRequired();
            entity.Property(e => e.QuantityDispensed).HasPrecision(12, 2);
            entity.Property(e => e.UnitPrice).HasPrecision(18, 2);
            entity.Property(e => e.LineTotal).HasPrecision(18, 2);
            entity.HasOne(e => e.DispenseOrder)
                .WithMany(o => o.Items)
                .HasForeignKey(e => e.DispenseOrderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StockMovement>(entity =>
        {
            entity.ToTable("stock_movements");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.StoreLocationCode).HasMaxLength(40).IsRequired();
            entity.Property(e => e.MovementType).HasMaxLength(30).IsRequired();
            entity.Property(e => e.QuantityDelta).HasPrecision(12, 2);
            entity.Property(e => e.BalanceAfter).HasPrecision(12, 2);
            entity.Property(e => e.ReferenceType).HasMaxLength(40).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(500);
            entity.HasIndex(e => new { e.BranchId, e.FormularyItemId, e.OccurredAtUtc });
        });

        modelBuilder.Entity<PharmacyRefillRequest>(entity =>
        {
            entity.ToTable("refill_requests");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(500);
            entity.Property(e => e.DecisionNotes).HasMaxLength(500);
            entity.HasIndex(e => new { e.BranchId, e.Status });
        });

        modelBuilder.Entity<PharmacySequenceCounter>(entity =>
        {
            entity.ToTable("sequence_counters");
            entity.HasKey(e => new { e.OrganizationId, e.Prefix, e.Year });
            entity.Property(e => e.Prefix).HasMaxLength(10);
        });
    }
}

public sealed class PharmacyModuleDbContextFactory : IDesignTimeDbContextFactory<PharmacyModuleDbContext>
{
    public PharmacyModuleDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<PharmacyModuleDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=PatientManagementDb;Username=postgres;Password=postgres;Port=5432;";
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", PharmacyModuleDbContext.Schema));
        return new PharmacyModuleDbContext(optionsBuilder.Options);
    }
}

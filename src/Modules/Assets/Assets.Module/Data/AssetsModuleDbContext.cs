using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Assets.Module.Domain;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HospitalErp.Modules.Assets.Module.Data;

public sealed class AssetsModuleDbContext : ModuleDbContextBase
{
    public const string Schema = "assets";
    protected override string SchemaName => Schema;

    public AssetsModuleDbContext(
        DbContextOptions<AssetsModuleDbContext> options,
        IExecutionContext? executionContext = null)
        : base(options, executionContext)
    {
    }

    public DbSet<BiomedicalAsset> Assets => Set<BiomedicalAsset>();
    public DbSet<MaintenanceWorkOrder> WorkOrders => Set<MaintenanceWorkOrder>();
    public DbSet<AssetSequenceCounter> SequenceCounters => Set<AssetSequenceCounter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<BiomedicalAsset>(entity =>
        {
            entity.ToTable("biomedical_assets");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.AssetTag).HasMaxLength(40).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Category).HasMaxLength(40).IsRequired();
            entity.Property(e => e.Manufacturer).HasMaxLength(120).IsRequired();
            entity.Property(e => e.Model).HasMaxLength(120).IsRequired();
            entity.Property(e => e.SerialNumber).HasMaxLength(120).IsRequired();
            entity.Property(e => e.LocationLabel).HasMaxLength(120);
            entity.Property(e => e.PurchaseCost).HasPrecision(18, 2);
            entity.Property(e => e.Status).HasMaxLength(25).IsRequired();
            entity.HasIndex(e => new { e.OrganizationId, e.AssetTag }).IsUnique();
            entity.HasIndex(e => new { e.BranchId, e.Status });
        });

        modelBuilder.Entity<MaintenanceWorkOrder>(entity =>
        {
            entity.ToTable("maintenance_work_orders");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.WorkOrderNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.WorkOrderType).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Priority).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Description).HasMaxLength(1000).IsRequired();
            entity.Property(e => e.AssignedEngineerName).HasMaxLength(150);
            entity.Property(e => e.ResolutionNotes).HasMaxLength(1000);
            entity.Property(e => e.PartsCost).HasPrecision(18, 2);
            entity.Property(e => e.LaborCost).HasPrecision(18, 2);
            entity.HasIndex(e => e.WorkOrderNumber).IsUnique();
            entity.HasOne(e => e.Asset)
                .WithMany(a => a.WorkOrders)
                .HasForeignKey(e => e.AssetId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AssetSequenceCounter>(entity =>
        {
            entity.ToTable("sequence_counters");
            entity.HasKey(e => new { e.OrganizationId, e.Prefix, e.Year });
            entity.Property(e => e.Prefix).HasMaxLength(10);
        });
    }
}

public sealed class AssetsModuleDbContextFactory : IDesignTimeDbContextFactory<AssetsModuleDbContext>
{
    public AssetsModuleDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<AssetsModuleDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=PatientManagementDb;Username=postgres;Password=postgres;Port=5432;";
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", AssetsModuleDbContext.Schema));
        return new AssetsModuleDbContext(optionsBuilder.Options);
    }
}

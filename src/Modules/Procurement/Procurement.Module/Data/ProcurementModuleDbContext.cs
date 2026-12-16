using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Procurement.Module.Domain;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HospitalErp.Modules.Procurement.Module.Data;

public sealed class ProcurementModuleDbContext : ModuleDbContextBase
{
    public const string Schema = "procurement";
    protected override string SchemaName => Schema;

    public ProcurementModuleDbContext(
        DbContextOptions<ProcurementModuleDbContext> options,
        IExecutionContext? executionContext = null)
        : base(options, executionContext)
    {
    }

    public DbSet<Vendor> Vendors => Set<Vendor>();
    public DbSet<PurchaseRequisition> Requisitions => Set<PurchaseRequisition>();
    public DbSet<PurchaseRequisitionLine> RequisitionLines => Set<PurchaseRequisitionLine>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<GoodsReceiptNote> GoodsReceipts => Set<GoodsReceiptNote>();
    public DbSet<GoodsReceiptLine> GoodsReceiptLines => Set<GoodsReceiptLine>();
    public DbSet<ProcurementSequenceCounter> SequenceCounters => Set<ProcurementSequenceCounter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Vendor>(entity =>
        {
            entity.ToTable("vendors");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.VendorCode).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Category).HasMaxLength(35).IsRequired();
            entity.Property(e => e.TaxId).HasMaxLength(50);
            entity.Property(e => e.ContactEmail).HasMaxLength(150);
            entity.HasIndex(e => new { e.OrganizationId, e.VendorCode }).IsUnique();
        });

        modelBuilder.Entity<PurchaseRequisition>(entity =>
        {
            entity.ToTable("purchase_requisitions");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.PrNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(25).IsRequired();
            entity.Property(e => e.Notes).HasMaxLength(500);
            entity.HasIndex(e => e.PrNumber).IsUnique();
        });

        modelBuilder.Entity<PurchaseRequisitionLine>(entity =>
        {
            entity.ToTable("purchase_requisition_lines");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ItemCode).HasMaxLength(40).IsRequired();
            entity.Property(e => e.ItemName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Unit).HasMaxLength(25).IsRequired();
            entity.Property(e => e.QuantityRequested).HasPrecision(12, 2);
            entity.Property(e => e.EstimatedUnitCost).HasPrecision(18, 2);
            entity.HasOne(e => e.Requisition)
                .WithMany(r => r.Lines)
                .HasForeignKey(e => e.PurchaseRequisitionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PurchaseOrder>(entity =>
        {
            entity.ToTable("purchase_orders");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.PoNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(25).IsRequired();
            entity.Property(e => e.SubtotalAmount).HasPrecision(18, 2);
            entity.Property(e => e.TaxAmount).HasPrecision(18, 2);
            entity.Property(e => e.TotalAmount).HasPrecision(18, 2);
            entity.HasIndex(e => e.PoNumber).IsUnique();
            entity.HasIndex(e => new { e.BranchId, e.Status });
        });

        modelBuilder.Entity<PurchaseOrderLine>(entity =>
        {
            entity.ToTable("purchase_order_lines");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ItemCode).HasMaxLength(40).IsRequired();
            entity.Property(e => e.ItemName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.QuantityOrdered).HasPrecision(12, 2);
            entity.Property(e => e.QuantityReceived).HasPrecision(12, 2);
            entity.Property(e => e.UnitCost).HasPrecision(18, 2);
            entity.Property(e => e.LineTotal).HasPrecision(18, 2);
            entity.HasOne(e => e.PurchaseOrder)
                .WithMany(p => p.Lines)
                .HasForeignKey(e => e.PurchaseOrderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<GoodsReceiptNote>(entity =>
        {
            entity.ToTable("goods_receipt_notes");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.GrnNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.VendorInvoiceNumber).HasMaxLength(80).IsRequired();
            entity.Property(e => e.TotalReceivedValue).HasPrecision(18, 2);
            entity.Property(e => e.IdempotencyKey).HasMaxLength(120).IsRequired();
            entity.HasIndex(e => e.GrnNumber).IsUnique();
            entity.HasIndex(e => e.IdempotencyKey).IsUnique();
        });

        modelBuilder.Entity<GoodsReceiptLine>(entity =>
        {
            entity.ToTable("goods_receipt_lines");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ItemCode).HasMaxLength(40).IsRequired();
            entity.Property(e => e.BatchNumber).HasMaxLength(60);
            entity.Property(e => e.QuantityReceived).HasPrecision(12, 2);
            entity.Property(e => e.UnitCost).HasPrecision(18, 2);
            entity.Property(e => e.LineTotal).HasPrecision(18, 2);
            entity.HasOne(e => e.GoodsReceiptNote)
                .WithMany(g => g.Lines)
                .HasForeignKey(e => e.GoodsReceiptNoteId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ProcurementSequenceCounter>(entity =>
        {
            entity.ToTable("sequence_counters");
            entity.HasKey(e => new { e.OrganizationId, e.Prefix, e.Year });
            entity.Property(e => e.Prefix).HasMaxLength(10);
        });
    }
}

public sealed class ProcurementModuleDbContextFactory : IDesignTimeDbContextFactory<ProcurementModuleDbContext>
{
    public ProcurementModuleDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<ProcurementModuleDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=PatientManagementDb;Username=postgres;Password=postgres;Port=5432;";
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", ProcurementModuleDbContext.Schema));
        return new ProcurementModuleDbContext(optionsBuilder.Options);
    }
}

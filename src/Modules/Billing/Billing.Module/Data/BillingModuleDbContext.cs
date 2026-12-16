using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Billing.Module.Domain;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HospitalErp.Modules.Billing.Module.Data;

public sealed class BillingModuleDbContext : ModuleDbContextBase
{
    public const string Schema = "billing";
    protected override string SchemaName => Schema;

    public BillingModuleDbContext(
        DbContextOptions<BillingModuleDbContext> options,
        IExecutionContext? executionContext = null)
        : base(options, executionContext)
    {
    }

    public DbSet<ChargeMasterItem> ChargeMasterItems => Set<ChargeMasterItem>();
    public DbSet<ErpInvoice> Invoices => Set<ErpInvoice>();
    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<CashierShift> CashierShifts => Set<CashierShift>();
    public DbSet<BillingSequenceCounter> SequenceCounters => Set<BillingSequenceCounter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ChargeMasterItem>(entity =>
        {
            entity.ToTable("charge_master");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ItemCode).HasMaxLength(40).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.ServiceCategory).HasMaxLength(30).IsRequired();
            entity.Property(e => e.CptCode).HasMaxLength(20);
            entity.Property(e => e.UnitPrice).HasPrecision(18, 2);
            entity.Property(e => e.TaxRatePct).HasPrecision(5, 2);
            entity.Property(e => e.GlRevenueAccountCode).HasMaxLength(30);
            entity.HasIndex(e => new { e.OrganizationId, e.BranchId, e.ItemCode }).IsUnique();
        });

        modelBuilder.Entity<ErpInvoice>(entity =>
        {
            entity.ToTable("invoices");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.InvoiceNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.PayerType).HasMaxLength(20).IsRequired();
            entity.Property(e => e.InsurancePolicyRef).HasMaxLength(100);
            entity.Property(e => e.Currency).HasMaxLength(3).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(25).IsRequired();
            entity.Property(e => e.Subtotal).HasPrecision(18, 2);
            entity.Property(e => e.DiscountAmount).HasPrecision(18, 2);
            entity.Property(e => e.TaxAmount).HasPrecision(18, 2);
            entity.Property(e => e.TotalAmount).HasPrecision(18, 2);
            entity.Property(e => e.InsurancePayable).HasPrecision(18, 2);
            entity.Property(e => e.PatientPayable).HasPrecision(18, 2);
            entity.Property(e => e.PaidAmount).HasPrecision(18, 2);
            entity.Property(e => e.BalanceDue).HasPrecision(18, 2);
            entity.HasIndex(e => e.InvoiceNumber).IsUnique();
            entity.HasIndex(e => e.PatientId);
            entity.HasIndex(e => e.EncounterId);
            entity.HasIndex(e => e.AppointmentId);
            entity.HasIndex(e => new { e.BranchId, e.Status });
        });

        modelBuilder.Entity<InvoiceLine>(entity =>
        {
            entity.ToTable("invoice_lines");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.SourceModule).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Description).HasMaxLength(300).IsRequired();
            entity.Property(e => e.Quantity).HasPrecision(10, 2);
            entity.Property(e => e.UnitPrice).HasPrecision(18, 2);
            entity.Property(e => e.DiscountAmount).HasPrecision(18, 2);
            entity.Property(e => e.TaxAmount).HasPrecision(18, 2);
            entity.Property(e => e.LineTotal).HasPrecision(18, 2);
            entity.HasOne(e => e.Invoice)
                .WithMany(i => i.Lines)
                .HasForeignKey(e => e.InvoiceId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PaymentTransaction>(entity =>
        {
            entity.ToTable("payment_transactions");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.ReceiptNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.PaymentMethod).HasMaxLength(20).IsRequired();
            entity.Property(e => e.TransactionType).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Amount).HasPrecision(18, 2);
            entity.Property(e => e.Currency).HasMaxLength(3).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.ExternalGatewayId).HasMaxLength(120);
            entity.Property(e => e.IdempotencyKey).HasMaxLength(100).IsRequired();
            entity.HasIndex(e => e.ReceiptNumber).IsUnique();
            entity.HasIndex(e => e.IdempotencyKey).IsUnique();
            entity.HasOne(e => e.Invoice)
                .WithMany(i => i.Payments)
                .HasForeignKey(e => e.InvoiceId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.CashierShift)
                .WithMany()
                .HasForeignKey(e => e.CashierShiftId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CashierShift>(entity =>
        {
            entity.ToTable("cashier_shifts");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.OpeningFloat).HasPrecision(18, 2);
            entity.Property(e => e.ExpectedCash).HasPrecision(18, 2);
            entity.Property(e => e.CountedCash).HasPrecision(18, 2);
            entity.Property(e => e.Variance).HasPrecision(18, 2);
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.HasIndex(e => new { e.BranchId, e.CashierUserId, e.Status });
        });

        modelBuilder.Entity<BillingSequenceCounter>(entity =>
        {
            entity.ToTable("sequence_counters");
            entity.HasKey(e => new { e.OrganizationId, e.Prefix, e.Year });
            entity.Property(e => e.Prefix).HasMaxLength(10);
        });
    }
}

public sealed class BillingModuleDbContextFactory : IDesignTimeDbContextFactory<BillingModuleDbContext>
{
    public BillingModuleDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<BillingModuleDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=PatientManagementDb;Username=postgres;Password=postgres;Port=5432;";
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", BillingModuleDbContext.Schema));
        return new BillingModuleDbContext(optionsBuilder.Options);
    }
}

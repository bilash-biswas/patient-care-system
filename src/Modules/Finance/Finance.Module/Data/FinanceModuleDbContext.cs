using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Finance.Module.Domain;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HospitalErp.Modules.Finance.Module.Data;

public sealed class FinanceModuleDbContext : ModuleDbContextBase
{
    public const string Schema = "finance";
    protected override string SchemaName => Schema;

    public FinanceModuleDbContext(
        DbContextOptions<FinanceModuleDbContext> options,
        IExecutionContext? executionContext = null)
        : base(options, executionContext)
    {
    }

    public DbSet<GlAccount> Accounts => Set<GlAccount>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<JournalLine> JournalLines => Set<JournalLine>();
    public DbSet<FiscalPeriod> FiscalPeriods => Set<FiscalPeriod>();
    public DbSet<FinanceSequenceCounter> SequenceCounters => Set<FinanceSequenceCounter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<GlAccount>(entity =>
        {
            entity.ToTable("gl_accounts");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.AccountCode).HasMaxLength(30).IsRequired();
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.AccountType).HasMaxLength(20).IsRequired();
            entity.Property(e => e.NormalBalance).HasMaxLength(10).IsRequired();
            entity.HasIndex(e => new { e.OrganizationId, e.AccountCode }).IsUnique();
        });

        modelBuilder.Entity<JournalEntry>(entity =>
        {
            entity.ToTable("journal_entries");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.EntryNumber).HasMaxLength(32).IsRequired();
            entity.Property(e => e.SourceModule).HasMaxLength(25).IsRequired();
            entity.Property(e => e.Memo).HasMaxLength(500).IsRequired();
            entity.Property(e => e.TotalDebit).HasPrecision(18, 2);
            entity.Property(e => e.TotalCredit).HasPrecision(18, 2);
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.IdempotencyKey).HasMaxLength(120).IsRequired();
            entity.HasIndex(e => e.EntryNumber).IsUnique();
            entity.HasIndex(e => e.IdempotencyKey).IsUnique();
            entity.HasIndex(e => new { e.BranchId, e.EntryDate });
        });

        modelBuilder.Entity<JournalLine>(entity =>
        {
            entity.ToTable("journal_lines");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.AccountCode).HasMaxLength(30).IsRequired();
            entity.Property(e => e.AccountName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Debit).HasPrecision(18, 2);
            entity.Property(e => e.Credit).HasPrecision(18, 2);
            entity.Property(e => e.Description).HasMaxLength(300);
            entity.HasIndex(e => e.AccountCode);
            entity.HasOne(e => e.JournalEntry)
                .WithMany(j => j.Lines)
                .HasForeignKey(e => e.JournalEntryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FiscalPeriod>(entity =>
        {
            entity.ToTable("fiscal_periods");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.HasIndex(e => new { e.OrganizationId, e.Year, e.Month }).IsUnique();
        });

        modelBuilder.Entity<FinanceSequenceCounter>(entity =>
        {
            entity.ToTable("sequence_counters");
            entity.HasKey(e => new { e.OrganizationId, e.Prefix, e.Year });
            entity.Property(e => e.Prefix).HasMaxLength(10);
        });
    }
}

public sealed class FinanceModuleDbContextFactory : IDesignTimeDbContextFactory<FinanceModuleDbContext>
{
    public FinanceModuleDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<FinanceModuleDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=PatientManagementDb;Username=postgres;Password=postgres;Port=5432;";
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", FinanceModuleDbContext.Schema));
        return new FinanceModuleDbContext(optionsBuilder.Options);
    }
}

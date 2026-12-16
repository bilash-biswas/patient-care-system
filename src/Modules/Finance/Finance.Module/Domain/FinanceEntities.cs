using HospitalErp.Modules.Finance.Contracts;
using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Finance.Module.Domain;

public sealed class GlAccount : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public string AccountCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string AccountType { get; set; } = "ASSET"; // ASSET, LIABILITY, EQUITY, REVENUE, EXPENSE
    public string NormalBalance { get; set; } = "DEBIT"; // DEBIT, CREDIT
    public bool IsActive { get; set; } = true;
}

public sealed class JournalEntry : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string EntryNumber { get; set; } = string.Empty;
    public DateOnly EntryDate { get; set; }
    public string SourceModule { get; set; } = "MANUAL";
    public Guid? SourceReferenceId { get; set; }
    public string Memo { get; set; } = string.Empty;
    public decimal TotalDebit { get; set; }
    public decimal TotalCredit { get; set; }
    public string Status { get; set; } = "POSTED"; // POSTED, REVERSED
    public string IdempotencyKey { get; set; } = string.Empty;
    public Guid? PostedByUserId { get; set; }
    public DateTime PostedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<JournalLine> Lines { get; set; } = new List<JournalLine>();

    public void MarkPosted()
    {
        RaiseDomainEvent(new JournalEntryPostedDomainEvent(Id, BranchId, EntryNumber, SourceModule, TotalDebit));
    }
}

public sealed class JournalLine : Entity
{
    public Guid JournalEntryId { get; set; }
    public Guid GlAccountId { get; set; }
    public string AccountCode { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public string? Description { get; set; }
    public Guid? DepartmentId { get; set; }

    public JournalEntry JournalEntry { get; set; } = null!;
}

public sealed class FiscalPeriod : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public string Status { get; set; } = "OPEN"; // OPEN, CLOSED
    public Guid? ClosedByUserId { get; set; }
    public DateTime? ClosedAtUtc { get; set; }
}

public sealed class FinanceSequenceCounter
{
    public Guid OrganizationId { get; set; }
    public string Prefix { get; set; } = "JE";
    public int Year { get; set; }
    public long LastValue { get; set; }
}

using HospitalErp.SharedKernel.Domain;
using HospitalErp.SharedKernel.Results;

namespace HospitalErp.Modules.Finance.Contracts;

public interface IFinanceModuleSeeder
{
    Task SeedAsync(CancellationToken ct = default);
}

public interface IFinanceGlApi
{
    Task<Result<JournalEntryDto>> PostJournalEntryAsync(PostJournalEntryCommand command, CancellationToken ct = default);
}

public sealed record JournalLineInput(
    string AccountCode,
    decimal Debit,
    decimal Credit,
    string? Description = null,
    Guid? DepartmentId = null);

public sealed record PostJournalEntryCommand(
    Guid OrganizationId,
    Guid BranchId,
    DateOnly EntryDate,
    string SourceModule, // BILLING, INSURANCE, PROCUREMENT, HR, ASSETS, MANUAL
    Guid? SourceReferenceId,
    string Memo,
    string IdempotencyKey,
    IReadOnlyList<JournalLineInput> Lines,
    Guid? PostedByUserId = null);

public sealed record GlAccountDto(
    Guid Id,
    Guid OrganizationId,
    string AccountCode,
    string Name,
    string AccountType, // ASSET, LIABILITY, EQUITY, REVENUE, EXPENSE
    string NormalBalance, // DEBIT, CREDIT
    bool IsActive);

public sealed record JournalLineDto(
    Guid Id,
    string AccountCode,
    string AccountName,
    decimal Debit,
    decimal Credit,
    string? Description,
    Guid? DepartmentId);

public sealed record JournalEntryDto(
    Guid Id,
    string EntryNumber,
    Guid BranchId,
    DateOnly EntryDate,
    string SourceModule,
    Guid? SourceReferenceId,
    string Memo,
    decimal TotalDebit,
    decimal TotalCredit,
    string Status,
    DateTime PostedAtUtc,
    IReadOnlyList<JournalLineDto> Lines);

public sealed record TrialBalanceRowDto(
    string AccountCode,
    string AccountName,
    string AccountType,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal NetBalance);

public sealed record TrialBalanceDto(
    DateOnly AsOfDate,
    decimal GrandTotalDebit,
    decimal GrandTotalCredit,
    bool IsBalanced,
    IReadOnlyList<TrialBalanceRowDto> Rows);

public sealed record IncomeStatementDto(
    DateOnly FromDate,
    DateOnly ToDate,
    decimal TotalRevenue,
    decimal TotalExpenses,
    decimal NetIncome,
    IReadOnlyList<TrialBalanceRowDto> RevenueLines,
    IReadOnlyList<TrialBalanceRowDto> ExpenseLines);

public sealed record FiscalPeriodDto(
    Guid Id,
    int Year,
    int Month,
    string Status,
    DateTime? ClosedAtUtc);

public sealed record JournalEntryPostedDomainEvent(
    Guid JournalEntryId,
    Guid BranchId,
    string EntryNumber,
    string SourceModule,
    decimal TotalAmount) : DomainEventBase;

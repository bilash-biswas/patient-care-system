using System.Text.Json;
using HospitalErp.Modules.Billing.Contracts;
using HospitalErp.Modules.Finance.Contracts;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Domain;
using Microsoft.Extensions.Logging;

namespace HospitalErp.Modules.Finance.Module.Services;

public sealed class FinanceInvoicePaidOutboxHandler : IOutboxEventHandler
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };
    private readonly IFinanceGlApi _glApi;
    private readonly ILogger<FinanceInvoicePaidOutboxHandler> _logger;

    public FinanceInvoicePaidOutboxHandler(IFinanceGlApi glApi, ILogger<FinanceInvoicePaidOutboxHandler> logger)
    {
        _glApi = glApi;
        _logger = logger;
    }

    public string EventType => nameof(InvoicePaidDomainEvent);

    public async Task HandleAsync(string payloadJson, CancellationToken ct = default)
    {
        var evt = JsonSerializer.Deserialize<InvoicePaidDomainEvent>(payloadJson, JsonOpts);
        if (evt == null || evt.TotalPaid <= 0m) return;

        var res = await _glApi.PostJournalEntryAsync(new PostJournalEntryCommand(
            OrganizationId: HttpExecutionContext.DefaultOrganizationId,
            BranchId: evt.BranchId,
            EntryDate: DateOnly.FromDateTime(evt.OccurredAtUtc),
            SourceModule: "BILLING",
            SourceReferenceId: evt.InvoiceId,
            Memo: $"Auto-posted Patient Revenue for Invoice {evt.InvoiceId:N}",
            IdempotencyKey: $"INV-PAID-GL-{evt.InvoiceId:N}",
            Lines: new[]
            {
                new JournalLineInput("1000", evt.TotalPaid, 0m, $"Cash/Card Collection Inv {evt.InvoiceId:N}"),
                new JournalLineInput("4010", 0m, evt.TotalPaid, $"Hospital Service Revenue Inv {evt.InvoiceId:N}")
            }), ct);

        if (res.IsFailure)
        {
            _logger.LogWarning("FinanceInvoicePaidOutboxHandler skipped or failed for Invoice {InvoiceId}: {Code} - {Message}",
                evt.InvoiceId, res.Error?.Code, res.Error?.Message);
        }
    }
}

using System.Text.Json;
using HospitalErp.Modules.Billing.Contracts;
using HospitalErp.Modules.Outpatient.Contracts;
using HospitalErp.SharedKernel.Domain;
using Microsoft.Extensions.Logging;

namespace HospitalErp.Modules.Outpatient.Module.Services;

public sealed class OpdInvoicePaidOutboxHandler : IOutboxEventHandler
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };
    private readonly IOpdAppointmentApi _opdApi;
    private readonly ILogger<OpdInvoicePaidOutboxHandler> _logger;

    public OpdInvoicePaidOutboxHandler(IOpdAppointmentApi opdApi, ILogger<OpdInvoicePaidOutboxHandler> logger)
    {
        _opdApi = opdApi;
        _logger = logger;
    }

    public string EventType => nameof(InvoicePaidDomainEvent);

    public async Task HandleAsync(string payloadJson, CancellationToken ct = default)
    {
        var evt = JsonSerializer.Deserialize<InvoicePaidDomainEvent>(payloadJson, JsonOpts);
        if (evt?.AppointmentId == null) return;

        var confirmed = await _opdApi.ConfirmPaidAppointmentAsync(evt.AppointmentId.Value, ct);
        if (confirmed)
        {
            _logger.LogInformation(
                "Auto-confirmed prepaid OPD Appointment {AppointmentId} after Invoice {InvoiceId} settled.",
                evt.AppointmentId.Value, evt.InvoiceId);
        }
    }
}

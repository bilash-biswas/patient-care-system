namespace HospitalErp.SharedKernel.Domain;

/// <summary>
/// Plug-in async subscriber invoked by the Transactional Outbox processor.
/// Keeps cross-module event reactions decoupled without module-to-module assembly references.
/// </summary>
public interface IOutboxEventHandler
{
    string EventType { get; }
    Task HandleAsync(string payloadJson, CancellationToken ct = default);
}

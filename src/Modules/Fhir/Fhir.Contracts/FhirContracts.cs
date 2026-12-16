namespace HospitalErp.Modules.Fhir.Contracts;

public interface IFhirR4Exporter
{
    object BuildCapabilityStatement(string baseUrl);
    Task<object?> ExportPatientAsync(Guid patientId, CancellationToken ct = default);
    Task<object> SearchPatientByMrnAsync(string mrn, CancellationToken ct = default);
    Task<object> ExportAllergiesBundleAsync(Guid patientId, CancellationToken ct = default);
    Task<object> ExportEncountersBundleAsync(Guid patientId, CancellationToken ct = default);
    Task<object> ExportObservationsBundleAsync(Guid patientId, CancellationToken ct = default);
    Task<object> ExportMedicationRequestsBundleAsync(Guid patientId, CancellationToken ct = default);
    Task<object> ExportDiagnosticReportsBundleAsync(Guid patientId, CancellationToken ct = default);
    Task<object?> ExportPatientEverythingBundleAsync(Guid patientId, CancellationToken ct = default);
}

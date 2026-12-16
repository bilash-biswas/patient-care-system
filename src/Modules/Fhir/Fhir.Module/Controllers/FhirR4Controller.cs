using System.Text.Json;
using System.Text.Json.Serialization;
using HospitalErp.Modules.Audit.Contracts;
using HospitalErp.Modules.Fhir.Contracts;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace HospitalErp.Modules.Fhir.Module.Controllers;

[ApiController]
[Route("fhir/r4")]
public sealed class FhirR4Controller : ControllerBase
{
    private const string FhirJsonMime = "application/fhir+json";

    private static readonly JsonSerializerOptions FhirJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false
    };

    private readonly IFhirR4Exporter _exporter;
    private readonly IPhiAccessLogger _phiLogger;
    private readonly IExecutionContext _executionContext;

    public FhirR4Controller(
        IFhirR4Exporter exporter,
        IPhiAccessLogger phiLogger,
        IExecutionContext executionContext)
    {
        _exporter = exporter;
        _phiLogger = phiLogger;
        _executionContext = executionContext;
    }

    [HttpGet("metadata")]
    [AllowAnonymous]
    public IActionResult GetCapabilityStatement()
    {
        var baseUrl = $"{Request.Scheme}://{Request.Host}/fhir/r4";
        return FhirOk(_exporter.BuildCapabilityStatement(baseUrl));
    }

    [HttpGet("Patient/{id:guid}")]
    [HasPermission(Permissions.Fhir.ResourceRead)]
    public async Task<IActionResult> GetPatient(Guid id, CancellationToken ct = default)
    {
        var resource = await _exporter.ExportPatientAsync(id, ct);
        if (resource == null) return FhirNotFound($"Patient/{id} not found.");

        await LogPhiExportAsync(id, "FhirPatient", id.ToString(), ct);
        return FhirOk(resource);
    }

    [HttpGet("Patient")]
    [HasPermission(Permissions.Fhir.ResourceRead)]
    public async Task<IActionResult> SearchPatient([FromQuery] string? identifier = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(identifier))
            return FhirBadRequest("Query parameter 'identifier' (MRN) is required.");

        var mrn = identifier.Contains('|') ? identifier.Split('|').Last() : identifier;
        var bundle = await _exporter.SearchPatientByMrnAsync(mrn.Trim(), ct);
        return FhirOk(bundle);
    }

    [HttpGet("AllergyIntolerance")]
    [HasPermission(Permissions.Fhir.ResourceRead)]
    public async Task<IActionResult> GetAllergies([FromQuery] Guid patient, CancellationToken ct = default)
    {
        await LogPhiExportAsync(patient, "FhirAllergyIntolerance", null, ct);
        return FhirOk(await _exporter.ExportAllergiesBundleAsync(patient, ct));
    }

    [HttpGet("Encounter")]
    [HasPermission(Permissions.Fhir.ResourceRead)]
    public async Task<IActionResult> GetEncounters([FromQuery] Guid patient, CancellationToken ct = default)
    {
        await LogPhiExportAsync(patient, "FhirEncounter", null, ct);
        return FhirOk(await _exporter.ExportEncountersBundleAsync(patient, ct));
    }

    [HttpGet("Observation")]
    [HasPermission(Permissions.Fhir.ResourceRead)]
    public async Task<IActionResult> GetObservations([FromQuery] Guid patient, CancellationToken ct = default)
    {
        await LogPhiExportAsync(patient, "FhirObservation", null, ct);
        return FhirOk(await _exporter.ExportObservationsBundleAsync(patient, ct));
    }

    [HttpGet("MedicationRequest")]
    [HasPermission(Permissions.Fhir.ResourceRead)]
    public async Task<IActionResult> GetMedicationRequests([FromQuery] Guid patient, CancellationToken ct = default)
    {
        await LogPhiExportAsync(patient, "FhirMedicationRequest", null, ct);
        return FhirOk(await _exporter.ExportMedicationRequestsBundleAsync(patient, ct));
    }

    [HttpGet("DiagnosticReport")]
    [HasPermission(Permissions.Fhir.ResourceRead)]
    public async Task<IActionResult> GetDiagnosticReports([FromQuery] Guid patient, CancellationToken ct = default)
    {
        await LogPhiExportAsync(patient, "FhirDiagnosticReport", null, ct);
        return FhirOk(await _exporter.ExportDiagnosticReportsBundleAsync(patient, ct));
    }

    [HttpGet("Patient/{id:guid}/$everything")]
    [HasPermission(Permissions.Fhir.ResourceRead)]
    public async Task<IActionResult> GetPatientEverything(Guid id, CancellationToken ct = default)
    {
        var bundle = await _exporter.ExportPatientEverythingBundleAsync(id, ct);
        if (bundle == null) return FhirNotFound($"Patient/{id} not found.");

        await LogPhiExportAsync(id, "FhirPatientEverything", id.ToString(), ct);
        return FhirOk(bundle);
    }

    private Task LogPhiExportAsync(Guid patientId, string resourceType, string? resourceId, CancellationToken ct) =>
        _phiLogger.LogAccessAsync(new PhiAccessLogRequest(
            ActorUserId: _executionContext.UserId,
            OrganizationId: _executionContext.OrganizationId,
            BranchId: _executionContext.BranchId,
            PatientId: patientId,
            ResourceType: resourceType,
            ResourceId: resourceId,
            AccessType: "EXPORT",
            IpAddress: _executionContext.IpAddress,
            CorrelationId: _executionContext.CorrelationId), ct);

    private ContentResult FhirOk(object payload) =>
        Content(JsonSerializer.Serialize(payload, FhirJsonOptions), FhirJsonMime);

    private ContentResult FhirNotFound(string message) => new()
    {
        StatusCode = StatusCodes.Status404NotFound,
        ContentType = FhirJsonMime,
        Content = JsonSerializer.Serialize(new
        {
            resourceType = "OperationOutcome",
            issue = new[] { new { severity = "error", code = "not-found", diagnostics = message } }
        }, FhirJsonOptions)
    };

    private ContentResult FhirBadRequest(string message) => new()
    {
        StatusCode = StatusCodes.Status400BadRequest,
        ContentType = FhirJsonMime,
        Content = JsonSerializer.Serialize(new
        {
            resourceType = "OperationOutcome",
            issue = new[] { new { severity = "error", code = "required", diagnostics = message } }
        }, FhirJsonOptions)
    };
}

using HospitalErp.Modules.Clinical.Contracts;
using HospitalErp.Modules.Fhir.Contracts;
using HospitalErp.Modules.Laboratory.Contracts;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Modules.Radiology.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalErp.Modules.Fhir.Module.Services;

public sealed class FhirR4ExportService : IFhirR4Exporter
{
    private readonly IPatientQueryApi _patients;
    private readonly IEncounterQueryApi _encounters;
    private readonly IPrescriptionQueryApi _prescriptions;
    private readonly ILabQueryApi _lab;
    private readonly IRadiologyQueryApi _radiology;

    public FhirR4ExportService(
        IPatientQueryApi patients,
        IEncounterQueryApi encounters,
        IPrescriptionQueryApi prescriptions,
        ILabQueryApi lab,
        IRadiologyQueryApi radiology)
    {
        _patients = patients;
        _encounters = encounters;
        _prescriptions = prescriptions;
        _lab = lab;
        _radiology = radiology;
    }

    public object BuildCapabilityStatement(string baseUrl) => new
    {
        resourceType = "CapabilityStatement",
        id = "patientcare-hospital-erp-fhir-r4",
        status = "active",
        date = DateTime.UtcNow.ToString("O"),
        publisher = "PatientCare Health Network ERP",
        kind = "instance",
        fhirVersion = "4.0.1",
        format = new[] { "application/fhir+json", "json" },
        implementation = new
        {
            description = "PatientCare Hospital ERP HL7 FHIR R4 Interoperability Endpoint",
            url = baseUrl
        },
        rest = new[]
        {
            new
            {
                mode = "server",
                resource = new object[]
                {
                    new { type = "Patient", interaction = new[] { new { code = "read" }, new { code = "search-type" } }, operation = new[] { new { name = "everything", definition = "http://hl7.org/fhir/OperationDefinition/Patient-everything" } } },
                    new { type = "AllergyIntolerance", interaction = new[] { new { code = "search-type" } } },
                    new { type = "Encounter", interaction = new[] { new { code = "search-type" } } },
                    new { type = "Observation", interaction = new[] { new { code = "search-type" } } },
                    new { type = "MedicationRequest", interaction = new[] { new { code = "search-type" } } },
                    new { type = "DiagnosticReport", interaction = new[] { new { code = "search-type" } } }
                }
            }
        }
    };

    public async Task<object?> ExportPatientAsync(Guid patientId, CancellationToken ct = default)
    {
        var p = await _patients.GetByIdAsync(patientId, ct);
        return p == null ? null : MapPatient(p);
    }

    public async Task<object> SearchPatientByMrnAsync(string mrn, CancellationToken ct = default)
    {
        var p = await _patients.GetByMrnAsync(mrn, ct);
        var entries = p == null ? Array.Empty<object>() : new object[] { WrapEntry("Patient", p.Id.ToString(), MapPatient(p)) };
        return WrapBundle("searchset", entries);
    }

    public async Task<object> ExportAllergiesBundleAsync(Guid patientId, CancellationToken ct = default)
    {
        var list = await _patients.GetActiveAllergiesAsync(patientId, ct);
        var entries = list.Select(a => WrapEntry("AllergyIntolerance", a.Id.ToString(), MapAllergy(a))).ToList();
        return WrapBundle("searchset", entries);
    }

    public async Task<object> ExportEncountersBundleAsync(Guid patientId, CancellationToken ct = default)
    {
        var list = await _encounters.GetPatientEncountersAsync(patientId, ct);
        var entries = list.Select(e => WrapEntry("Encounter", e.Id.ToString(), MapEncounter(e))).ToList();
        return WrapBundle("searchset", entries);
    }

    public async Task<object> ExportObservationsBundleAsync(Guid patientId, CancellationToken ct = default)
    {
        var entries = await BuildObservationEntriesAsync(patientId, ct);
        return WrapBundle("searchset", entries);
    }

    public async Task<object> ExportMedicationRequestsBundleAsync(Guid patientId, CancellationToken ct = default)
    {
        var rxs = await _prescriptions.GetPatientPrescriptionsAsync(patientId, ct);
        var entries = new List<object>();
        foreach (var rx in rxs)
        {
            foreach (var item in rx.Items)
            {
                entries.Add(WrapEntry("MedicationRequest", item.Id.ToString(), MapMedicationRequest(rx, item)));
            }
        }
        return WrapBundle("searchset", entries);
    }

    public async Task<object> ExportDiagnosticReportsBundleAsync(Guid patientId, CancellationToken ct = default)
    {
        var entries = await BuildDiagnosticReportEntriesAsync(patientId, ct);
        return WrapBundle("searchset", entries);
    }

    public async Task<object?> ExportPatientEverythingBundleAsync(Guid patientId, CancellationToken ct = default)
    {
        var patient = await _patients.GetByIdAsync(patientId, ct);
        if (patient == null) return null;

        var entries = new List<object>
        {
            WrapEntry("Patient", patient.Id.ToString(), MapPatient(patient))
        };

        var allergies = await _patients.GetActiveAllergiesAsync(patientId, ct);
        entries.AddRange(allergies.Select(a => WrapEntry("AllergyIntolerance", a.Id.ToString(), MapAllergy(a))));

        var encounters = await _encounters.GetPatientEncountersAsync(patientId, ct);
        entries.AddRange(encounters.Select(e => WrapEntry("Encounter", e.Id.ToString(), MapEncounter(e))));

        entries.AddRange(await BuildObservationEntriesAsync(patientId, ct));

        var rxs = await _prescriptions.GetPatientPrescriptionsAsync(patientId, ct);
        foreach (var rx in rxs)
        {
            foreach (var item in rx.Items)
            {
                entries.Add(WrapEntry("MedicationRequest", item.Id.ToString(), MapMedicationRequest(rx, item)));
            }
        }

        entries.AddRange(await BuildDiagnosticReportEntriesAsync(patientId, ct));
        return WrapBundle("searchset", entries);
    }

    private async Task<List<object>> BuildObservationEntriesAsync(Guid patientId, CancellationToken ct)
    {
        var entries = new List<object>();

        // 1. Vital signs mapped to standard LOINC codes
        var vitals = await _encounters.GetPatientVitalsAsync(patientId, ct);
        foreach (var v in vitals)
        {
            if (v.Bmi.HasValue)
                entries.Add(WrapEntry("Observation", $"{v.Id}-bmi", MapVitalQuantityObservation(v, "bmi", "39156-5", "Body mass index (BMI)", v.Bmi.Value, "kg/m2")));
            if (v.TempC.HasValue)
                entries.Add(WrapEntry("Observation", $"{v.Id}-temp", MapVitalQuantityObservation(v, "temp", "8310-5", "Body temperature", v.TempC.Value, "Cel")));
            if (v.HeartRateBpm.HasValue)
                entries.Add(WrapEntry("Observation", $"{v.Id}-hr", MapVitalQuantityObservation(v, "hr", "8867-4", "Heart rate", v.HeartRateBpm.Value, "/min")));
            if (v.Spo2Pct.HasValue)
                entries.Add(WrapEntry("Observation", $"{v.Id}-spo2", MapVitalQuantityObservation(v, "spo2", "59408-5", "Oxygen saturation in Arterial blood by Pulse oximetry", v.Spo2Pct.Value, "%")));
            if (v.BpSystolic.HasValue && v.BpDiastolic.HasValue)
                entries.Add(WrapEntry("Observation", $"{v.Id}-bp", MapBloodPressureObservation(v)));
        }

        // 2. Laboratory result Observations
        var labOrders = await _lab.GetPatientLabOrdersAsync(patientId, ct);
        foreach (var order in labOrders)
        {
            foreach (var item in order.Items)
            {
                if (item.CurrentResult != null)
                {
                    entries.Add(WrapEntry("Observation", item.CurrentResult.Id.ToString(), MapLabObservation(order, item, item.CurrentResult)));
                }
            }
        }

        return entries;
    }

    private async Task<List<object>> BuildDiagnosticReportEntriesAsync(Guid patientId, CancellationToken ct)
    {
        var entries = new List<object>();

        var labOrders = await _lab.GetPatientLabOrdersAsync(patientId, ct);
        foreach (var order in labOrders)
        {
            entries.Add(WrapEntry("DiagnosticReport", order.Id.ToString(), MapLabDiagnosticReport(order)));
        }

        var radOrders = await _radiology.GetPatientOrdersAsync(patientId, ct);
        foreach (var order in radOrders)
        {
            entries.Add(WrapEntry("DiagnosticReport", order.Id.ToString(), MapRadiologyDiagnosticReport(order)));
        }

        return entries;
    }

    private static object MapPatient(PatientMpiDto p)
    {
        var telecom = new List<object>();
        if (!string.IsNullOrWhiteSpace(p.Phone)) telecom.Add(new { system = "phone", value = p.Phone, use = "mobile" });
        if (!string.IsNullOrWhiteSpace(p.Email)) telecom.Add(new { system = "email", value = p.Email });

        var given = string.IsNullOrWhiteSpace(p.MiddleName) ? new[] { p.FirstName } : new[] { p.FirstName, p.MiddleName };

        return new
        {
            resourceType = "Patient",
            id = p.Id.ToString(),
            active = !p.IsMerged,
            identifier = new[]
            {
                new { use = "usual", system = "urn:hospital-erp:mrn", value = p.Mrn }
            },
            name = new[]
            {
                new { use = "official", family = p.LastName, given }
            },
            telecom = telecom.Count > 0 ? telecom : null,
            gender = MapFhirGender(p.Gender),
            birthDate = p.DateOfBirth.ToString("yyyy-MM-dd"),
            deceasedBoolean = p.IsDeceased
        };
    }

    private static object MapAllergy(PatientAllergyDto a) => new
    {
        resourceType = "AllergyIntolerance",
        id = a.Id.ToString(),
        clinicalStatus = new { coding = new[] { new { system = "http://terminology.hl7.org/CodeSystem/allergyintolerance-clinical", code = a.IsActive ? "active" : "inactive" } } },
        verificationStatus = new { coding = new[] { new { system = "http://terminology.hl7.org/CodeSystem/allergyintolerance-verification", code = "confirmed" } } },
        category = new[] { a.AllergenType.Equals("FOOD", StringComparison.OrdinalIgnoreCase) ? "food" : "medication" },
        criticality = a.Severity is "SEVERE" or "ANAPHYLAXIS" ? "high" : "low",
        code = new { text = a.SubstanceName },
        patient = new { reference = $"Patient/{a.PatientId}" },
        recordedDate = a.CreatedAtUtc.ToString("O"),
        reaction = string.IsNullOrWhiteSpace(a.Reaction) ? null : new[]
        {
            new
            {
                manifestation = new[] { new { text = a.Reaction } },
                severity = a.Severity.Equals("MILD", StringComparison.OrdinalIgnoreCase) ? "mild"
                         : a.Severity.Equals("MODERATE", StringComparison.OrdinalIgnoreCase) ? "moderate" : "severe"
            }
        }
    };

    private static object MapEncounter(EncounterSummaryDto e)
    {
        var classCode = e.EncounterType switch
        {
            "IPD" => ("IMP", "inpatient encounter"),
            "ER" => ("EMER", "emergency"),
            _ => ("AMB", "ambulatory")
        };

        return new
        {
            resourceType = "Encounter",
            id = e.Id.ToString(),
            identifier = new[] { new { system = "urn:hospital-erp:encounter", value = e.EncounterNumber } },
            status = e.Status == "IN_PROGRESS" ? "in-progress" : "finished",
            @class = new { system = "http://terminology.hl7.org/CodeSystem/v3-ActCode", code = classCode.Item1, display = classCode.Item2 },
            subject = new { reference = $"Patient/{e.PatientId}" },
            period = new { start = e.StartedAtUtc.ToString("O"), end = e.EndedAtUtc?.ToString("O") }
        };
    }

    private static object MapVitalQuantityObservation(VitalsRecordDto v, string suffix, string loinc, string display, decimal val, string ucumUnit) => new
    {
        resourceType = "Observation",
        id = $"{v.Id}-{suffix}",
        status = "final",
        category = new[] { new { coding = new[] { new { system = "http://terminology.hl7.org/CodeSystem/observation-category", code = "vital-signs", display = "Vital Signs" } } } },
        code = new { coding = new[] { new { system = "http://loinc.org", code = loinc, display } }, text = display },
        subject = new { reference = $"Patient/{v.PatientId}" },
        encounter = new { reference = $"Encounter/{v.EncounterId}" },
        effectiveDateTime = v.RecordedAtUtc.ToString("O"),
        valueQuantity = new { value = val, unit = ucumUnit, system = "http://unitsofmeasure.org", code = ucumUnit }
    };

    private static object MapBloodPressureObservation(VitalsRecordDto v) => new
    {
        resourceType = "Observation",
        id = $"{v.Id}-bp",
        status = "final",
        category = new[] { new { coding = new[] { new { system = "http://terminology.hl7.org/CodeSystem/observation-category", code = "vital-signs", display = "Vital Signs" } } } },
        code = new { coding = new[] { new { system = "http://loinc.org", code = "85354-9", display = "Blood pressure panel" } } },
        subject = new { reference = $"Patient/{v.PatientId}" },
        encounter = new { reference = $"Encounter/{v.EncounterId}" },
        effectiveDateTime = v.RecordedAtUtc.ToString("O"),
        component = new object[]
        {
            new
            {
                code = new { coding = new[] { new { system = "http://loinc.org", code = "8480-6", display = "Systolic blood pressure" } } },
                valueQuantity = new { value = v.BpSystolic!.Value, unit = "mmHg", system = "http://unitsofmeasure.org", code = "mm[Hg]" }
            },
            new
            {
                code = new { coding = new[] { new { system = "http://loinc.org", code = "8462-4", display = "Diastolic blood pressure" } } },
                valueQuantity = new { value = v.BpDiastolic!.Value, unit = "mmHg", system = "http://unitsofmeasure.org", code = "mm[Hg]" }
            }
        }
    };

    private static object MapMedicationRequest(ClinicalPrescriptionDto rx, PrescriptionItemDto item) => new
    {
        resourceType = "MedicationRequest",
        id = item.Id.ToString(),
        identifier = new[] { new { system = "urn:hospital-erp:prescription", value = rx.PrescriptionNumber } },
        status = rx.Status == "CANCELLED" ? "cancelled" : rx.Status == "DISPENSED" ? "completed" : "active",
        intent = "order",
        medicationCodeableConcept = new { text = $"{item.MedicationName} {item.Dosage}".Trim() },
        subject = new { reference = $"Patient/{rx.PatientId}" },
        encounter = new { reference = $"Encounter/{rx.EncounterId}" },
        authoredOn = rx.IssuedAtUtc.ToString("O"),
        dosageInstruction = new[]
        {
            new { text = $"{item.Dosage} {item.Route} {item.Frequency} for {item.DurationDays} days. {item.Instructions}".Trim() }
        },
        dispenseRequest = new
        {
            quantity = new { value = item.QuantityPrescribed }
        }
    };

    private static object MapLabObservation(LabOrderDto order, LabOrderItemDto item, LabResultDto res) => new
    {
        resourceType = "Observation",
        id = res.Id.ToString(),
        status = res.IsVerified ? (res.Version > 1 ? "amended" : "final") : "preliminary",
        category = new[] { new { coding = new[] { new { system = "http://terminology.hl7.org/CodeSystem/observation-category", code = "laboratory", display = "Laboratory" } } } },
        code = new { coding = new[] { new { system = "urn:hospital-erp:lab-test", code = item.TestCode, display = item.TestName } }, text = item.TestName },
        subject = new { reference = $"Patient/{order.PatientId}" },
        encounter = order.EncounterId.HasValue ? new { reference = $"Encounter/{order.EncounterId}" } : null,
        effectiveDateTime = (res.VerifiedAtUtc ?? res.EnteredAtUtc).ToString("O"),
        valueQuantity = res.NumericValue.HasValue ? new { value = res.NumericValue.Value, unit = res.Unit } : null,
        valueString = !res.NumericValue.HasValue ? res.TextValue : null,
        interpretation = new[] { new { coding = new[] { new { system = "http://terminology.hl7.org/CodeSystem/v3-ObservationInterpretation", code = MapInterpretation(res.Flag) } } } },
        referenceRange = new[] { new { text = res.ReferenceRangeText } }
    };

    private static object MapLabDiagnosticReport(LabOrderDto order) => new
    {
        resourceType = "DiagnosticReport",
        id = order.Id.ToString(),
        identifier = new[] { new { system = "urn:hospital-erp:lab-order", value = order.OrderNumber } },
        status = order.Status == "VERIFIED" ? "final" : order.Status == "CANCELLED" ? "cancelled" : "preliminary",
        category = new[] { new { coding = new[] { new { system = "http://terminology.hl7.org/CodeSystem/v2-0074", code = "LAB", display = "Laboratory" } } } },
        code = new { text = string.Join(", ", order.Items.Select(i => i.TestName)) },
        subject = new { reference = $"Patient/{order.PatientId}" },
        encounter = order.EncounterId.HasValue ? new { reference = $"Encounter/{order.EncounterId}" } : null,
        effectiveDateTime = order.OrderedAtUtc.ToString("O"),
        result = order.Items.Where(i => i.CurrentResult != null)
            .Select(i => new { reference = $"Observation/{i.CurrentResult!.Id}", display = i.TestName }).ToList()
    };

    private static object MapRadiologyDiagnosticReport(RadiologyOrderDto order) => new
    {
        resourceType = "DiagnosticReport",
        id = order.Id.ToString(),
        identifier = new[]
        {
            new { system = "urn:hospital-erp:radiology-order", value = order.OrderNumber },
            new { system = "urn:dicom:accession", value = order.AccessionNumber }
        },
        status = order.CurrentReport?.Status switch
        {
            "FINALIZED" => "final",
            "AMENDED" => "amended",
            "DRAFT" => "preliminary",
            _ => "registered"
        },
        category = new[] { new { coding = new[] { new { system = "http://terminology.hl7.org/CodeSystem/v2-0074", code = "RAD", display = "Radiology" } } } },
        code = new { coding = new[] { new { system = "urn:hospital-erp:radiology-proc", code = order.ProcedureCode, display = order.ProcedureName } }, text = order.ProcedureName },
        subject = new { reference = $"Patient/{order.PatientId}" },
        encounter = order.EncounterId.HasValue ? new { reference = $"Encounter/{order.EncounterId}" } : null,
        effectiveDateTime = (order.CurrentReport?.FinalizedAtUtc ?? order.OrderedAtUtc).ToString("O"),
        imagingStudy = order.Study == null ? null : new[] { new { display = $"DICOM Study {order.Study.StudyInstanceUid} ({order.Study.ViewerUrl})" } },
        conclusion = order.CurrentReport?.Impression
    };

    private static string MapFhirGender(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "unknown";
        return raw.Trim().ToUpperInvariant() switch
        {
            "M" or "MALE" => "male",
            "F" or "FEMALE" => "female",
            "OTHER" => "other",
            _ => "unknown"
        };
    }

    private static string MapInterpretation(string flag) => flag.ToUpperInvariant() switch
    {
        "CRITICAL_HIGH" => "HH",
        "CRITICAL_LOW" => "LL",
        "HIGH" => "H",
        "LOW" => "L",
        "ABNORMAL" => "A",
        _ => "N"
    };

    private static object WrapEntry(string resourceType, string id, object resource) => new
    {
        fullUrl = $"urn:uuid:{resourceType}:{id}",
        resource
    };

    private static object WrapBundle(string type, IReadOnlyCollection<object> entries) => new
    {
        resourceType = "Bundle",
        id = Guid.CreateVersion7().ToString(),
        type,
        timestamp = DateTime.UtcNow.ToString("O"),
        total = entries.Count,
        entry = entries
    };
}

public static class FhirModuleRegistration
{
    public static IServiceCollection AddFhirModule(this IServiceCollection services)
    {
        services.AddScoped<IFhirR4Exporter, FhirR4ExportService>();
        return services;
    }
}

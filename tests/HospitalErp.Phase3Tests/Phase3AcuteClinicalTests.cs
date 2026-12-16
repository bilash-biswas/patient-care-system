using System.Text;
using System.Text.Json;
using HospitalErp.Infrastructure.Documents;
using HospitalErp.Modules.Audit.Contracts;
using HospitalErp.Modules.Billing.Module.Data;
using HospitalErp.Modules.Billing.Module.Services;
using HospitalErp.Modules.Clinical.Contracts;
using HospitalErp.Modules.Clinical.Module.Data;
using HospitalErp.Modules.Clinical.Module.Services;
using HospitalErp.Modules.Emergency.Contracts;
using HospitalErp.Modules.Emergency.Module.Data;
using HospitalErp.Modules.Emergency.Module.Services;
using HospitalErp.Modules.Fhir.Module.Controllers;
using HospitalErp.Modules.Fhir.Module.Services;
using HospitalErp.Modules.Ipd.Contracts;
using HospitalErp.Modules.Ipd.Module.Data;
using HospitalErp.Modules.Ipd.Module.Services;
using HospitalErp.Modules.Laboratory.Module.Data;
using HospitalErp.Modules.Laboratory.Module.Services;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Modules.Radiology.Contracts;
using HospitalErp.Modules.Radiology.Module.Data;
using HospitalErp.Modules.Radiology.Module.Services;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace HospitalErp.Phase3Tests;

public sealed class Phase3AcuteClinicalTests
{
    private static readonly Guid OrgId = HttpExecutionContext.DefaultOrganizationId;
    private static readonly Guid MainBranchId = IpdModuleSeeder.DefaultBranchId;
    private static readonly Guid DeptId = Guid.Parse("01900000-0000-7000-8000-000000000020");
    private static readonly Guid DoctorId = Guid.Parse("01900000-0000-7000-8000-000000000030");
    private static readonly Guid NurseId = Guid.Parse("01900000-0000-7000-8000-000000000035");
    private static readonly Guid RadiologistId = Guid.Parse("01900000-0000-7000-8000-000000000055");

    private static IExecutionContext CreateExecContext(Guid? userId = null)
    {
        var mock = new Mock<IExecutionContext>();
        mock.SetupGet(x => x.OrganizationId).Returns(OrgId);
        mock.SetupGet(x => x.BranchId).Returns(MainBranchId);
        mock.SetupGet(x => x.UserId).Returns(userId ?? DoctorId);
        mock.SetupGet(x => x.Role).Returns("SuperAdmin");
        mock.SetupGet(x => x.BypassBranchFilter).Returns(true);
        mock.SetupGet(x => x.CorrelationId).Returns("phase3-test");
        mock.SetupGet(x => x.IsAuthenticated).Returns(true);
        return mock.Object;
    }

    private static PatientMpiDto SamplePatient(Guid id) => new(
        id, OrgId, MainBranchId, null, "HSP-2026-000042", "John", "A", "Carter",
        new DateOnly(1985, 8, 22), "Male", "A+", "+15559999", "john.carter@example.com",
        null, null, "INSURANCE", false, false, null, DateTime.UtcNow);

    [Fact]
    public async Task Ipd_Admission_BedTransfer_eMar_NightlyIdempotentBilling_Discharge_AndQuestPdf()
    {
        var exec = CreateExecContext();
        await using var billingDb = new BillingModuleDbContext(new DbContextOptionsBuilder<BillingModuleDbContext>().UseInMemoryDatabase($"bill-ipd-{Guid.NewGuid()}").Options, exec);
        await using var ipdDb = new IpdModuleDbContext(new DbContextOptionsBuilder<IpdModuleDbContext>().UseInMemoryDatabase($"ipd-{Guid.NewGuid()}").Options, exec);

        await new BillingModuleSeeder(billingDb).SeedAsync();
        await new IpdModuleSeeder(ipdDb).SeedAsync();

        var billingSvc = new BillingChargeService(billingDb);
        var patientId = Guid.NewGuid();
        var encounterId = Guid.NewGuid();

        var patientApi = new Mock<IPatientQueryApi>();
        patientApi.Setup(p => p.GetByIdAsync(patientId, It.IsAny<CancellationToken>())).ReturnsAsync(SamplePatient(patientId));

        var ipdSvc = new IpdWorkflowService(ipdDb, patientApi.Object, billingSvc, NullLogger<IpdWorkflowService>.Instance);

        var genBed = await ipdDb.Beds.Include(b => b.Ward).FirstAsync(b => b.BedNumber == "GEN-101");
        var icuBed = await ipdDb.Beds.Include(b => b.Ward).FirstAsync(b => b.BedNumber == "ICU-01");

        // 1. Admit patient into GEN-101 ($120/day)
        var adm = await ipdSvc.AdmitPatientAsync(new AdmitPatientCommand(
            OrgId, MainBranchId, patientId, genBed.Id, DoctorId, DoctorId, encounterId, null, DeptId,
            "ELECTIVE", "Community-acquired pneumonia", DoctorId));

        Assert.True(adm.IsSuccess);
        Assert.StartsWith("ADM-", adm.Value!.AdmissionNumber);
        Assert.Equal("OCCUPIED", (await ipdDb.Beds.FindAsync(genBed.Id))!.Status);

        // Day-1 bed charge auto-posted ($120)
        var invDay1 = await billingSvc.GetEncounterInvoiceAsync(encounterId);
        Assert.NotNull(invDay1);
        Assert.Equal(120.00m, invDay1!.TotalAmount);

        // Duplicate active admission blocked
        var dup = await ipdSvc.AdmitPatientAsync(new AdmitPatientCommand(
            OrgId, MainBranchId, patientId, icuBed.Id, DoctorId, DoctorId, encounterId, null, DeptId, "EMERGENCY", "Dup"));
        Assert.Equal("patient_already_admitted", dup.Error!.Code);

        // Census reflects 1/4 General Ward occupied (25%)
        var census = await ipdSvc.GetCensusAsync(MainBranchId);
        var genCensus = census.First(c => c.WardCode == "WARD-GEN-M");
        Assert.Equal(4, genCensus.TotalBeds);
        Assert.Equal(1, genCensus.OccupiedBeds);
        Assert.Equal(25.0m, genCensus.OccupancyRatePct);

        // 2. Escalate & Transfer GEN-101 -> ICU-01 ($450/day)
        var transferred = await ipdSvc.TransferBedAsync(adm.Value.Id, icuBed.Id, "Hypoxia requiring ICU monitoring", NurseId);
        Assert.True(transferred.IsSuccess);
        Assert.Equal("CLEANING", (await ipdDb.Beds.FindAsync(genBed.Id))!.Status);
        Assert.Equal("OCCUPIED", (await ipdDb.Beds.FindAsync(icuBed.Id))!.Status);
        Assert.Equal(2, transferred.Value!.Transfers.Count);

        // Occupied bed cannot be manually switched to AVAILABLE
        var badStatus = await ipdSvc.UpdateBedStatusAsync(icuBed.Id, "AVAILABLE");
        Assert.Equal("bed_occupied", badStatus.Error!.Code);

        // Housekeeping clears GEN-101 -> AVAILABLE
        var cleaned = await ipdSvc.UpdateBedStatusAsync(genBed.Id, "AVAILABLE");
        Assert.True(cleaned.IsSuccess);
        Assert.Equal("AVAILABLE", cleaned.Value!.Status);

        // 3. eMAR + Shift Nursing Note
        var mar = await ipdSvc.RecordMarAsync(new RecordMarCommand(
            OrgId, MainBranchId, adm.Value.Id, null, "Ceftriaxone", "1g", "IV", DateTime.UtcNow, "GIVEN", NurseId, "Tolerated well"));
        Assert.True(mar.IsSuccess);
        Assert.NotNull(mar.Value!.AdministeredAtUtc);

        var note = await ipdSvc.AddNursingNoteAsync(adm.Value.Id, NurseId, "NIGHT", "HANDOVER", "SpO2 improved to 97% on 2L O2.");
        Assert.True(note.IsSuccess);

        // 4. Nightly bed billing job: today already billed (0 posted), tomorrow bills ICU $450 (1 posted), re-run tomorrow is idempotent (0 posted)!
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Assert.Equal(0, await ipdSvc.PostDailyBedChargesAsync(today));
        Assert.Equal(1, await ipdSvc.PostDailyBedChargesAsync(today.AddDays(1)));
        Assert.Equal(0, await ipdSvc.PostDailyBedChargesAsync(today.AddDays(1)));

        var invDay2 = await billingSvc.GetEncounterInvoiceAsync(encounterId);
        Assert.Equal(570.00m, invDay2!.TotalAmount); // $120 Day-1 Gen + $450 Day-2 ICU

        // 5. Discharge patient -> frees ICU-01 to CLEANING & renders QuestPDF Discharge Summary
        var discharged = await ipdSvc.DischargePatientAsync(new DischargePatientCommand(
            adm.Value.Id, DoctorId, "HOME", "Resolved bacterial pneumonia",
            "Completed IV antibiotics in ICU; transitioned to oral therapy.", "Amoxicillin-Clavulanate 875mg BID x5d", "Follow-up OPD in 7 days."));
        Assert.True(discharged.IsSuccess);
        Assert.Equal("DISCHARGED", discharged.Value!.Status);
        Assert.Equal("CLEANING", (await ipdDb.Beds.FindAsync(icuBed.Id))!.Status);

        var pdfBytes = new QuestPdfGenerator().RenderDischargeSummaryPdf(new DischargeSummaryPdfModel(
            "PatientCare Hospital Group", "Main Hospital", discharged.Value.AdmissionNumber,
            "John Carter", "HSP-2026-000042", "Dr. House", "ICU / ICU-01",
            discharged.Value.AdmittedAtUtc, discharged.Value.DischargedAtUtc!.Value,
            "HOME", discharged.Value.DischargeSummary!.FinalDiagnosis,
            discharged.Value.DischargeSummary.HospitalCourseSummary,
            discharged.Value.DischargeSummary.DischargeMedications,
            discharged.Value.DischargeSummary.FollowUpInstructions));
        Assert.True(pdfBytes.Length > 1000);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdfBytes, 0, 4));
    }

    [Fact]
    public async Task Emergency_UnknownTraumaArrival_EsiAcuitySorting_Identification_AndSeamlessIpdAdmission()
    {
        var exec = CreateExecContext();
        await using var billingDb = new BillingModuleDbContext(new DbContextOptionsBuilder<BillingModuleDbContext>().UseInMemoryDatabase($"bill-er-{Guid.NewGuid()}").Options, exec);
        await using var ipdDb = new IpdModuleDbContext(new DbContextOptionsBuilder<IpdModuleDbContext>().UseInMemoryDatabase($"ipd-er-{Guid.NewGuid()}").Options, exec);
        await using var erDb = new ErModuleDbContext(new DbContextOptionsBuilder<ErModuleDbContext>().UseInMemoryDatabase($"er-{Guid.NewGuid()}").Options, exec);

        await new BillingModuleSeeder(billingDb).SeedAsync();
        await new IpdModuleSeeder(ipdDb).SeedAsync();

        var billingSvc = new BillingChargeService(billingDb);
        var walkInPatientId = Guid.NewGuid();
        var traumaPatientId = Guid.NewGuid();

        var patientApi = new Mock<IPatientQueryApi>();
        patientApi.Setup(p => p.GetByIdAsync(walkInPatientId, It.IsAny<CancellationToken>())).ReturnsAsync(SamplePatient(walkInPatientId));
        patientApi.Setup(p => p.GetByIdAsync(traumaPatientId, It.IsAny<CancellationToken>())).ReturnsAsync(SamplePatient(traumaPatientId));

        var ipdSvc = new IpdWorkflowService(ipdDb, patientApi.Object, billingSvc, NullLogger<IpdWorkflowService>.Instance);
        var erSvc = new ErWorkflowService(erDb, patientApi.Object, billingSvc, ipdSvc);

        // 1. Walk-in minor ankle sprain arrives first (ESI 4)
        var walkIn = await erSvc.RegisterArrivalAsync(new RegisterErArrivalCommand(
            OrgId, MainBranchId, walkInPatientId, null, null, DeptId, "WALK_IN", "Right ankle sprain"));
        await erSvc.RecordTriageAsync(new RecordErTriageCommand(
            walkIn.Value!.Id, EsiLevel: 4, null, "FAST-TRACK-1", null, "Patent", "Clear", "Stable", 15, 36.8m, 78, 122, 78, 99m, 4, NurseId));

        // 2. Unconscious ambulance trauma arrives second as Unknown John Doe (ESI 1)
        var trauma = await erSvc.RegisterArrivalAsync(new RegisterErArrivalCommand(
            OrgId, MainBranchId, PatientId: null, TemporaryAlias: "JOHN-DOE-MVA", null, DeptId, "AMBULANCE", "Unconscious MVA trauma", "RESUS-1"));
        Assert.True(trauma.IsSuccess);
        Assert.True(trauma.Value!.IsUnknownPatient);

        await erSvc.RecordTriageAsync(new RecordErTriageCommand(
            trauma.Value.Id, EsiLevel: 1, "Polytrauma / GCS 7", "RESUS-1", DoctorId, "Intubated", "Assisted", "Hypotensive", 7, 36.1m, 128, 84, 52, 91m, 10, NurseId));

        // Live ER Tracking Board MUST sort ESI 1 trauma ahead of earlier ESI 4 walk-in!
        var board = await erSvc.GetTrackingBoardAsync(MainBranchId);
        Assert.Equal(2, board.TotalActive);
        Assert.Equal(1, board.Esi1Count);
        Assert.Equal(trauma.Value.Id, board.Visits[0].Id);
        Assert.Equal(walkIn.Value.Id, board.Visits[1].Id);

        // Cannot admit to IPD before linking unidentified patient to MPI
        var icuBed = await ipdDb.Beds.FirstAsync(b => b.BedNumber == "ICU-02");
        var blockedAdm = await erSvc.ExecuteDispositionAsync(new ExecuteErDispositionCommand(
            trauma.Value.Id, "ADMITTED_IPD", icuBed.Id, DoctorId, "Severe head trauma", DoctorId));
        Assert.Equal("patient_unidentified", blockedAdm.Error!.Code);

        // Identify patient in MPI & seamlessly admit from ER -> IPD ICU-02!
        var identified = await erSvc.LinkIdentifiedPatientAsync(trauma.Value.Id, traumaPatientId);
        Assert.True(identified.IsSuccess);
        Assert.False(identified.Value!.IsUnknownPatient);

        var admitted = await erSvc.ExecuteDispositionAsync(new ExecuteErDispositionCommand(
            trauma.Value.Id, "ADMITTED_IPD", icuBed.Id, DoctorId, "Severe polytrauma", DoctorId));
        Assert.True(admitted.IsSuccess);
        Assert.Equal("ADMITTED_IPD", admitted.Value!.Disposition);
        Assert.NotNull(admitted.Value.AdmittedIpdAdmissionId);

        var ipdAdm = await ipdSvc.GetAdmissionByIdAsync(admitted.Value.AdmittedIpdAdmissionId!.Value);
        Assert.NotNull(ipdAdm);
        Assert.Equal("EMERGENCY", ipdAdm!.AdmissionType);
        Assert.Equal(trauma.Value.Id, ipdAdm.ErVisitId);
        Assert.Equal("OCCUPIED", (await ipdDb.Beds.FindAsync(icuBed.Id))!.Status);
    }

    [Fact]
    public async Task Radiology_OrderAutoBilling_DicomOhifLink_CriticalFinding_ImmutableAddendum_AndQuestPdf()
    {
        var exec = CreateExecContext(RadiologistId);
        await using var billingDb = new BillingModuleDbContext(new DbContextOptionsBuilder<BillingModuleDbContext>().UseInMemoryDatabase($"bill-rad-{Guid.NewGuid()}").Options, exec);
        await using var radDb = new RadiologyModuleDbContext(new DbContextOptionsBuilder<RadiologyModuleDbContext>().UseInMemoryDatabase($"rad-{Guid.NewGuid()}").Options, exec);

        await new RadiologyModuleSeeder(radDb).SeedAsync();
        var billingSvc = new BillingChargeService(billingDb);

        var patientId = Guid.NewGuid();
        var encounterId = Guid.NewGuid();
        var patientApi = new Mock<IPatientQueryApi>();
        patientApi.Setup(p => p.GetByIdAsync(patientId, It.IsAny<CancellationToken>())).ReturnsAsync(SamplePatient(patientId));

        var radSvc = new RadiologyWorkflowService(radDb, patientApi.Object, billingSvc);
        var ctHead = await radDb.Procedures.FirstAsync(p => p.ProcedureCode == "RAD-CT-HEAD");

        // 1. Order STAT CT Head -> auto-generates RAD- & DICOM ACC- numbers + posts $280 charge
        var orderRes = await radSvc.CreateOrderAsync(new CreateRadiologyOrderCommand(
            OrgId, MainBranchId, patientId, encounterId, DoctorId, DeptId, ctHead.Id, "STAT", "Acute focal neurological deficit"));
        Assert.True(orderRes.IsSuccess);
        Assert.StartsWith("RAD-", orderRes.Value!.OrderNumber);
        Assert.StartsWith("ACC-", orderRes.Value.AccessionNumber);

        var inv = await billingSvc.GetEncounterInvoiceAsync(encounterId);
        Assert.Equal(280.00m, inv!.TotalAmount);

        // 2. Attach Orthanc DICOM StudyInstanceUID -> builds OHIF viewer URL
        var uid = "1.2.826.0.1.3680043.8.498.1234567890";
        var withStudy = await radSvc.AttachDicomStudyAsync(new AttachDicomStudyCommand(
            orderRes.Value.Id, uid, "orthanc-study-abc", "CT", SeriesCount: 3, InstanceCount: 184, NurseId));
        Assert.True(withStudy.IsSuccess);
        Assert.Equal("STUDY_ACQUIRED", withStudy.Value!.Status);
        Assert.Contains(uid, withStudy.Value.Study!.ViewerUrl);

        // 3. Draft & Finalize Critical Finding report
        var draft = await radSvc.SaveDraftReportAsync(orderRes.Value.Id,
            "Hyperdense collection in right frontoparietal convexity measuring 1.4 cm with 4 mm midline shift.",
            "Acute right subdural hematoma with mild midline shift.",
            isCriticalFinding: true, RadiologistId);
        Assert.True(draft.IsSuccess);

        var finalized = await radSvc.FinalizeReportAsync(orderRes.Value.Id, RadiologistId);
        Assert.True(finalized.IsSuccess);
        Assert.Equal("FINALIZED", finalized.Value!.Status);

        var trackedReport = await radDb.Reports.FirstAsync(r => r.Id == finalized.Value.Id);
        Assert.Contains(trackedReport.DomainEvents, e => e is RadiologyReportFinalizedDomainEvent);
        Assert.Contains(trackedReport.DomainEvents, e => e is CriticalRadiologyFindingDomainEvent);

        // Direct edit after finalization must be blocked
        var editBlocked = await radSvc.SaveDraftReportAsync(orderRes.Value.Id, "Overwrite", "Overwrite", false, RadiologistId);
        Assert.Equal("report_finalized", editBlocked.Error!.Code);

        // Versioned addendum creates v2 and keeps v1 in audit history
        var addendum = await radSvc.AddReportAddendumAsync(orderRes.Value.Id,
            trackedReport.Findings + " Neurosurgeon Dr. Strange notified verbally at 22:15 UTC.",
            trackedReport.Impression, isCriticalFinding: true, "Critical result verbal communication documented", RadiologistId);
        Assert.True(addendum.IsSuccess);
        Assert.Equal(2, addendum.Value!.Version);
        Assert.Equal("AMENDED", addendum.Value.Status);

        // QuestPDF Radiology Report
        var pdfBytes = new QuestPdfGenerator().RenderRadiologyReportPdf(new RadiologyReportPdfModel(
            "PatientCare Hospital Group", "Main Hospital", orderRes.Value.OrderNumber, orderRes.Value.AccessionNumber,
            uid, "CT", ctHead.Name, "John Carter", "HSP-2026-000042",
            orderRes.Value.OrderedAtUtc, addendum.Value.FinalizedAtUtc, orderRes.Value.ClinicalIndication,
            addendum.Value.Findings, addendum.Value.Impression, true, "Dr. Radiologist"));
        Assert.True(pdfBytes.Length > 1000);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdfBytes, 0, 4));
    }

    [Fact]
    public async Task FhirR4_Metadata_AndPatientEverythingBundle_AggregatesAllClinicalDomainsAsFhirJson()
    {
        var exec = CreateExecContext();
        await using var billingDb = new BillingModuleDbContext(new DbContextOptionsBuilder<BillingModuleDbContext>().UseInMemoryDatabase($"bill-fhir-{Guid.NewGuid()}").Options, exec);
        await using var clinicalDb = new ClinicalModuleDbContext(new DbContextOptionsBuilder<ClinicalModuleDbContext>().UseInMemoryDatabase($"clin-fhir-{Guid.NewGuid()}").Options, exec);
        await using var labDb = new LabModuleDbContext(new DbContextOptionsBuilder<LabModuleDbContext>().UseInMemoryDatabase($"lab-fhir-{Guid.NewGuid()}").Options, exec);
        await using var radDb = new RadiologyModuleDbContext(new DbContextOptionsBuilder<RadiologyModuleDbContext>().UseInMemoryDatabase($"rad-fhir-{Guid.NewGuid()}").Options, exec);

        await new ClinicalModuleSeeder(clinicalDb).SeedAsync();
        await new LabModuleSeeder(labDb).SeedAsync();
        await new RadiologyModuleSeeder(radDb).SeedAsync();

        var billingSvc = new BillingChargeService(billingDb);
        var patientId = Guid.NewGuid();
        var patientApi = new Mock<IPatientQueryApi>();
        patientApi.Setup(p => p.GetByIdAsync(patientId, It.IsAny<CancellationToken>())).ReturnsAsync(SamplePatient(patientId));
        patientApi.Setup(p => p.GetActiveAllergiesAsync(patientId, It.IsAny<CancellationToken>())).ReturnsAsync(new[]
        {
            new PatientAllergyDto(Guid.NewGuid(), patientId, "DRUG", "Penicillin", "SEVERE", "Hives", true, DateTime.UtcNow)
        });

        var clinicalSvc = new ClinicalWorkflowService(clinicalDb, patientApi.Object);
        var labSvc = new LabWorkflowService(labDb, patientApi.Object, billingSvc);
        var radSvc = new RadiologyWorkflowService(radDb, patientApi.Object, billingSvc);

        // Seed 1 Encounter + Vitals + Prescription + Verified Lab + Finalized Radiology
        var enc = await clinicalSvc.OpenEncounterAsync(new OpenEncounterCommand(OrgId, MainBranchId, patientId, null, null, DeptId, DoctorId, "OPD"));
        await clinicalSvc.RecordVitalsAsync(new RecordVitalsCommand(OrgId, MainBranchId, enc.Value!.Id, NurseId, 178m, 79m, 37.0m, 72, 16, 124, 80, 98m, 1, 4));
        await clinicalSvc.IssuePrescriptionAsync(new IssuePrescriptionCommand(OrgId, MainBranchId, enc.Value.Id, DoctorId, null,
            new[] { new CreatePrescriptionItemInput(null, "Metformin 500mg", "500mg", "ORAL", "BID", 30, 60, "With food") }));

        var glucose = await labDb.TestCatalog.FirstAsync(t => t.TestCode == "LAB-GLUCOSE-F");
        var labOrd = await labSvc.CreateOrderAsync(new CreateLabOrderCommand(OrgId, MainBranchId, patientId, enc.Value.Id, DoctorId, DeptId, "ROUTINE", "Diabetes screen", new[] { glucose.Id }));
        await labSvc.EnterResultAsync(labOrd.Value!.Items[0].Id, 145m, null, null, NurseId);
        await labSvc.VerifyResultAsync(labOrd.Value.Items[0].Id, DoctorId);

        var cxr = await radDb.Procedures.FirstAsync(p => p.ProcedureCode == "RAD-CXR-PA");
        var radOrd = await radSvc.CreateOrderAsync(new CreateRadiologyOrderCommand(OrgId, MainBranchId, patientId, enc.Value.Id, DoctorId, DeptId, cxr.Id, "ROUTINE", "Cough"));
        await radSvc.SaveDraftReportAsync(radOrd.Value!.Id, "Lungs clear.", "No acute cardiopulmonary process.", false, RadiologistId);
        await radSvc.FinalizeReportAsync(radOrd.Value.Id, RadiologistId);

        var fhirExporter = new FhirR4ExportService(patientApi.Object, clinicalSvc, clinicalSvc, labSvc, radSvc);
        var phiLogger = new Mock<IPhiAccessLogger>();
        var controller = new FhirR4Controller(fhirExporter, phiLogger.Object, exec)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        controller.HttpContext.Request.Scheme = "https";
        controller.HttpContext.Request.Host = new HostString("erp.hospital.local");

        // 1. Metadata CapabilityStatement
        var metaRes = controller.GetCapabilityStatement() as ContentResult;
        Assert.NotNull(metaRes);
        Assert.Equal("application/fhir+json", metaRes!.ContentType);
        using (var metaDoc = JsonDocument.Parse(metaRes.Content!))
        {
            Assert.Equal("CapabilityStatement", metaDoc.RootElement.GetProperty("resourceType").GetString());
            Assert.Equal("4.0.1", metaDoc.RootElement.GetProperty("fhirVersion").GetString());
        }

        // 2. Patient/{id}/$everything Bundle
        var everythingRes = await controller.GetPatientEverything(patientId) as ContentResult;
        Assert.NotNull(everythingRes);
        Assert.Equal("application/fhir+json", everythingRes!.ContentType);

        using var bundleDoc = JsonDocument.Parse(everythingRes.Content!);
        Assert.Equal("Bundle", bundleDoc.RootElement.GetProperty("resourceType").GetString());
        var entries = bundleDoc.RootElement.GetProperty("entry").EnumerateArray().ToList();
        var resourceTypes = entries.Select(e => e.GetProperty("resource").GetProperty("resourceType").GetString()!).ToList();

        Assert.Contains("Patient", resourceTypes);
        Assert.Contains("AllergyIntolerance", resourceTypes);
        Assert.Contains("Encounter", resourceTypes);
        Assert.Contains("Observation", resourceTypes); // Vitals + Lab Glucose
        Assert.Contains("MedicationRequest", resourceTypes);
        Assert.Equal(2, resourceTypes.Count(t => t == "DiagnosticReport")); // Lab + Radiology

        phiLogger.Verify(l => l.LogAccessAsync(It.Is<PhiAccessLogRequest>(r => r.AccessType == "EXPORT" && r.PatientId == patientId), It.IsAny<CancellationToken>()), Times.Once);
    }
}

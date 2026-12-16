using HospitalErp.Infrastructure.Documents;
using HospitalErp.Modules.Billing.Contracts;
using HospitalErp.Modules.Billing.Module.Controllers;
using HospitalErp.Modules.Billing.Module.Data;
using HospitalErp.Modules.Billing.Module.Domain;
using HospitalErp.Modules.Billing.Module.Services;
using HospitalErp.Modules.Clinical.Contracts;
using HospitalErp.Modules.Clinical.Module.Data;
using HospitalErp.Modules.Clinical.Module.Services;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Modules.Laboratory.Contracts;
using HospitalErp.Modules.Laboratory.Module.Data;
using HospitalErp.Modules.Laboratory.Module.Services;
using HospitalErp.Modules.Outpatient.Contracts;
using HospitalErp.Modules.Outpatient.Module.Data;
using HospitalErp.Modules.Outpatient.Module.Domain;
using HospitalErp.Modules.Outpatient.Module.Hubs;
using HospitalErp.Modules.Outpatient.Module.Services;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Modules.Pharmacy.Contracts;
using HospitalErp.Modules.Pharmacy.Module.Data;
using HospitalErp.Modules.Pharmacy.Module.Services;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace HospitalErp.Phase2Tests;

public sealed class Phase2CoreHimsTests
{
    private static readonly Guid OrgId = HttpExecutionContext.DefaultOrganizationId;
    private static readonly Guid MainBranchId = Guid.Parse("01900000-0000-7000-8000-000000000010");
    private static readonly Guid DeptId = Guid.Parse("01900000-0000-7000-8000-000000000020");
    private static readonly Guid DoctorStaffId = Guid.Parse("01900000-0000-7000-8000-000000000030");
    private static readonly Guid CashierUserId = Guid.Parse("01900000-0000-7000-8000-000000000040");
    private static readonly Guid PathologistUserId = Guid.Parse("01900000-0000-7000-8000-000000000050");

    private static IExecutionContext CreateExecContext(Guid? branchId = null, Guid? userId = null, string role = "SuperAdmin")
    {
        var mock = new Mock<IExecutionContext>();
        mock.SetupGet(x => x.OrganizationId).Returns(OrgId);
        mock.SetupGet(x => x.BranchId).Returns(branchId ?? MainBranchId);
        mock.SetupGet(x => x.UserId).Returns(userId ?? CashierUserId);
        mock.SetupGet(x => x.Role).Returns(role);
        mock.SetupGet(x => x.BypassBranchFilter).Returns(role == "SuperAdmin");
        mock.SetupGet(x => x.CorrelationId).Returns("test-corr-id");
        mock.SetupGet(x => x.IsAuthenticated).Returns(true);
        return mock.Object;
    }

    private static PatientMpiDto SamplePatient(Guid id, string gender = "Female") => new(
        id, OrgId, MainBranchId, null, "HSP-2026-000001", "Jane", null, "Doe",
        new DateOnly(1992, 5, 14), gender, "O+", "+15550101", "jane@example.com",
        null, null, "SELF", false, false, null, DateTime.UtcNow);

    [Fact]
    public async Task Opd_ScheduleSlots_LeaveBlocking_OverlapRejection_QueueCheckIn_AndAutoBilling()
    {
        var exec = CreateExecContext();
        var billingOpts = new DbContextOptionsBuilder<BillingModuleDbContext>()
            .UseInMemoryDatabase($"billing-{Guid.NewGuid()}").Options;
        var opdOpts = new DbContextOptionsBuilder<OpdModuleDbContext>()
            .UseInMemoryDatabase($"opd-{Guid.NewGuid()}").Options;

        await using var billingDb = new BillingModuleDbContext(billingOpts, exec);
        await using var opdDb = new OpdModuleDbContext(opdOpts, exec);

        await new BillingModuleSeeder(billingDb).SeedAsync();
        var billingService = new BillingChargeService(billingDb);

        var patientId = Guid.NewGuid();
        var patientApi = new Mock<IPatientQueryApi>();
        patientApi.Setup(p => p.GetByIdAsync(patientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(SamplePatient(patientId));

        var broadcaster = new Mock<IOpdQueueBroadcaster>();
        var opdService = new OpdWorkflowService(opdDb, patientApi.Object, billingService, broadcaster.Object);

        // Next Monday
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var daysUntilMonday = ((int)DayOfWeek.Monday - (int)today.DayOfWeek + 7) % 7;
        var nextMonday = today.AddDays(daysUntilMonday == 0 ? 7 : daysUntilMonday);

        opdDb.DoctorSchedules.Add(new DoctorSchedule
        {
            OrganizationId = OrgId,
            BranchId = MainBranchId,
            DoctorStaffId = DoctorStaffId,
            DepartmentId = DeptId,
            DayOfWeek = (int)DayOfWeek.Monday,
            StartTime = new TimeOnly(9, 0),
            EndTime = new TimeOnly(10, 0),
            SlotDurationMinutes = 30,
            IsActive = true
        });
        await opdDb.SaveChangesAsync();

        var slotsBefore = await opdService.GetAvailableSlotsAsync(MainBranchId, DoctorStaffId, nextMonday);
        Assert.Equal(2, slotsBefore.Count);
        Assert.All(slotsBefore, s => Assert.True(s.IsAvailable));

        // Book first slot (09:00-09:30)
        var booked = await opdService.BookAppointmentAsync(new BookOpdAppointmentCommand(
            OrgId, MainBranchId, patientId, DoctorStaffId, DeptId, nextMonday,
            new TimeOnly(9, 0), new TimeOnly(9, 30), "NEW", "Annual checkup"));

        Assert.True(booked.IsSuccess);
        Assert.NotNull(booked.Value!.InvoiceId);

        // Verify Billing auto-posted $50 consultation charge
        var invoice = await billingDb.Invoices.Include(i => i.Lines).FirstAsync(i => i.Id == booked.Value.InvoiceId);
        Assert.Equal(50.00m, invoice.TotalAmount);
        Assert.Single(invoice.Lines);
        Assert.Equal("OPD", invoice.Lines.First().SourceModule);

        // Overlapping slot (09:15-09:45) must fail
        var overlap = await opdService.BookAppointmentAsync(new BookOpdAppointmentCommand(
            OrgId, MainBranchId, patientId, DoctorStaffId, DeptId, nextMonday,
            new TimeOnly(9, 15), new TimeOnly(9, 45), "NEW", "Overlap test"));
        Assert.True(overlap.IsFailure);
        Assert.Equal("slot_conflict", overlap.Error!.Code);

        // Doctor leave blocks following Monday
        var followingMonday = nextMonday.AddDays(7);
        opdDb.DoctorLeaves.Add(new DoctorLeave
        {
            OrganizationId = OrgId,
            BranchId = MainBranchId,
            DoctorStaffId = DoctorStaffId,
            FromDate = followingMonday,
            ToDate = followingMonday,
            Reason = "Medical conference"
        });
        await opdDb.SaveChangesAsync();

        var leaveSlots = await opdService.GetAvailableSlotsAsync(MainBranchId, DoctorStaffId, followingMonday);
        Assert.Empty(leaveSlots);
        var onLeaveBook = await opdService.BookAppointmentAsync(new BookOpdAppointmentCommand(
            OrgId, MainBranchId, patientId, DoctorStaffId, DeptId, followingMonday,
            new TimeOnly(9, 0), new TimeOnly(9, 30), "NEW", "Blocked"));
        Assert.Equal("doctor_on_leave", onLeaveBook.Error!.Code);

        // Queue check-in & token call
        var checkIn = await opdService.CheckInAndIssueTokenAsync(new CheckInQueueCommand(
            OrgId, MainBranchId, DeptId, DoctorStaffId, patientId, booked.Value.Id, Priority: 2));
        Assert.True(checkIn.IsSuccess);
        Assert.Equal("OPD-001", checkIn.Value!.TokenNumber);

        var called = await opdService.CallTokenAsync(checkIn.Value.Id, "Room 101");
        Assert.True(called.IsSuccess);
        Assert.Equal("CALLED", called.Value!.Status);
        Assert.Equal("Room 101", called.Value.RoomLabel);

        var updatedAppt = await opdService.GetByIdAsync(booked.Value.Id);
        Assert.Equal("IN_CONSULTATION", updatedAppt!.Status);
        broadcaster.Verify(b => b.BroadcastTokenCalledAsync(It.IsAny<OpdQueueTokenDto>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Billing_BranchOverridePricing_IdempotentPayments_CashierShiftVariance_AndQuestPdf()
    {
        var exec = CreateExecContext();
        var billingOpts = new DbContextOptionsBuilder<BillingModuleDbContext>()
            .UseInMemoryDatabase($"billing-ctrl-{Guid.NewGuid()}").Options;

        await using var db = new BillingModuleDbContext(billingOpts, exec);
        await new BillingModuleSeeder(db).SeedAsync();

        // Add branch-specific override ($75 instead of org default $50)
        db.ChargeMasterItems.Add(new ChargeMasterItem
        {
            OrganizationId = OrgId,
            BranchId = MainBranchId,
            ItemCode = "OPD-CONSULT-GEN",
            Name = "General Physician OPD Consultation (Flagship Branch)",
            ServiceCategory = "CONSULTATION",
            UnitPrice = 75.00m,
            TaxRatePct = 0m,
            IsActive = true
        });
        await db.SaveChangesAsync();

        var chargeService = new BillingChargeService(db);
        var patientId = Guid.NewGuid();
        var encounterId = Guid.NewGuid();
        var invoiceId = await chargeService.PostChargeLineAsync(new PostChargeLineRequest(
            OrgId, MainBranchId, patientId, encounterId, null, DeptId,
            "OPD", encounterId, "OPD-CONSULT-GEN", "Flagship OPD Consult", 1m));

        var inv = await chargeService.GetEncounterInvoiceAsync(encounterId);
        Assert.NotNull(inv);
        Assert.Equal(75.00m, inv!.TotalAmount);

        var branchApi = new Mock<IBranchQueryApi>();
        branchApi.Setup(b => b.GetDefaultBranchIdAsync(It.IsAny<CancellationToken>())).ReturnsAsync(MainBranchId);
        branchApi.Setup(b => b.GetBranchByIdAsync(MainBranchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BranchSummaryDto(MainBranchId, OrgId, "MAIN", "Main Hospital", null, null, null, null, true));

        var patientApi = new Mock<IPatientQueryApi>();
        patientApi.Setup(p => p.GetByIdAsync(patientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(SamplePatient(patientId));

        var pdfGen = new QuestPdfGenerator();
        var controller = new BillingV1Controller(db, chargeService, branchApi.Object, patientApi.Object, pdfGen, exec)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        // Open cashier shift with $100 float
        var shiftRes = await controller.OpenShift(new OpenCashierShiftDto { BranchId = MainBranchId, OpeningFloat = 100.00m }) as OkObjectResult;
        Assert.NotNull(shiftRes);
        var shift = await db.CashierShifts.FirstAsync();

        // Partial payment ($30) with idempotency key + duplicate replay
        controller.HttpContext.Request.Headers["Idempotency-Key"] = "PAY-KEY-001";
        await controller.CollectPayment(invoiceId, new CollectPaymentDto { Amount = 30.00m, PaymentMethod = "CASH", CashierShiftId = shift.Id });
        await controller.CollectPayment(invoiceId, new CollectPaymentDto { Amount = 30.00m, PaymentMethod = "CASH", CashierShiftId = shift.Id });

        var afterPartial = await db.Invoices.Include(i => i.Payments).FirstAsync(i => i.Id == invoiceId);
        Assert.Single(afterPartial.Payments);
        Assert.Equal(30.00m, afterPartial.PaidAmount);
        Assert.Equal(45.00m, afterPartial.BalanceDue);
        Assert.Equal("PARTIALLY_PAID", afterPartial.Status);

        // Pay remaining $45
        controller.HttpContext.Request.Headers["Idempotency-Key"] = "PAY-KEY-002";
        await controller.CollectPayment(invoiceId, new CollectPaymentDto { Amount = 45.00m, PaymentMethod = "CASH", CashierShiftId = shift.Id });

        var afterFull = await db.Invoices.Include(i => i.Payments).FirstAsync(i => i.Id == invoiceId);
        Assert.Equal("PAID", afterFull.Status);
        Assert.Equal(0m, afterFull.BalanceDue);

        // Close cashier shift: expected = 100 + 30 + 45 = 175, counted = 170 => variance = -5
        await controller.CloseShift(shift.Id, new CloseCashierShiftDto { CountedCash = 170.00m });
        var closedShift = await db.CashierShifts.FirstAsync(s => s.Id == shift.Id);
        Assert.Equal("CLOSED", closedShift.Status);
        Assert.Equal(175.00m, closedShift.ExpectedCash);
        Assert.Equal(-5.00m, closedShift.Variance);

        // QuestPDF invoice rendering
        var pdfRes = await controller.DownloadInvoicePdf(invoiceId) as FileContentResult;
        Assert.NotNull(pdfRes);
        Assert.Equal("application/pdf", pdfRes!.ContentType);
        Assert.True(pdfRes.FileContents.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdfRes.FileContents, 0, 4));
    }

    [Fact]
    public async Task Clinical_VitalsBmi_ImmutableSignedSoapNote_Addendum_Icd10_AllergyRx_AndQuestPdf()
    {
        var exec = CreateExecContext();
        var clinicalOpts = new DbContextOptionsBuilder<ClinicalModuleDbContext>()
            .UseInMemoryDatabase($"clinical-{Guid.NewGuid()}").Options;

        await using var db = new ClinicalModuleDbContext(clinicalOpts, exec);
        await new ClinicalModuleSeeder(db).SeedAsync();

        var patientId = Guid.NewGuid();
        var patientApi = new Mock<IPatientQueryApi>();
        patientApi.Setup(p => p.GetByIdAsync(patientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(SamplePatient(patientId));
        patientApi.Setup(p => p.GetActiveAllergiesAsync(patientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new PatientAllergyDto(Guid.NewGuid(), patientId, "DRUG", "Amoxicillin", "SEVERE", "Anaphylaxis", true, DateTime.UtcNow)
            });

        var svc = new ClinicalWorkflowService(db, patientApi.Object);
        var encRes = await svc.OpenEncounterAsync(new OpenEncounterCommand(OrgId, MainBranchId, patientId, null, null, DeptId, DoctorStaffId, "OPD"));
        Assert.True(encRes.IsSuccess);
        Assert.StartsWith("ENC-", encRes.Value!.EncounterNumber);

        // Vitals BMI auto-calculation (81kg / 1.8m^2 = 25.0)
        var vitals = await svc.RecordVitalsAsync(new RecordVitalsCommand(
            OrgId, MainBranchId, encRes.Value.Id, CashierUserId, 180m, 81m, 37.2m, 76, 16, 120, 80, 99m, 2, 4));
        Assert.True(vitals.IsSuccess);
        Assert.Equal(25.0m, vitals.Value!.Bmi);

        // SOAP note lifecycle: create -> edit draft -> sign -> edit blocked -> addendum allowed
        var note = await svc.CreateNoteAsync(OrgId, MainBranchId, encRes.Value.Id, DoctorStaffId, "SOAP", "Cough x3d", "Clear lungs", "URI", "Rest");
        Assert.True(note.IsSuccess);

        var updated = await svc.UpdateNoteAsync(note.Value!.Id, "Cough x4d", "Clear lungs", "Acute URI", "Rest + fluids");
        Assert.True(updated.IsSuccess);

        var signed = await svc.SignNoteAsync(note.Value.Id, DoctorStaffId);
        Assert.True(signed.IsSuccess);
        Assert.True(signed.Value!.IsSigned);

        var editAfterSign = await svc.UpdateNoteAsync(note.Value.Id, "Tamper", null, null, null);
        Assert.True(editAfterSign.IsFailure);
        Assert.Equal("note_signed", editAfterSign.Error!.Code);

        var addendum = await svc.AddAddendumAsync(note.Value.Id, DoctorStaffId, "Patient advised return if fever > 39C.");
        Assert.True(addendum.IsSuccess);

        // ICD-10 diagnosis coding
        var diagOk = await svc.AddDiagnosisAsync(encRes.Value.Id, "J06.9", "PRIMARY", "Mild symptoms");
        Assert.True(diagOk.IsSuccess);
        var diagBad = await svc.AddDiagnosisAsync(encRes.Value.Id, "ZZZ.999", "PRIMARY", null);
        Assert.Equal("invalid_icd10", diagBad.Error!.Code);

        // e-Rx with automatic allergy warning detection
        var rxRes = await svc.IssuePrescriptionAsync(new IssuePrescriptionCommand(
            OrgId, MainBranchId, encRes.Value.Id, DoctorStaffId, "Take after meals",
            new[]
            {
                new CreatePrescriptionItemInput(null, "Amoxicillin 500mg Capsule", "500mg", "ORAL", "TID", 5, 15, "Check allergy"),
                new CreatePrescriptionItemInput(null, "Paracetamol 500mg Tablet", "500mg", "ORAL", "PRN", 5, 10, "For fever")
            }));
        Assert.True(rxRes.IsSuccess);
        Assert.Single(rxRes.Value!.AllergyWarnings);
        Assert.Equal("Amoxicillin", rxRes.Value.AllergyWarnings[0].AllergenSubstance);

        // QuestPDF prescription rendering
        var pdfBytes = new QuestPdfGenerator().RenderPrescriptionPdf(new PrescriptionPdfModel(
            "PatientCare Hospital Group", "Main Hospital", rxRes.Value.Prescription.PrescriptionNumber,
            DateTime.UtcNow, "Jane Doe", "HSP-2026-000001", "Dr. Smith",
            rxRes.Value.Prescription.Items.Select(i => new PrescriptionPdfItem(
                i.MedicationName, i.Dosage, i.Route, i.Frequency, i.DurationDays, i.QuantityPrescribed, i.Instructions)).ToList(),
            rxRes.Value.Prescription.Notes));
        Assert.True(pdfBytes.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdfBytes, 0, 4));
    }

    [Fact]
    public async Task Pharmacy_FefoMultiBatch_SkipsExpired_SevereAllergyGuard_AutoBilling_AndAlerts()
    {
        var exec = CreateExecContext();
        var billingOpts = new DbContextOptionsBuilder<BillingModuleDbContext>()
            .UseInMemoryDatabase($"billing-rx-{Guid.NewGuid()}").Options;
        var pharmacyOpts = new DbContextOptionsBuilder<PharmacyModuleDbContext>()
            .UseInMemoryDatabase($"pharmacy-{Guid.NewGuid()}").Options;

        await using var billingDb = new BillingModuleDbContext(billingOpts, exec);
        await using var pharmacyDb = new PharmacyModuleDbContext(pharmacyOpts, exec);

        await new PharmacyModuleSeeder(pharmacyDb).SeedAsync();
        var billingService = new BillingChargeService(billingDb);

        var patientId = Guid.NewGuid();
        var rxId = Guid.NewGuid();
        var encounterId = Guid.NewGuid();

        var patientApi = new Mock<IPatientQueryApi>();
        patientApi.Setup(p => p.GetActiveAllergiesAsync(patientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new PatientAllergyDto(Guid.NewGuid(), patientId, "DRUG", "Amoxicillin", "SEVERE", "Rash/Anaphylaxis", true, DateTime.UtcNow)
            });

        var rxApi = new Mock<IPrescriptionQueryApi>();
        rxApi.Setup(r => r.MarkDispensedAsync(rxId, true, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var svc = new FefoPharmacyService(pharmacyDb, patientApi.Object, billingService, rxApi.Object, NullLogger<FefoPharmacyService>.Instance);

        var para = await svc.GetByCodeAsync(OrgId, "PARA-500");
        var amox = await svc.GetByCodeAsync(OrgId, "AMOX-500");
        Assert.NotNull(para);
        Assert.NotNull(amox);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Receive 3 batches: expired (100), near-expiry (10 @ $0.25), later-expiry (50 @ $0.30)
        await svc.ReceiveBatchAsync(new ReceiveDrugBatchCommand(OrgId, MainBranchId, para!.Id, "MAIN_PHARMACY", "B-EXPIRED", today.AddDays(-5), 100m, 0.10m, 0.20m));
        await svc.ReceiveBatchAsync(new ReceiveDrugBatchCommand(OrgId, MainBranchId, para.Id, "MAIN_PHARMACY", "B-SOON", today.AddDays(15), 10m, 0.12m, 0.25m));
        await svc.ReceiveBatchAsync(new ReceiveDrugBatchCommand(OrgId, MainBranchId, para.Id, "MAIN_PHARMACY", "B-LATER", today.AddDays(180), 50m, 0.15m, 0.30m));
        await svc.ReceiveBatchAsync(new ReceiveDrugBatchCommand(OrgId, MainBranchId, amox!.Id, "MAIN_PHARMACY", "B-AMOX", today.AddDays(90), 30m, 0.40m, 0.85m));

        // Dispense 15 units of Paracetamol => MUST take 10 from B-SOON + 5 from B-LATER, skipping B-EXPIRED!
        var dispensed = await svc.DispenseFefoAsync(new DispenseFefoCommand(
            OrgId, MainBranchId, patientId, rxId, encounterId, DeptId, CashierUserId, "DSP-IDEMP-1", "MAIN_PHARMACY",
            new[] { new DispenseLineInput(para.Id, 15m) }));

        Assert.True(dispensed.IsSuccess);
        Assert.Equal(2, dispensed.Value!.Items.Count);
        Assert.Equal("B-SOON", dispensed.Value.Items[0].BatchNumber);
        Assert.Equal(10m, dispensed.Value.Items[0].QuantityDispensed);
        Assert.Equal("B-LATER", dispensed.Value.Items[1].BatchNumber);
        Assert.Equal(5m, dispensed.Value.Items[1].QuantityDispensed);
        Assert.Equal(4.00m, dispensed.Value.TotalAmount); // 10*0.25 + 5*0.30

        // Idempotent replay must not deduct again
        var replay = await svc.DispenseFefoAsync(new DispenseFefoCommand(
            OrgId, MainBranchId, patientId, rxId, encounterId, DeptId, CashierUserId, "DSP-IDEMP-1", "MAIN_PHARMACY",
            new[] { new DispenseLineInput(para.Id, 15m) }));
        Assert.True(replay.IsSuccess);
        Assert.Equal(dispensed.Value.Id, replay.Value!.Id);

        var batches = await pharmacyDb.DrugBatches.Where(b => b.FormularyItemId == para.Id).ToDictionaryAsync(b => b.BatchNumber);
        Assert.Equal(100m, batches["B-EXPIRED"].QuantityOnHand);
        Assert.Equal(0m, batches["B-SOON"].QuantityOnHand);
        Assert.Equal(45m, batches["B-LATER"].QuantityOnHand);

        // Verify Billing auto-posted $4.00 & Rx marked dispensed
        var encInv = await billingService.GetEncounterInvoiceAsync(encounterId);
        Assert.NotNull(encInv);
        Assert.Equal(4.00m, encInv!.TotalAmount);
        rxApi.Verify(r => r.MarkDispensedAsync(rxId, true, It.IsAny<CancellationToken>()), Times.Once);

        // Severe allergy blocks Amoxicillin without clinical override
        var blocked = await svc.DispenseFefoAsync(new DispenseFefoCommand(
            OrgId, MainBranchId, patientId, null, encounterId, DeptId, CashierUserId, "DSP-AMOX-1", "MAIN_PHARMACY",
            new[] { new DispenseLineInput(amox.Id, 5m) }, OverrideAllergyWarning: false));
        Assert.True(blocked.IsFailure);
        Assert.Equal("severe_allergy_blocked", blocked.Error!.Code);

        // Alerts detect expired B-EXPIRED and low-stock PARA-500 (45 <= 100 reorder level)
        var alerts = await svc.GetAlertsAsync(MainBranchId, expiryWarningDays: 30);
        Assert.True(alerts.ExpiredCount >= 1);
        Assert.True(alerts.LowStockCount >= 1);
    }

    [Fact]
    public async Task Laboratory_OrderAutoBilling_SampleTracking_AgeSexAutoFlagging_CriticalEvent_AndVersionedAmendment()
    {
        var exec = CreateExecContext();
        var billingOpts = new DbContextOptionsBuilder<BillingModuleDbContext>()
            .UseInMemoryDatabase($"billing-lab-{Guid.NewGuid()}").Options;
        var labOpts = new DbContextOptionsBuilder<LabModuleDbContext>()
            .UseInMemoryDatabase($"lab-{Guid.NewGuid()}").Options;

        await using var billingDb = new BillingModuleDbContext(billingOpts, exec);
        await using var labDb = new LabModuleDbContext(labOpts, exec);

        await new BillingModuleSeeder(billingDb).SeedAsync();
        await new LabModuleSeeder(labDb).SeedAsync();

        var billingService = new BillingChargeService(billingDb);
        var patientId = Guid.NewGuid();
        var encounterId = Guid.NewGuid();

        var patientApi = new Mock<IPatientQueryApi>();
        patientApi.Setup(p => p.GetByIdAsync(patientId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(SamplePatient(patientId, gender: "Female"));

        var labSvc = new LabWorkflowService(labDb, patientApi.Object, billingService);
        var hgb = await labDb.TestCatalog.FirstAsync(t => t.TestCode == "LAB-HGB");
        var potassium = await labDb.TestCatalog.FirstAsync(t => t.TestCode == "LAB-K");

        // Create STAT order for Hemoglobin + Serum Potassium
        var orderRes = await labSvc.CreateOrderAsync(new CreateLabOrderCommand(
            OrgId, MainBranchId, patientId, encounterId, DoctorStaffId, DeptId, "STAT", "Suspected hyperkalemia",
            new[] { hgb.Id, potassium.Id }));

        Assert.True(orderRes.IsSuccess);
        Assert.StartsWith("LAB-", orderRes.Value!.OrderNumber);
        Assert.Equal(2, orderRes.Value.Items.Count);
        Assert.NotNull(orderRes.Value.InvoiceId);

        // Verify Billing auto-posted $25 (LAB-CBC tariff) + $20 (LAB-K default) = $45
        var encInv = await billingService.GetEncounterInvoiceAsync(encounterId);
        Assert.NotNull(encInv);
        Assert.Equal(45.00m, encInv!.TotalAmount);

        // Sample collection & lab receipt
        var sample = await labSvc.CollectSampleAsync(OrgId, MainBranchId, orderRes.Value.Id, "BLOOD", CashierUserId);
        Assert.True(sample.IsSuccess);
        Assert.StartsWith("SMP-", sample.Value!.Barcode);

        var received = await labSvc.ReceiveOrRejectSampleAsync(sample.Value.Id, accepted: true, null, CashierUserId);
        Assert.True(received.IsSuccess);
        Assert.Equal("RECEIVED", received.Value!.Status);

        var hgbItem = orderRes.Value.Items.First(i => i.TestCode == "LAB-HGB");
        var kItem = orderRes.Value.Items.First(i => i.TestCode == "LAB-K");

        // Female Hgb 12.5 g/dL => NORMAL (Female range 12.0 - 15.5)
        var hgbRes = await labSvc.EnterResultAsync(hgbItem.Id, 12.5m, null, null, CashierUserId);
        Assert.True(hgbRes.IsSuccess);
        Assert.Equal("NORMAL", hgbRes.Value!.Flag);

        // Serum K+ 6.8 mmol/L => CRITICAL_HIGH (> 6.2)
        var kRes = await labSvc.EnterResultAsync(kItem.Id, 6.8m, null, null, CashierUserId);
        Assert.True(kRes.IsSuccess);
        Assert.Equal("CRITICAL_HIGH", kRes.Value!.Flag);

        // Verify K+ => raises both LabResultVerifiedDomainEvent AND CriticalLabValueDomainEvent
        var kVerified = await labSvc.VerifyResultAsync(kItem.Id, PathologistUserId);
        Assert.True(kVerified.IsSuccess);
        Assert.True(kVerified.Value!.IsVerified);

        var trackedResult = await labDb.LabResults.FirstAsync(r => r.Id == kVerified.Value.Id);
        Assert.Contains(trackedResult.DomainEvents, e => e is LabResultVerifiedDomainEvent);
        Assert.Contains(trackedResult.DomainEvents, e => e is CriticalLabValueDomainEvent);

        // Direct overwrite of verified result must be blocked
        var overwriteAttempt = await labSvc.EnterResultAsync(kItem.Id, 4.2m, null, null, CashierUserId);
        Assert.True(overwriteAttempt.IsFailure);
        Assert.Equal("result_verified", overwriteAttempt.Error!.Code);

        // Immutable versioned amendment by Pathologist creates v2 and preserves v1 history
        var amended = await labSvc.AmendVerifiedResultAsync(kItem.Id, 6.4m, null, null, "Repeat hemolysis-free sample verification", PathologistUserId);
        Assert.True(amended.IsSuccess);
        Assert.Equal(2, amended.Value!.Version);
        Assert.Equal("CRITICAL_HIGH", amended.Value.Flag);

        var allVersions = await labDb.LabResults.Where(r => r.LabOrderItemId == kItem.Id).OrderBy(r => r.Version).ToListAsync();
        Assert.Equal(2, allVersions.Count);
        Assert.False(allVersions[0].IsCurrent);
        Assert.True(allVersions[1].IsCurrent);

        // QuestPDF Lab Report rendering
        var pdfBytes = new QuestPdfGenerator().RenderLabReportPdf(new LabReportPdfModel(
            "PatientCare Hospital Group", "Main Hospital", orderRes.Value.OrderNumber,
            DateTime.UtcNow, DateTime.UtcNow, "Jane Doe", "HSP-2026-000001", "STAT",
            new[]
            {
                new LabReportPdfResultRow("Hemoglobin (Hgb)", "12.5", "g/dL", "12 - 15.5 g/dL", "NORMAL"),
                new LabReportPdfResultRow("Serum Potassium (K+)", "6.4", "mmol/L", "3.5 - 5.1 mmol/L", "CRITICAL_HIGH")
            }));
        Assert.True(pdfBytes.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdfBytes, 0, 4));
    }
}

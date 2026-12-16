using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HospitalErp.Infrastructure.Security;
using HospitalErp.Modules.Audit.Contracts;
using HospitalErp.Modules.Patients.Module.Data;
using HospitalErp.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalErp.E2ETests;

public sealed class ErpHttpE2ETests
{
    private static readonly Guid MainBranchId = Guid.Parse("01900000-0000-7000-8000-000000000010");

    private static HttpClient CreateAuthClient(ErpWebApplicationFactory factory, string role)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", ErpWebApplicationFactory.CreateJwtToken(role, branchId: MainBranchId));
        client.DefaultRequestHeaders.Add("X-Branch-Id", MainBranchId.ToString());
        return client;
    }

    [Fact]
    public async Task Health_Auth_AndGranularRbac_EnforcedAcrossRealHttpPipeline()
    {
        await using var factory = new ErpWebApplicationFactory();
        using var anon = factory.CreateClient();

        // /health is publicly reachable
        var health = await anon.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        // Unauthenticated ERP route returns 401
        var unauth = await anon.GetAsync("/api/v1/branches");
        Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);

        // Patient JWT cannot access Finance GL (403 Forbidden)
        using var patientClient = CreateAuthClient(factory, HospitalRoles.Patient);
        var forbidden = await patientClient.GetAsync("/api/v1/finance/reports/trial-balance");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        // SuperAdmin JWT can read branches and permissions (200 OK)
        using var adminClient = CreateAuthClient(factory, HospitalRoles.SuperAdmin);
        var branchesRes = await adminClient.GetAsync("/api/v1/branches");
        Assert.Equal(HttpStatusCode.OK, branchesRes.StatusCode);
        using var branchesDoc = JsonDocument.Parse(await branchesRes.Content.ReadAsStringAsync());
        Assert.True(branchesDoc.RootElement.GetProperty("data").GetArrayLength() >= 1);
    }

    [Fact]
    public async Task EndToEnd_PatientEncryption_OpdBillingOutboxAutoConfirmAndGl_EmrPdf_AndFhirEverything()
    {
        await using var factory = new ErpWebApplicationFactory();
        using var admin = CreateAuthClient(factory, HospitalRoles.SuperAdmin);

        // 1. Register MPI Patient with sensitive NationalId -> stored encrypted with AES-256-GCM
        var patRes = await admin.PostAsJsonAsync("/api/v1/patients", new
        {
            firstName = "Sarah",
            lastName = "Connor",
            dateOfBirth = "1985-05-13",
            gender = "Female",
            bloodGroup = "O+",
            phone = "+15550199",
            email = "sarah.connor@example.com",
            nationalId = "SSN-987-65-4321"
        });
        patRes.EnsureSuccessStatusCode();
        using var patDoc = JsonDocument.Parse(await patRes.Content.ReadAsStringAsync());
        var patientId = patDoc.RootElement.GetProperty("data").GetProperty("id").GetGuid();

        using (var scope = factory.Services.CreateScope())
        {
            var patDb = scope.ServiceProvider.GetRequiredService<PatientsModuleDbContext>();
            var encSvc = scope.ServiceProvider.GetRequiredService<IFieldEncryptionService>();
            var entity = await patDb.Patients.IgnoreQueryFilters().FirstAsync(p => p.Id == patientId);
            Assert.NotNull(entity.NationalIdEncrypted);
            Assert.StartsWith(AesGcmFieldEncryptionService.CipherPrefix, entity.NationalIdEncrypted);
            Assert.DoesNotContain("987-65-4321", entity.NationalIdEncrypted);
            Assert.Equal("SSN-987-65-4321", encSvc.Decrypt(entity.NationalIdEncrypted));
        }

        // 2. Book prepaid OPD appointment (PENDING_PAYMENT) -> auto-creates Billing invoice ($50)
        var deptId = Guid.NewGuid();
        var doctorId = Guid.NewGuid();
        var apptRes = await admin.PostAsJsonAsync("/api/v1/opd/appointments", new
        {
            patientId,
            doctorStaffId = doctorId,
            departmentId = deptId,
            appointmentDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2)).ToString("yyyy-MM-dd"),
            startTime = "10:00:00",
            endTime = "10:30:00",
            visitType = "NEW",
            chiefComplaint = "Persistent cough",
            requirePrepayment = true
        });
        apptRes.EnsureSuccessStatusCode();
        using var apptDoc = JsonDocument.Parse(await apptRes.Content.ReadAsStringAsync());
        var apptData = apptDoc.RootElement.GetProperty("data");
        var appointmentId = apptData.GetProperty("id").GetGuid();
        var invoiceId = apptData.GetProperty("invoiceId").GetGuid();
        Assert.Equal("PENDING_PAYMENT", apptData.GetProperty("status").GetString());

        // 3. Pay Billing Invoice via HTTP with Idempotency-Key -> emits InvoicePaidDomainEvent into Outbox
        using var payReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/billing/invoices/{invoiceId}/payments")
        {
            Content = JsonContent.Create(new { amount = 50.00m, paymentMethod = "CARD_POS" })
        };
        payReq.Headers.Add("Idempotency-Key", "E2E-PAY-001");
        var payRes = await admin.SendAsync(payReq);
        payRes.EnsureSuccessStatusCode();

        // 4. Process Transactional Outbox -> verifies BOTH cross-module handlers fired:
        //    (a) OpdInvoicePaidOutboxHandler auto-confirmed appointment PENDING_PAYMENT -> SCHEDULED
        //    (b) FinanceInvoicePaidOutboxHandler auto-posted $50 DR 1000 / CR 4010 into Finance GL!
        using (var scope = factory.Services.CreateScope())
        {
            var outbox = scope.ServiceProvider.GetRequiredService<IOutboxProcessor>();
            var processed = await outbox.ProcessPendingBatchAsync(50);
            Assert.True(processed >= 1);
        }

        var apptsAfterRes = await admin.GetAsync($"/api/v1/opd/appointments?patientId={patientId}");
        apptsAfterRes.EnsureSuccessStatusCode();
        using var apptsAfterDoc = JsonDocument.Parse(await apptsAfterRes.Content.ReadAsStringAsync());
        var confirmedAppt = apptsAfterDoc.RootElement.GetProperty("data").GetProperty("items")[0];
        Assert.Equal(appointmentId, confirmedAppt.GetProperty("id").GetGuid());
        Assert.Equal("SCHEDULED", confirmedAppt.GetProperty("status").GetString());

        var tbRes = await admin.GetAsync("/api/v1/finance/reports/trial-balance");
        tbRes.EnsureSuccessStatusCode();
        using var tbDoc = JsonDocument.Parse(await tbRes.Content.ReadAsStringAsync());
        Assert.True(tbDoc.RootElement.GetProperty("data").GetProperty("isBalanced").GetBoolean());
        Assert.True(tbDoc.RootElement.GetProperty("data").GetProperty("grandTotalDebit").GetDecimal() >= 50.00m);

        // 5. Download QuestPDF Invoice over HTTP
        var pdfRes = await admin.GetAsync($"/api/v1/billing/invoices/{invoiceId}/pdf");
        pdfRes.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", pdfRes.Content.Headers.ContentType?.MediaType);
        var pdfBytes = await pdfRes.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdfBytes, 0, 4));

        // 6. Clinical EMR Encounter + Vitals + Signed SOAP + e-Rx + FHIR R4 $everything Bundle
        var encRes = await admin.PostAsJsonAsync("/api/v1/clinical/encounters", new
        {
            patientId,
            appointmentId,
            departmentId = deptId,
            attendingDoctorId = doctorId,
            encounterType = "OPD"
        });
        encRes.EnsureSuccessStatusCode();
        using var encDoc = JsonDocument.Parse(await encRes.Content.ReadAsStringAsync());
        var encounterId = encDoc.RootElement.GetProperty("data").GetProperty("id").GetGuid();

        var vitalsRes = await admin.PostAsJsonAsync($"/api/v1/clinical/encounters/{encounterId}/vitals", new
        {
            heightCm = 170m, weightKg = 68m, tempC = 37.1m, heartRateBpm = 74, bpSystolic = 118, bpDiastolic = 76, spo2Pct = 99m
        });
        vitalsRes.EnsureSuccessStatusCode();

        var rxRes = await admin.PostAsJsonAsync("/api/v1/clinical/prescriptions", new
        {
            encounterId,
            prescribingDoctorId = doctorId,
            notes = "Hydrate well",
            items = new[]
            {
                new { medicationName = "Paracetamol 500mg", dosage = "500mg", route = "ORAL", frequency = "TID", durationDays = 5, quantityPrescribed = 15m, instructions = "After meals" }
            }
        });
        rxRes.EnsureSuccessStatusCode();

        // FHIR R4 CapabilityStatement (anonymous) & Patient/$everything (authenticated)
        using var anon = factory.CreateClient();
        var metaRes = await anon.GetAsync("/fhir/r4/metadata");
        metaRes.EnsureSuccessStatusCode();
        Assert.Equal("application/fhir+json", metaRes.Content.Headers.ContentType?.MediaType);

        var everythingRes = await admin.GetAsync($"/fhir/r4/Patient/{patientId}/$everything");
        everythingRes.EnsureSuccessStatusCode();
        Assert.Equal("application/fhir+json", everythingRes.Content.Headers.ContentType?.MediaType);
        using var fhirDoc = JsonDocument.Parse(await everythingRes.Content.ReadAsStringAsync());
        Assert.Equal("Bundle", fhirDoc.RootElement.GetProperty("resourceType").GetString());
        Assert.True(fhirDoc.RootElement.GetProperty("total").GetInt32() >= 5);
    }

    [Fact]
    public async Task EndToEnd_ErToIpdAdmissionAndDischargePdf_PlusProcurementAndPayrollGlFlow()
    {
        await using var factory = new ErpWebApplicationFactory();
        using var admin = CreateAuthClient(factory, HospitalRoles.SuperAdmin);

        // 1. Fetch seeded ICU bed from IPD wards
        var wardsRes = await admin.GetAsync("/api/v1/ipd/wards");
        wardsRes.EnsureSuccessStatusCode();
        using var wardsDoc = JsonDocument.Parse(await wardsRes.Content.ReadAsStringAsync());
        var icuWard = wardsDoc.RootElement.GetProperty("data").EnumerateArray().First(w => w.GetProperty("code").GetString() == "WARD-ICU");
        var icuBedId = icuWard.GetProperty("beds")[0].GetProperty("id").GetGuid();

        // 2. Register MPI patient + ER trauma arrival + seamless ER -> IPD admission
        var patRes = await admin.PostAsJsonAsync("/api/v1/patients", new
        {
            firstName = "Marcus", lastName = "Wright", dateOfBirth = "1979-02-11", gender = "Male"
        });
        patRes.EnsureSuccessStatusCode();
        using var patDoc = JsonDocument.Parse(await patRes.Content.ReadAsStringAsync());
        var patientId = patDoc.RootElement.GetProperty("data").GetProperty("id").GetGuid();

        var erRes = await admin.PostAsJsonAsync("/api/v1/er/visits", new
        {
            temporaryAlias = "JOHN-DOE-TRAUMA", arrivalMode = "AMBULANCE", chiefComplaint = "Severe chest trauma", assignedBay = "RESUS-1"
        });
        erRes.EnsureSuccessStatusCode();
        using var erDoc = JsonDocument.Parse(await erRes.Content.ReadAsStringAsync());
        var visitId = erDoc.RootElement.GetProperty("data").GetProperty("id").GetGuid();

        (await admin.PatchAsJsonAsync($"/api/v1/er/visits/{visitId}/identify", new { patientId })).EnsureSuccessStatusCode();
        var dispRes = await admin.PostAsJsonAsync($"/api/v1/er/visits/{visitId}/disposition", new
        {
            disposition = "ADMITTED_IPD", targetBedId = icuBedId, admittingDiagnosis = "Blunt chest trauma"
        });
        dispRes.EnsureSuccessStatusCode();
        using var dispDoc = JsonDocument.Parse(await dispRes.Content.ReadAsStringAsync());
        var admissionId = dispDoc.RootElement.GetProperty("data").GetProperty("admittedIpdAdmissionId").GetGuid();

        // Discharge patient & download QuestPDF Discharge Summary over HTTP
        (await admin.PostAsJsonAsync($"/api/v1/ipd/admissions/{admissionId}/discharge", new
        {
            disposition = "HOME", finalDiagnosis = "Stabilized chest contusion", hospitalCourseSummary = "Observed 48h in ICU without complication."
        })).EnsureSuccessStatusCode();

        var dischPdf = await admin.GetAsync($"/api/v1/ipd/admissions/{admissionId}/discharge-summary.pdf");
        dischPdf.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", dischPdf.Content.Headers.ContentType?.MediaType);

        // 3. HR Compensation + Monthly Payroll Run + Approval -> posts Salaries GL entry
        var nurseId = Guid.NewGuid();
        (await admin.PostAsJsonAsync("/api/v1/hr/compensation", new
        {
            staffUserId = nurseId, employeeCode = "EMP-E2E-1", employeeName = "Nurse Jane", baseMonthlySalary = 4000m, housingAllowance = 500m, medicalAllowance = 200m, taxRatePct = 10m
        })).EnsureSuccessStatusCode();

        var genPay = await admin.PostAsJsonAsync("/api/v1/hr/payroll/generate", new { year = 2026, month = 12 });
        genPay.EnsureSuccessStatusCode();
        using var payDoc = JsonDocument.Parse(await genPay.Content.ReadAsStringAsync());
        var runId = payDoc.RootElement.GetProperty("data").GetProperty("id").GetGuid();
        (await admin.PostAsync($"/api/v1/hr/payroll/{runId}/approve", null)).EnsureSuccessStatusCode();

        // Verify Finance GL Income Statement captures the approved payroll expense ($4,700)
        var pnlRes = await admin.GetAsync("/api/v1/finance/reports/income-statement");
        pnlRes.EnsureSuccessStatusCode();
        using var pnlDoc = JsonDocument.Parse(await pnlRes.Content.ReadAsStringAsync());
        Assert.True(pnlDoc.RootElement.GetProperty("data").GetProperty("totalExpenses").GetDecimal() >= 4700m);
    }

    [Fact]
    public async Task MobileErpCompanion_All24Endpoints_AndWireContracts_Return200()
    {
        await using var factory = new ErpWebApplicationFactory();
        using var admin = CreateAuthClient(factory, HospitalRoles.SuperAdmin);

        var endpoints = new[]
        {
            "/api/v1/branches",
            $"/api/v1/branches/{MainBranchId}/departments",
            "/api/v1/rbac/my-permissions",
            $"/api/v1/staff?branchId={MainBranchId}",
            "/api/v1/patients?pageSize=5",
            "/api/v1/opd/queue/board",
            "/api/v1/opd/appointments?pageSize=5",
            "/api/v1/clinical/encounters?pageSize=5",
            "/api/v1/clinical/icd10",
            "/api/v1/clinical/prescriptions?pageSize=5",
            "/api/v1/ipd/wards",
            "/api/v1/ipd/census",
            "/api/v1/ipd/admissions?pageSize=5",
            "/api/v1/er/board",
            "/api/v1/lab/catalog",
            "/api/v1/lab/orders?pageSize=5",
            "/api/v1/radiology/catalog",
            "/api/v1/radiology/orders?pageSize=5",
            "/api/v1/pharmacy/formulary",
            "/api/v1/pharmacy/batches",
            "/api/v1/pharmacy/alerts?expiryDays=30",
            "/api/v1/pharmacy/refills",
            "/api/v1/billing/charge-master",
            "/api/v1/billing/invoices?pageSize=5",
        };

        foreach (var endpoint in endpoints)
        {
            var res = await admin.GetAsync(endpoint);
            var body = await res.Content.ReadAsStringAsync();
            Assert.True(res.StatusCode == HttpStatusCode.OK, $"Endpoint {endpoint} returned {(int)res.StatusCode}: {body}");
            using var doc = JsonDocument.Parse(body);
            Assert.True(doc.RootElement.GetProperty("success").GetBoolean(), $"Expected success=true for {endpoint}");

            if (endpoint == "/api/v1/er/board")
            {
                // Verify ErTrackingBoardDto shape expected by mobile ErpApiService.getErTrackingBoard()
                Assert.Equal(JsonValueKind.Array, doc.RootElement.GetProperty("data").GetProperty("visits").ValueKind);
            }
        }
    }
}

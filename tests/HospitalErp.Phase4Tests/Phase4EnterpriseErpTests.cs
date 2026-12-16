using HospitalErp.Modules.Assets.Contracts;
using HospitalErp.Modules.Assets.Module.Data;
using HospitalErp.Modules.Assets.Module.Services;
using HospitalErp.Modules.Finance.Contracts;
using HospitalErp.Modules.Finance.Module.Data;
using HospitalErp.Modules.Finance.Module.Services;
using HospitalErp.Modules.Hr.Module.Data;
using HospitalErp.Modules.Hr.Module.Domain;
using HospitalErp.Modules.Hr.Module.Services;
using HospitalErp.Modules.Insurance.Module.Data;
using HospitalErp.Modules.Insurance.Module.Domain;
using HospitalErp.Modules.Insurance.Module.Services;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Modules.Procurement.Module.Data;
using HospitalErp.Modules.Procurement.Module.Services;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace HospitalErp.Phase4Tests;

public sealed class Phase4EnterpriseErpTests
{
    private static readonly Guid OrgId = HttpExecutionContext.DefaultOrganizationId;
    private static readonly Guid MainBranchId = Guid.Parse("01900000-0000-7000-8000-000000000010");
    private static readonly Guid DeptId = Guid.Parse("01900000-0000-7000-8000-000000000020");
    private static readonly Guid AdminUserId = Guid.Parse("01900000-0000-7000-8000-000000000099");

    private static IExecutionContext CreateExecContext()
    {
        var mock = new Mock<IExecutionContext>();
        mock.SetupGet(x => x.OrganizationId).Returns(OrgId);
        mock.SetupGet(x => x.BranchId).Returns(MainBranchId);
        mock.SetupGet(x => x.UserId).Returns(AdminUserId);
        mock.SetupGet(x => x.Role).Returns("SuperAdmin");
        mock.SetupGet(x => x.BypassBranchFilter).Returns(true);
        mock.SetupGet(x => x.CorrelationId).Returns("phase4-test");
        mock.SetupGet(x => x.IsAuthenticated).Returns(true);
        return mock.Object;
    }

    private static PatientMpiDto SamplePatient(Guid id) => new(
        id, OrgId, MainBranchId, null, "HSP-2026-000777", "Elena", null, "Rostova",
        new DateOnly(1988, 3, 10), "Female", "B+", "+15551234", "elena@example.com",
        null, null, "INSURANCE", false, false, null, DateTime.UtcNow);

    [Fact]
    public async Task FinanceGl_EnforcesDoubleEntry_Idempotency_PeriodClose_TrialBalance_AndIncomeStatement()
    {
        var exec = CreateExecContext();
        await using var finDb = new FinanceModuleDbContext(new DbContextOptionsBuilder<FinanceModuleDbContext>().UseInMemoryDatabase($"fin-{Guid.NewGuid()}").Options, exec);
        await new FinanceModuleSeeder(finDb).SeedAsync();
        var gl = new FinanceGlService(finDb);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // 1. Unbalanced journal MUST fail
        var unbalanced = await gl.PostJournalEntryAsync(new PostJournalEntryCommand(
            OrgId, MainBranchId, today, "MANUAL", null, "Bad entry", "JE-BAD-1",
            new[] { new JournalLineInput("1000", 500m, 0m), new JournalLineInput("4010", 0m, 450m) }, AdminUserId));
        Assert.Equal("unbalanced_journal", unbalanced.Error!.Code);

        // 2. Balanced OPD revenue journal + idempotency replay
        var rev = await gl.PostJournalEntryAsync(new PostJournalEntryCommand(
            OrgId, MainBranchId, today, "BILLING", null, "Daily OPD collections", "JE-REV-1",
            new[] { new JournalLineInput("1000", 1200m, 0m), new JournalLineInput("4010", 0m, 1200m) }, AdminUserId));
        var revReplay = await gl.PostJournalEntryAsync(new PostJournalEntryCommand(
            OrgId, MainBranchId, today, "BILLING", null, "Daily OPD collections", "JE-REV-1",
            new[] { new JournalLineInput("1000", 1200m, 0m), new JournalLineInput("4010", 0m, 1200m) }, AdminUserId));
        Assert.True(rev.IsSuccess);
        Assert.Equal(rev.Value!.Id, revReplay.Value!.Id);

        // 3. Balanced expense journal
        var exp = await gl.PostJournalEntryAsync(new PostJournalEntryCommand(
            OrgId, MainBranchId, today, "MANUAL", null, "Consumables expense", "JE-EXP-1",
            new[] { new JournalLineInput("5010", 400m, 0m), new JournalLineInput("1000", 0m, 400m) }, AdminUserId));
        Assert.True(exp.IsSuccess);

        // 4. Trial Balance & Income Statement (Net Income = 1200 - 400 = 800)
        var tb = await gl.GetTrialBalanceAsync(OrgId, MainBranchId, today);
        Assert.True(tb.IsBalanced);
        Assert.Equal(1600m, tb.GrandTotalDebit);
        Assert.Equal(1600m, tb.GrandTotalCredit);

        var pnl = await gl.GetIncomeStatementAsync(OrgId, MainBranchId, today.AddDays(-1), today);
        Assert.Equal(1200m, pnl.TotalRevenue);
        Assert.Equal(400m, pnl.TotalExpenses);
        Assert.Equal(800m, pnl.NetIncome);

        // 5. Close fiscal period -> subsequent posting in that month is blocked!
        await gl.CloseFiscalPeriodAsync(OrgId, today.Year, today.Month, AdminUserId);
        var closedPost = await gl.PostJournalEntryAsync(new PostJournalEntryCommand(
            OrgId, MainBranchId, today, "MANUAL", null, "Late entry", "JE-LATE-1",
            new[] { new JournalLineInput("1000", 50m, 0m), new JournalLineInput("4010", 0m, 50m) }, AdminUserId));
        Assert.Equal("period_closed", closedPost.Error!.Code);
    }

    [Fact]
    public async Task Insurance_PreAuth_CoPayClaimSubmission_TpaSettlement_PostsBalancedGlJournals()
    {
        var exec = CreateExecContext();
        await using var finDb = new FinanceModuleDbContext(new DbContextOptionsBuilder<FinanceModuleDbContext>().UseInMemoryDatabase($"fin-ins-{Guid.NewGuid()}").Options, exec);
        await using var insDb = new InsuranceModuleDbContext(new DbContextOptionsBuilder<InsuranceModuleDbContext>().UseInMemoryDatabase($"ins-{Guid.NewGuid()}").Options, exec);

        await new FinanceModuleSeeder(finDb).SeedAsync();
        await new InsuranceModuleSeeder(insDb).SeedAsync();

        var gl = new FinanceGlService(finDb);
        var patientId = Guid.NewGuid();
        var patientApi = new Mock<IPatientQueryApi>();
        patientApi.Setup(p => p.GetByIdAsync(patientId, It.IsAny<CancellationToken>())).ReturnsAsync(SamplePatient(patientId));

        var svc = new InsuranceWorkflowService(insDb, patientApi.Object, gl);
        var payer = await insDb.Payers.FirstAsync(p => p.PayerCode == "PAY-BCBS");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var policy = new PatientInsurancePolicy
        {
            OrganizationId = OrgId,
            PatientId = patientId,
            PayerId = payer.Id,
            PolicyNumber = "BCBS-998877",
            MemberId = "MEM-001",
            CoverageLimit = 50000m,
            CoPayPct = 10m,
            EffectiveFrom = today.AddDays(-30),
            EffectiveTo = today.AddDays(300),
            IsPrimary = true,
            IsActive = true
        };
        insDb.PatientPolicies.Add(policy);
        await insDb.SaveChangesAsync();

        // Pre-Authorization request & approval
        var pa = await svc.RequestPreAuthAsync(OrgId, MainBranchId, patientId, policy.Id, null, null, "Laparoscopic Appendectomy", 5000m);
        Assert.True(pa.IsSuccess);
        var paApproved = await svc.DecidePreAuthAsync(pa.Value!.Id, "APPROVED", 4500m, "AUTH-BCBS-441", "Approved per policy");
        Assert.Equal("APPROVED", paApproved.Value!.Status);

        // Submit Claim on $1,000 invoice (10% co-pay = $100 patient, $900 claimed)
        var claim = await svc.SubmitClaimAsync(new SubmitClaimCommand(
            OrgId, MainBranchId, patientId, policy.Id, Guid.NewGuid(), pa.Value.Id, "K35.80", 1000m, AdminUserId));
        Assert.True(claim.IsSuccess);
        Assert.Equal(100m, claim.Value!.PatientCoPayAmount);
        Assert.Equal(900m, claim.Value.ClaimedAmount);

        // Settle Claim: $850 paid cash + $50 contractual write-off = $900 settled
        var settled = await svc.SettleClaimAsync(new SettleClaimCommand(
            claim.Value.Id, 850m, 850m, 50m, "EFT-88221", null, AdminUserId));
        Assert.True(settled.IsSuccess);
        Assert.Equal("SETTLED", settled.Value!.Status);
        Assert.NotNull(settled.Value.GlJournalEntryId);

        // Verify Trial Balance is balanced and Insurance AR (1120) netted to $0!
        var tb = await gl.GetTrialBalanceAsync(OrgId, MainBranchId, today);
        Assert.True(tb.IsBalanced);
        var insAr = tb.Rows.First(r => r.AccountCode == "1120");
        Assert.Equal(0m, insAr.NetBalance);
        var cash = tb.Rows.First(r => r.AccountCode == "1000");
        Assert.Equal(850m, cash.NetBalance);
    }

    [Fact]
    public async Task Procurement_PrToPoToGrn_EnforcesThreeWayMatch_AndPostsInventoryApGlEntry()
    {
        var exec = CreateExecContext();
        await using var finDb = new FinanceModuleDbContext(new DbContextOptionsBuilder<FinanceModuleDbContext>().UseInMemoryDatabase($"fin-po-{Guid.NewGuid()}").Options, exec);
        await using var procDb = new ProcurementModuleDbContext(new DbContextOptionsBuilder<ProcurementModuleDbContext>().UseInMemoryDatabase($"proc-{Guid.NewGuid()}").Options, exec);

        await new FinanceModuleSeeder(finDb).SeedAsync();
        await new ProcurementModuleSeeder(procDb).SeedAsync();

        var gl = new FinanceGlService(finDb);
        var svc = new ProcurementWorkflowService(procDb, gl);
        var vendor = await procDb.Vendors.FirstAsync(v => v.VendorCode == "VND-MEDLINE");

        // 1. Create & Approve Purchase Requisition
        var pr = await svc.CreateRequisitionAsync(OrgId, MainBranchId, DeptId, AdminUserId, "Monthly ward consumables",
            new[] { new PrLineInput("GLV-NITR-M", "Nitrile Exam Gloves (Box 100)", "BOX", 100m, 8.50m) });
        Assert.True(pr.IsSuccess);
        await svc.DecideRequisitionAsync(pr.Value!.Id, approve: true, AdminUserId);

        // 2. Convert PR to PO (100 boxes @ $8.50 = $850)
        var po = await svc.IssuePurchaseOrderAsync(new CreatePoCommand(
            OrgId, MainBranchId, vendor.Id, pr.Value.Id, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5)), 0m,
            new[] { new PoLineInput("GLV-NITR-M", "Nitrile Exam Gloves (Box 100)", 100m, 8.50m) }));
        Assert.True(po.IsSuccess);
        Assert.Equal(850m, po.Value!.TotalAmount);
        var poLineId = po.Value.Lines[0].Id;

        // 3. 3-Way Match blocks over-receipt (110 > 100 ordered)
        var overGrn = await svc.PostGoodsReceiptAsync(new PostGrnCommand(
            po.Value.Id, "VINV-001", "GRN-OVER-1", new[] { new GrnLineInput(poLineId, 110m) }, AdminUserId));
        Assert.Equal("over_receipt_blocked", overGrn.Error!.Code);

        // 4. Partial GRN (60 boxes = $510) + Final GRN (40 boxes = $340) + Idempotent replay
        var grn1 = await svc.PostGoodsReceiptAsync(new PostGrnCommand(
            po.Value.Id, "VINV-001", "GRN-KEY-1", new[] { new GrnLineInput(poLineId, 60m, "LOT-A1") }, AdminUserId));
        Assert.True(grn1.IsSuccess);
        Assert.Equal(510m, grn1.Value!.TotalReceivedValue);
        Assert.Equal("PARTIALLY_RECEIVED", (await procDb.PurchaseOrders.FindAsync(po.Value.Id))!.Status);

        var grn2 = await svc.PostGoodsReceiptAsync(new PostGrnCommand(
            po.Value.Id, "VINV-002", "GRN-KEY-2", new[] { new GrnLineInput(poLineId, 40m, "LOT-A2") }, AdminUserId));
        var grn2Replay = await svc.PostGoodsReceiptAsync(new PostGrnCommand(
            po.Value.Id, "VINV-002", "GRN-KEY-2", new[] { new GrnLineInput(poLineId, 40m, "LOT-A2") }, AdminUserId));
        Assert.Equal(grn2.Value!.Id, grn2Replay.Value!.Id);
        Assert.Equal("RECEIVED", (await procDb.PurchaseOrders.FindAsync(po.Value.Id))!.Status);

        // Verify Inventory (1200) = $850 Debit and Accounts Payable (2000) = $850 Credit!
        var tb = await gl.GetTrialBalanceAsync(OrgId, MainBranchId, DateOnly.FromDateTime(DateTime.UtcNow));
        Assert.True(tb.IsBalanced);
        Assert.Equal(850m, tb.Rows.First(r => r.AccountCode == "1200").NetBalance);
        Assert.Equal(850m, tb.Rows.First(r => r.AccountCode == "2000").NetBalance);
    }

    [Fact]
    public async Task Assets_BreakdownLifecycle_CalibrationRollForward_ComplianceScan_AndMaintenanceGlCost()
    {
        var exec = CreateExecContext();
        await using var finDb = new FinanceModuleDbContext(new DbContextOptionsBuilder<FinanceModuleDbContext>().UseInMemoryDatabase($"fin-ast-{Guid.NewGuid()}").Options, exec);
        await using var astDb = new AssetsModuleDbContext(new DbContextOptionsBuilder<AssetsModuleDbContext>().UseInMemoryDatabase($"ast-{Guid.NewGuid()}").Options, exec);

        await new FinanceModuleSeeder(finDb).SeedAsync();
        var gl = new FinanceGlService(finDb);
        var svc = new AssetManagementService(astDb, gl, NullLogger<AssetManagementService>.Instance);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Register ICU Ventilator with overdue calibration
        var vent = await svc.RegisterAssetAsync(new RegisterAssetCommand(
            OrgId, MainBranchId, "BIO-VENT-01", "Draeger Evita V800 Ventilator", "VENTILATOR",
            "Draeger", "Evita V800", "SN-991002", DeptId, "ICU Bay 1", today.AddYears(-1), 32000m,
            today.AddYears(2), 180, NextCalibrationDueDate: today.AddDays(-5), NextPmDueDate: today.AddDays(30)));
        Assert.True(vent.IsSuccess);

        // Report Breakdown -> switches status to UNDER_MAINTENANCE & raises event
        var wo = await svc.OpenWorkOrderAsync(new OpenWorkOrderCommand(
            vent.Value!.Id, "BREAKDOWN", "CRITICAL", "O2 flow sensor alarm", "Eng. Patel"));
        Assert.True(wo.IsSuccess);
        Assert.Equal("UNDER_MAINTENANCE", (await astDb.Assets.FindAsync(vent.Value.Id))!.Status);

        // Compliance scan catches both OVERDUE CALIBRATION and DOWNTIME
        var scan = await svc.GetComplianceAlertsAsync(MainBranchId);
        Assert.Equal(1, scan.OverdueCalibrationCount);
        Assert.Equal(1, scan.DowntimeAssetCount);

        // Complete breakdown work order ($650 parts + $200 labor = $850 -> posts DR 5200 / CR 2000)
        var done = await svc.CompleteWorkOrderAsync(new CompleteWorkOrderCommand(
            wo.Value!.Id, "Replaced O2 sensor module and passed leak check.", 650m, 200m, AdminUserId));
        Assert.True(done.IsSuccess);
        Assert.Equal("OPERATIONAL", (await astDb.Assets.FindAsync(vent.Value.Id))!.Status);
        Assert.NotNull(done.Value!.GlJournalEntryId);

        var tb = await gl.GetTrialBalanceAsync(OrgId, MainBranchId, today);
        Assert.True(tb.IsBalanced);
        Assert.Equal(850m, tb.Rows.First(r => r.AccountCode == "5200").NetBalance);
    }

    [Fact]
    public async Task Hr_LeaveConflictGuard_NightShiftDifferential_UnpaidLeaveDeduction_AndPayrollGlPosting()
    {
        var exec = CreateExecContext();
        await using var finDb = new FinanceModuleDbContext(new DbContextOptionsBuilder<FinanceModuleDbContext>().UseInMemoryDatabase($"fin-hr-{Guid.NewGuid()}").Options, exec);
        await using var hrDb = new HrModuleDbContext(new DbContextOptionsBuilder<HrModuleDbContext>().UseInMemoryDatabase($"hr-{Guid.NewGuid()}").Options, exec);

        await new FinanceModuleSeeder(finDb).SeedAsync();
        await new HrModuleSeeder(hrDb).SeedAsync();

        var gl = new FinanceGlService(finDb);
        var svc = new HrWorkflowService(hrDb, gl);

        var nurseUserId = Guid.NewGuid();
        var nightShift = await hrDb.ShiftTemplates.FirstAsync(s => s.Code == "SHIFT-NIGHT");

        // Setup compensation profile: $3,000 base ($100/day) + $500 housing + $100 medical, 10% tax
        hrDb.CompensationProfiles.Add(new StaffCompensationProfile
        {
            OrganizationId = OrgId,
            BranchId = MainBranchId,
            StaffUserId = nurseUserId,
            EmployeeCode = "EMP-RN-101",
            EmployeeName = "Nurse Clara Oswald",
            DepartmentId = DeptId,
            BaseMonthlySalary = 3000m,
            HousingAllowance = 500m,
            MedicalAllowance = 100m,
            TaxRatePct = 10m,
            IsActive = true
        });
        await hrDb.SaveChangesAsync();

        // Approve 2 days UNPAID leave on 2026-11-10..2026-11-11 ($200 unpaid deduction)
        var leave = await svc.RequestLeaveAsync(OrgId, MainBranchId, nurseUserId, "UNPAID", new DateOnly(2026, 11, 10), new DateOnly(2026, 11, 11), "Personal");
        await svc.DecideLeaveAsync(leave.Value!.Id, approve: true, AdminUserId);

        // Rostering nurse on approved leave day MUST be blocked!
        var conflictShift = await svc.AssignShiftAsync(OrgId, MainBranchId, nurseUserId, DeptId, nightShift.Id, new DateOnly(2026, 11, 10), null);
        Assert.Equal("staff_on_leave", conflictShift.Error!.Code);

        // Assign 2 Night Duty shifts (15% differential on $100/day = $15 x 2 = $30 bonus)
        Assert.True((await svc.AssignShiftAsync(OrgId, MainBranchId, nurseUserId, DeptId, nightShift.Id, new DateOnly(2026, 11, 15), null)).IsSuccess);
        Assert.True((await svc.AssignShiftAsync(OrgId, MainBranchId, nurseUserId, DeptId, nightShift.Id, new DateOnly(2026, 11, 16), null)).IsSuccess);

        // Generate November 2026 Payroll:
        // Gross = 3000 + 600 + 30 = 3630
        // Unpaid leave = 200 -> Taxable = 3430 -> Tax (10%) = 343
        // Net = 3630 - 200 - 343 = 3087
        var run = await svc.GeneratePayrollRunAsync(OrgId, MainBranchId, 2026, 11);
        Assert.True(run.IsSuccess);
        Assert.Single(run.Value!.Payslips);
        var slip = run.Value.Payslips[0];
        Assert.Equal(30m, slip.ShiftDifferentialBonus);
        Assert.Equal(3630m, slip.GrossPay);
        Assert.Equal(200m, slip.UnpaidLeaveDeduction);
        Assert.Equal(343m, slip.TaxDeduction);
        Assert.Equal(3087m, slip.NetPay);

        // Approve payroll -> posts balanced GL entry (DR 5100 $3630 / CR 2100 $3087 + CR 2000 $543)
        var approved = await svc.ApprovePayrollRunAsync(run.Value.Id, AdminUserId);
        Assert.True(approved.IsSuccess);
        Assert.Equal("APPROVED", approved.Value!.Status);
        Assert.NotNull(approved.Value.GlJournalEntryId);

        var tb = await gl.GetTrialBalanceAsync(OrgId, MainBranchId, DateOnly.FromDateTime(DateTime.UtcNow));
        Assert.True(tb.IsBalanced);
        Assert.Equal(3630m, tb.Rows.First(r => r.AccountCode == "5100").NetBalance);
        Assert.Equal(3087m, tb.Rows.First(r => r.AccountCode == "2100").NetBalance);
        Assert.Equal(543m, tb.Rows.First(r => r.AccountCode == "2000").NetBalance);
    }
}

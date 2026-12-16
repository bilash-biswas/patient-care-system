namespace HospitalErp.SharedKernel.Security;

/// <summary>
/// Canonical granular permissions across all Hospital ERP modules (module.resource.action).
/// </summary>
public static class Permissions
{
    public const string All = "*";

    public static class Identity
    {
        public const string BranchRead = "identity.branch.read";
        public const string BranchManage = "identity.branch.manage";
        public const string DepartmentRead = "identity.department.read";
        public const string DepartmentManage = "identity.department.manage";
        public const string StaffRead = "identity.staff.read";
        public const string StaffCreate = "identity.staff.create";
        public const string StaffManage = "identity.staff.manage";
        public const string RoleRead = "identity.role.read";
        public const string RoleManage = "identity.role.manage";
    }

    public static class Patients
    {
        public const string MpiRead = "patients.mpi.read";
        public const string MpiCreate = "patients.mpi.create";
        public const string MpiUpdate = "patients.mpi.update";
        public const string MpiMerge = "patients.mpi.merge";
        public const string AllergyManage = "patients.allergy.manage";
        public const string ConsentManage = "patients.consent.manage";
    }

    public static class Outpatient
    {
        public const string AppointmentRead = "opd.appointment.read";
        public const string AppointmentManage = "opd.appointment.manage";
        public const string ScheduleManageOwn = "opd.schedule.manage_own";
        public const string ScheduleManageAll = "opd.schedule.manage_all";
        public const string QueueRead = "opd.queue.read";
        public const string QueueManage = "opd.queue.manage";
        public const string TriageRecord = "opd.triage.record";
    }

    public static class Clinical
    {
        public const string EncounterRead = "clinical.encounter.read";
        public const string EncounterWrite = "clinical.encounter.write";
        public const string NoteSign = "clinical.note.sign";
        public const string VitalsWrite = "clinical.vitals.write";
        public const string OrderCreate = "clinical.order.create";
        public const string HistoryReadCrossBranch = "clinical.history.read_cross_branch";
    }

    public static class Pharmacy
    {
        public const string FormularyRead = "pharmacy.formulary.read";
        public const string FormularyManage = "pharmacy.formulary.manage";
        public const string BatchManage = "pharmacy.batch.manage";
        public const string DispenseExecute = "pharmacy.dispense.execute";
        public const string RefillRead = "pharmacy.refill.read";
        public const string RefillDecide = "pharmacy.refill.decide";
    }

    public static class Laboratory
    {
        public const string CatalogManage = "lab.catalog.manage";
        public const string OrderRead = "lab.order.read";
        public const string SampleCollect = "lab.sample.collect";
        public const string ResultEnter = "lab.result.enter";
        public const string ResultVerify = "lab.result.verify";
        public const string ResultRead = "lab.result.read";
    }

    public static class Billing
    {
        public const string TariffManage = "billing.tariff.manage";
        public const string InvoiceRead = "billing.invoice.read";
        public const string InvoiceCreate = "billing.invoice.create";
        public const string ChargePost = "billing.charge.post";
        public const string PaymentCollect = "billing.payment.collect";
        public const string DiscountApprove = "billing.discount.approve";
        public const string RefundApprove = "billing.refund.approve";
        public const string InvoiceVoid = "billing.invoice.void";
        public const string ShiftManage = "billing.shift.manage";
    }

    public static class Inventory
    {
        public const string StockRead = "inventory.stock.read";
        public const string StockTransfer = "inventory.stock.transfer";
    }

    public static class Audit
    {
        public const string LogsRead = "audit.logs.read";
        public const string PhiAccessRead = "audit.phi.read";
        public const string BreakGlassInvoke = "audit.break_glass.invoke";
    }

    public static class Reports
    {
        public const string BranchRead = "reports.branch.read";
        public const string OrganizationRead = "reports.organization.read";
    }

    public static class Ipd
    {
        public const string WardRead = "ipd.ward.read";
        public const string WardManage = "ipd.ward.manage";
        public const string AdmissionRead = "ipd.admission.read";
        public const string AdmissionCreate = "ipd.admission.create";
        public const string BedTransfer = "ipd.bed.transfer";
        public const string MarAdminister = "ipd.mar.administer";
        public const string NursingNoteWrite = "ipd.nursing_note.write";
        public const string DischargeExecute = "ipd.discharge.execute";
    }

    public static class Emergency
    {
        public const string VisitRead = "er.visit.read";
        public const string VisitRegister = "er.visit.register";
        public const string TriageAssign = "er.triage.assign";
        public const string DispositionExecute = "er.disposition.execute";
    }

    public static class Radiology
    {
        public const string CatalogManage = "radiology.catalog.manage";
        public const string OrderRead = "radiology.order.read";
        public const string StudyAcquire = "radiology.study.acquire";
        public const string ReportDraft = "radiology.report.draft";
        public const string ReportFinalize = "radiology.report.finalize";
        public const string ReportRead = "radiology.report.read";
    }

    public static class Fhir
    {
        public const string ResourceRead = "fhir.resource.read";
        public const string ResourceWrite = "fhir.resource.write";
    }

    public static class Finance
    {
        public const string AccountManage = "finance.account.manage";
        public const string JournalRead = "finance.journal.read";
        public const string JournalPost = "finance.journal.post";
        public const string ReportRead = "finance.report.read";
        public const string PeriodClose = "finance.period.close";
    }

    public static class Insurance
    {
        public const string PayerManage = "insurance.payer.manage";
        public const string PolicyManage = "insurance.policy.manage";
        public const string PreAuthManage = "insurance.preauth.manage";
        public const string ClaimRead = "insurance.claim.read";
        public const string ClaimSubmit = "insurance.claim.submit";
        public const string ClaimSettle = "insurance.claim.settle";
    }

    public static class Procurement
    {
        public const string VendorManage = "procurement.vendor.manage";
        public const string RequisitionCreate = "procurement.pr.create";
        public const string RequisitionApprove = "procurement.pr.approve";
        public const string PurchaseOrderManage = "procurement.po.manage";
        public const string GrnReceive = "procurement.grn.receive";
    }

    public static class Assets
    {
        public const string AssetRead = "assets.registry.read";
        public const string AssetManage = "assets.registry.manage";
        public const string MaintenanceExecute = "assets.maintenance.execute";
    }

    public static class Hr
    {
        public const string RosterRead = "hr.roster.read";
        public const string RosterManage = "hr.roster.manage";
        public const string LeaveManage = "hr.leave.manage";
        public const string PayrollRun = "hr.payroll.run";
        public const string PayrollRead = "hr.payroll.read";
    }

    public static class Portal
    {
        public const string ProfileSelf = "portal.profile.self";
        public const string AppointmentSelf = "portal.appointment.self";
        public const string RecordsSelf = "portal.records.self";
        public const string PrescriptionsSelf = "portal.prescriptions.self";
        public const string InvoicesSelf = "portal.invoices.self";
        public const string LabResultsSelf = "portal.lab_results.self";
    }
}

public static class HospitalRoles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string BranchAdmin = "BranchAdmin";
    public const string Doctor = "Doctor";
    public const string Nurse = "Nurse";
    public const string Receptionist = "Receptionist";
    public const string Pharmacist = "Pharmacist";
    public const string LabTechnician = "LabTechnician";
    public const string Pathologist = "Pathologist";
    public const string BillingCashier = "BillingCashier";
    public const string BillingSupervisor = "BillingSupervisor";
    public const string Storekeeper = "Storekeeper";
    public const string Patient = "Patient";

    public static readonly IReadOnlyList<string> All = new[]
    {
        SuperAdmin, BranchAdmin, Doctor, Nurse, Receptionist,
        Pharmacist, LabTechnician, Pathologist, BillingCashier,
        BillingSupervisor, Storekeeper, Patient
    };
}

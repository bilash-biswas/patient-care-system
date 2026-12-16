using HospitalErp.Modules.Ipd.Contracts;
using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Ipd.Module.Domain;

public sealed class Ward : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string WardType { get; set; } = "GENERAL"; // GENERAL, ICU, NICU, MATERNITY, SURGICAL, PRIVATE, ISOLATION
    public string? FloorLabel { get; set; }
    public decimal DefaultDailyRate { get; set; } = 120.00m;
    public string? ChargeMasterCode { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<Bed> Beds { get; set; } = new List<Bed>();
}

public sealed class Bed : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid WardId { get; set; }
    public string BedNumber { get; set; } = string.Empty;
    public string BedType { get; set; } = "STANDARD"; // STANDARD, ICU_VENTILATOR, ISOLATION, PEDIATRIC
    public decimal? DailyRateOverride { get; set; }
    public string Status { get; set; } = "AVAILABLE"; // AVAILABLE, OCCUPIED, CLEANING, MAINTENANCE, RESERVED
    public Guid? CurrentAdmissionId { get; set; }

    public Ward Ward { get; set; } = null!;

    public decimal EffectiveDailyRate => DailyRateOverride ?? Ward?.DefaultDailyRate ?? 0m;
}

public sealed class Admission : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string AdmissionNumber { get; set; } = string.Empty;
    public Guid PatientId { get; set; }
    public Guid? EncounterId { get; set; }
    public Guid? ErVisitId { get; set; }
    public Guid? DepartmentId { get; set; }
    public Guid AdmittingDoctorId { get; set; }
    public Guid AttendingDoctorId { get; set; }
    public Guid CurrentWardId { get; set; }
    public Guid CurrentBedId { get; set; }
    public string AdmissionType { get; set; } = "ELECTIVE"; // ELECTIVE, EMERGENCY, MATERNITY, DAYCARE
    public string Status { get; set; } = "ADMITTED"; // ADMITTED, DISCHARGED, ABSCONDED, TRANSFERRED_OUT, DECEASED
    public string AdmittingDiagnosis { get; set; } = string.Empty;
    public Guid? InvoiceId { get; set; }
    public DateTime AdmittedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? DischargedAtUtc { get; set; }

    public Ward? CurrentWard { get; set; }
    public Bed? CurrentBed { get; set; }
    public ICollection<BedTransfer> Transfers { get; set; } = new List<BedTransfer>();
    public ICollection<MarAdministration> MarEntries { get; set; } = new List<MarAdministration>();
    public ICollection<NursingNote> NursingNotes { get; set; } = new List<NursingNote>();
    public DischargeSummary? DischargeSummary { get; set; }

    public void MarkAdmitted()
    {
        RaiseDomainEvent(new PatientAdmittedDomainEvent(Id, BranchId, PatientId, CurrentWardId, CurrentBedId, AdmissionNumber, AdmissionType));
    }

    public void MarkTransferred(Guid fromBedId, Guid toBedId)
    {
        RaiseDomainEvent(new BedTransferredDomainEvent(Id, BranchId, PatientId, fromBedId, toBedId));
    }

    public void MarkDischarged(string disposition)
    {
        Status = string.Equals(disposition, "EXPIRED", StringComparison.OrdinalIgnoreCase) ? "DECEASED" : "DISCHARGED";
        DischargedAtUtc = DateTime.UtcNow;
        RaiseDomainEvent(new PatientDischargedDomainEvent(Id, BranchId, PatientId, AdmissionNumber, disposition));
    }
}

public sealed class BedTransfer : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AdmissionId { get; set; }
    public Guid? FromWardId { get; set; }
    public Guid? FromBedId { get; set; }
    public Guid ToWardId { get; set; }
    public Guid ToBedId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public Guid? TransferredByUserId { get; set; }
    public DateTime TransferredAtUtc { get; set; } = DateTime.UtcNow;

    public Admission Admission { get; set; } = null!;
}

public sealed class MarAdministration : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AdmissionId { get; set; }
    public Guid PatientId { get; set; }
    public Guid? PrescriptionId { get; set; }
    public string MedicationName { get; set; } = string.Empty;
    public string Dosage { get; set; } = string.Empty;
    public string Route { get; set; } = "ORAL";
    public DateTime ScheduledTimeUtc { get; set; } = DateTime.UtcNow;
    public DateTime? AdministeredAtUtc { get; set; }
    public string Status { get; set; } = "GIVEN"; // SCHEDULED, GIVEN, HELD, REFUSED, MISSED
    public Guid? AdministeredByUserId { get; set; }
    public string? ClinicalNotes { get; set; }

    public Admission Admission { get; set; } = null!;

    public void MarkRecorded()
    {
        RaiseDomainEvent(new MedicationAdministeredDomainEvent(Id, AdmissionId, PatientId, MedicationName, Status));
    }
}

public sealed class NursingNote : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AdmissionId { get; set; }
    public Guid NurseUserId { get; set; }
    public string Shift { get; set; } = "MORNING"; // MORNING, EVENING, NIGHT
    public string Category { get; set; } = "ASSESSMENT"; // ASSESSMENT, HANDOVER, FLUID_BALANCE, WOUND_CARE, PROGRESS
    public string NoteText { get; set; } = string.Empty;
    public DateTime RecordedAtUtc { get; set; } = DateTime.UtcNow;

    public Admission Admission { get; set; } = null!;
}

public sealed class DischargeSummary : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AdmissionId { get; set; }
    public Guid SignedByDoctorId { get; set; }
    public string Disposition { get; set; } = "HOME"; // HOME, TRANSFER_FACILITY, LAMA, EXPIRED
    public string FinalDiagnosis { get; set; } = string.Empty;
    public string HospitalCourseSummary { get; set; } = string.Empty;
    public string? DischargeMedications { get; set; }
    public string? FollowUpInstructions { get; set; }
    public DateTime SignedAtUtc { get; set; } = DateTime.UtcNow;

    public Admission Admission { get; set; } = null!;
}

public sealed class DailyBedChargeLog : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid AdmissionId { get; set; }
    public Guid BedId { get; set; }
    public DateOnly BillingDate { get; set; }
    public decimal ChargedAmount { get; set; }
    public Guid? InvoiceId { get; set; }
}

public sealed class IpdSequenceCounter
{
    public Guid OrganizationId { get; set; }
    public string Prefix { get; set; } = "ADM";
    public int Year { get; set; }
    public long LastValue { get; set; }
}

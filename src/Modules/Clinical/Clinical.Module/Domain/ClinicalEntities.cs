using HospitalErp.Modules.Clinical.Contracts;
using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Clinical.Module.Domain;

public sealed class Encounter : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string EncounterNumber { get; set; } = string.Empty;
    public Guid PatientId { get; set; }
    public Guid? AppointmentId { get; set; }
    public Guid? AdmissionId { get; set; } // Stage 3 IPD extension seam
    public Guid DepartmentId { get; set; }
    public Guid AttendingDoctorId { get; set; }
    public string EncounterType { get; set; } = "OPD"; // OPD, IPD, ER, DAYCARE
    public string Status { get; set; } = "IN_PROGRESS"; // IN_PROGRESS, SIGNED, CLOSED
    public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? EndedAtUtc { get; set; }

    public ICollection<VitalsRecord> Vitals { get; set; } = new List<VitalsRecord>();
    public ICollection<ClinicalNote> Notes { get; set; } = new List<ClinicalNote>();
    public ICollection<EncounterDiagnosis> Diagnoses { get; set; } = new List<EncounterDiagnosis>();
    public ICollection<ClinicalPrescription> Prescriptions { get; set; } = new List<ClinicalPrescription>();

    public void MarkOpened()
    {
        RaiseDomainEvent(new EncounterOpenedDomainEvent(Id, BranchId, PatientId, EncounterNumber, EncounterType));
    }
}

public sealed class VitalsRecord : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EncounterId { get; set; }
    public Guid PatientId { get; set; }
    public Guid? RecordedByUserId { get; set; }
    public decimal? HeightCm { get; set; }
    public decimal? WeightKg { get; set; }
    public decimal? Bmi { get; set; }
    public decimal? TempC { get; set; }
    public int? HeartRateBpm { get; set; }
    public int? RespRate { get; set; }
    public int? BpSystolic { get; set; }
    public int? BpDiastolic { get; set; }
    public decimal? Spo2Pct { get; set; }
    public int? PainScore { get; set; } // 0..10
    public int? TriageLevel { get; set; } // 1..5 ESI (ER extension seam)
    public DateTime RecordedAtUtc { get; set; } = DateTime.UtcNow;

    public Encounter Encounter { get; set; } = null!;

    public void ComputeBmi()
    {
        if (HeightCm is > 0m && WeightKg is > 0m)
        {
            var heightM = HeightCm.Value / 100m;
            Bmi = decimal.Round(WeightKg.Value / (heightM * heightM), 1, MidpointRounding.AwayFromZero);
        }
    }
}

public sealed class ClinicalNote : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid EncounterId { get; set; }
    public Guid AuthorDoctorId { get; set; }
    public string NoteType { get; set; } = "SOAP"; // SOAP, PROGRESS, PROCEDURE, DISCHARGE_SUMMARY
    public string? Subjective { get; set; }
    public string? Objective { get; set; }
    public string? Assessment { get; set; }
    public string? Plan { get; set; }
    public bool IsSigned { get; set; }
    public DateTime? SignedAtUtc { get; set; }
    public Guid? SignedByStaffId { get; set; }

    public Encounter Encounter { get; set; } = null!;
    public ICollection<NoteAddendum> Addenda { get; set; } = new List<NoteAddendum>();

    public bool TryUpdateContent(string? subjective, string? objective, string? assessment, string? plan)
    {
        if (IsSigned) return false;
        Subjective = subjective;
        Objective = objective;
        Assessment = assessment;
        Plan = plan;
        return true;
    }

    public bool TrySign(Guid staffId)
    {
        if (IsSigned) return false;
        IsSigned = true;
        SignedAtUtc = DateTime.UtcNow;
        SignedByStaffId = staffId;
        RaiseDomainEvent(new ClinicalNoteSignedDomainEvent(Id, EncounterId, staffId));
        return true;
    }
}

public sealed class NoteAddendum : Entity
{
    public Guid ClinicalNoteId { get; set; }
    public Guid AuthorUserId { get; set; }
    public string AddendumText { get; set; } = string.Empty;

    public ClinicalNote ClinicalNote { get; set; } = null!;
}

public sealed class Icd10Code
{
    public string Code { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public sealed class EncounterDiagnosis : Entity
{
    public Guid EncounterId { get; set; }
    public string Icd10Code { get; set; } = string.Empty;
    public string DiagnosisType { get; set; } = "PRIMARY"; // PRIMARY, SECONDARY, DIFFERENTIAL, PROVISIONAL
    public string? ClinicalNotes { get; set; }

    public Encounter Encounter { get; set; } = null!;
}

public sealed class ClinicalPrescription : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string PrescriptionNumber { get; set; } = string.Empty;
    public Guid EncounterId { get; set; }
    public Guid PatientId { get; set; }
    public Guid PrescribingDoctorId { get; set; }
    public string Status { get; set; } = "ACTIVE"; // ACTIVE, PARTIALLY_DISPENSED, DISPENSED, CANCELLED
    public string? Notes { get; set; }
    public DateTime IssuedAtUtc { get; set; } = DateTime.UtcNow;

    public Encounter Encounter { get; set; } = null!;
    public ICollection<PrescriptionItem> Items { get; set; } = new List<PrescriptionItem>();

    public void MarkIssued()
    {
        RaiseDomainEvent(new PrescriptionIssuedDomainEvent(Id, BranchId, EncounterId, PatientId, PrescriptionNumber, Items.Count));
    }
}

public sealed class PrescriptionItem : Entity
{
    public Guid PrescriptionId { get; set; }
    public Guid? FormularyItemId { get; set; }
    public string MedicationName { get; set; } = string.Empty;
    public string Dosage { get; set; } = string.Empty;
    public string Route { get; set; } = "ORAL";
    public string Frequency { get; set; } = string.Empty;
    public int DurationDays { get; set; } = 5;
    public decimal QuantityPrescribed { get; set; } = 1m;
    public string? Instructions { get; set; }

    public ClinicalPrescription Prescription { get; set; } = null!;
}

public sealed class ClinicalSequenceCounter
{
    public Guid OrganizationId { get; set; }
    public string Prefix { get; set; } = "ENC";
    public int Year { get; set; }
    public long LastValue { get; set; }
}

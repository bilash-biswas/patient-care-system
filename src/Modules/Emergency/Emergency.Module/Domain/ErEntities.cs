using HospitalErp.Modules.Emergency.Contracts;
using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Emergency.Module.Domain;

public sealed class ErVisit : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string VisitNumber { get; set; } = string.Empty;
    public Guid? PatientId { get; set; }
    public string? TemporaryAlias { get; set; }
    public bool IsUnknownPatient { get; set; }
    public Guid? EncounterId { get; set; }
    public Guid? DepartmentId { get; set; }
    public string ArrivalMode { get; set; } = "WALK_IN"; // WALK_IN, AMBULANCE, POLICE, HELICOPTER, TRANSFER
    public string ChiefComplaint { get; set; } = string.Empty;
    public int? EsiTriageLevel { get; set; } // 1 = Resuscitation .. 5 = Non-Urgent
    public string? AssignedBay { get; set; }
    public Guid? AttendingDoctorId { get; set; }
    public string Status { get; set; } = "REGISTERED"; // REGISTERED, TRIAGED, IN_TREATMENT, OBSERVATION, DISPOSITION_COMPLETE
    public string? Disposition { get; set; } // DISCHARGED, ADMITTED_IPD, TRANSFERRED_OUT, LWBS, EXPIRED
    public Guid? AdmittedIpdAdmissionId { get; set; }
    public Guid? InvoiceId { get; set; }
    public DateTime ArrivedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? TriagedAtUtc { get; set; }
    public DateTime? DispositionAtUtc { get; set; }

    public ICollection<ErTriageAssessment> TriageAssessments { get; set; } = new List<ErTriageAssessment>();

    public void MarkArrived()
    {
        RaiseDomainEvent(new ErPatientArrivedDomainEvent(Id, BranchId, PatientId, VisitNumber, ArrivalMode, IsUnknownPatient));
    }

    public void ApplyTriage(int esiLevel, string? bay)
    {
        EsiTriageLevel = Math.Clamp(esiLevel, 1, 5);
        if (!string.IsNullOrWhiteSpace(bay)) AssignedBay = bay.Trim().ToUpperInvariant();
        TriagedAtUtc ??= DateTime.UtcNow;
        if (Status == "REGISTERED") Status = "TRIAGED";
        RaiseDomainEvent(new ErTriageAssignedDomainEvent(Id, BranchId, EsiTriageLevel.Value, AssignedBay));
    }

    public void MarkAdmittedToIpd(Guid admissionId)
    {
        Disposition = "ADMITTED_IPD";
        AdmittedIpdAdmissionId = admissionId;
        Status = "DISPOSITION_COMPLETE";
        DispositionAtUtc = DateTime.UtcNow;
        if (PatientId.HasValue)
        {
            RaiseDomainEvent(new ErPatientAdmittedToIpdDomainEvent(Id, admissionId, PatientId.Value));
        }
    }
}

public sealed class ErTriageAssessment : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ErVisitId { get; set; }
    public int EsiLevel { get; set; } // 1..5
    public string ChiefComplaint { get; set; } = string.Empty;
    public string? AirwayStatus { get; set; }
    public string? BreathingStatus { get; set; }
    public string? CirculationStatus { get; set; }
    public int? GcsScore { get; set; } // 3..15
    public decimal? TempC { get; set; }
    public int? HeartRateBpm { get; set; }
    public int? BpSystolic { get; set; }
    public int? BpDiastolic { get; set; }
    public decimal? Spo2Pct { get; set; }
    public int? PainScore { get; set; } // 0..10
    public Guid? TriagedByUserId { get; set; }
    public DateTime AssessedAtUtc { get; set; } = DateTime.UtcNow;

    public ErVisit ErVisit { get; set; } = null!;
}

public sealed class ErSequenceCounter
{
    public Guid OrganizationId { get; set; }
    public string Prefix { get; set; } = "ER";
    public int Year { get; set; }
    public long LastValue { get; set; }
}

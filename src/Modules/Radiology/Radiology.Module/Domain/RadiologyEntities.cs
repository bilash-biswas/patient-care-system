using HospitalErp.Modules.Radiology.Contracts;
using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Radiology.Module.Domain;

public sealed class RadiologyProcedure : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public string ProcedureCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Modality { get; set; } = "DX"; // CR, DX, CT, MR, US, MG, ECG
    public string BodyPart { get; set; } = string.Empty;
    public string? CptCode { get; set; }
    public decimal DefaultPrice { get; set; }
    public int TurnaroundHours { get; set; } = 6;
    public bool IsActive { get; set; } = true;
}

public sealed class RadiologyOrder : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public string AccessionNumber { get; set; } = string.Empty;
    public Guid PatientId { get; set; }
    public Guid? EncounterId { get; set; }
    public Guid OrderingDoctorId { get; set; }
    public Guid? DepartmentId { get; set; }
    public Guid ProcedureId { get; set; }
    public string ProcedureCode { get; set; } = string.Empty;
    public string ProcedureName { get; set; } = string.Empty;
    public string Modality { get; set; } = "DX";
    public string Priority { get; set; } = "ROUTINE"; // ROUTINE, URGENT, STAT
    public string? ClinicalIndication { get; set; }
    public string Status { get; set; } = "ORDERED"; // ORDERED, SCHEDULED, IN_PROGRESS, STUDY_ACQUIRED, REPORT_DRAFT, FINALIZED, CANCELLED
    public DateTime? ScheduledAtUtc { get; set; }
    public Guid? InvoiceId { get; set; }
    public DateTime OrderedAtUtc { get; set; } = DateTime.UtcNow;

    public DicomStudyLink? Study { get; set; }
    public ICollection<RadiologyReport> Reports { get; set; } = new List<RadiologyReport>();

    public void MarkCreated()
    {
        RaiseDomainEvent(new RadiologyOrderCreatedDomainEvent(Id, BranchId, PatientId, OrderNumber, AccessionNumber, Modality, Priority));
    }

    public void MarkStudyAttached(string studyUid, string viewerUrl)
    {
        Status = "STUDY_ACQUIRED";
        RaiseDomainEvent(new DicomStudyAttachedDomainEvent(Id, BranchId, PatientId, studyUid, viewerUrl));
    }
}

public sealed class DicomStudyLink : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RadiologyOrderId { get; set; }
    public string StudyInstanceUid { get; set; } = string.Empty;
    public string? OrthancStudyId { get; set; }
    public string Modality { get; set; } = "DX";
    public int SeriesCount { get; set; }
    public int InstanceCount { get; set; }
    public string ViewerUrl { get; set; } = string.Empty;
    public Guid? AcquiredByUserId { get; set; }
    public DateTime AcquiredAtUtc { get; set; } = DateTime.UtcNow;

    public RadiologyOrder RadiologyOrder { get; set; } = null!;
}

public sealed class RadiologyReport : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RadiologyOrderId { get; set; }
    public int Version { get; set; } = 1;
    public bool IsCurrent { get; set; } = true;
    public string Findings { get; set; } = string.Empty;
    public string Impression { get; set; } = string.Empty;
    public bool IsCriticalFinding { get; set; }
    public string Status { get; set; } = "DRAFT"; // DRAFT, FINALIZED, AMENDED
    public Guid AuthorRadiologistId { get; set; }
    public Guid? FinalizedByRadiologistId { get; set; }
    public DateTime? FinalizedAtUtc { get; set; }
    public string? AddendumReason { get; set; }

    public RadiologyOrder RadiologyOrder { get; set; } = null!;

    public void FinalizeReport(RadiologyOrder order, Guid radiologistId)
    {
        Status = Version > 1 ? "AMENDED" : "FINALIZED";
        FinalizedByRadiologistId = radiologistId;
        FinalizedAtUtc = DateTime.UtcNow;

        RaiseDomainEvent(new RadiologyReportFinalizedDomainEvent(order.Id, Id, order.PatientId, order.OrderNumber, IsCriticalFinding, radiologistId));
        if (IsCriticalFinding)
        {
            RaiseDomainEvent(new CriticalRadiologyFindingDomainEvent(order.Id, Id, BranchId, order.PatientId, order.OrderNumber, order.ProcedureName, Impression));
        }
    }
}

public sealed class RadiologySequenceCounter
{
    public Guid OrganizationId { get; set; }
    public string Prefix { get; set; } = "RAD";
    public int Year { get; set; }
    public long LastValue { get; set; }
}

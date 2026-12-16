using HospitalErp.Modules.Laboratory.Contracts;
using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Laboratory.Module.Domain;

public sealed class LabTestCatalogItem : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public string TestCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Department { get; set; } = "BIOCHEMISTRY"; // HEMATOLOGY, BIOCHEMISTRY, MICROBIOLOGY, IMMUNOLOGY
    public string SampleType { get; set; } = "BLOOD"; // BLOOD, SERUM, URINE, SWAB
    public string? LoincCode { get; set; }
    public string? ChargeMasterCode { get; set; }
    public decimal DefaultPrice { get; set; }
    public int TurnaroundHours { get; set; } = 6;
    public string Unit { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    public ICollection<LabReferenceRange> ReferenceRanges { get; set; } = new List<LabReferenceRange>();
}

public sealed class LabReferenceRange : Entity
{
    public Guid LabTestCatalogItemId { get; set; }
    public string Gender { get; set; } = "ALL"; // ALL, MALE, FEMALE
    public int MinAgeDays { get; set; }
    public int MaxAgeDays { get; set; } = 50000;
    public decimal? NormalLow { get; set; }
    public decimal? NormalHigh { get; set; }
    public decimal? CriticalLow { get; set; }
    public decimal? CriticalHigh { get; set; }
    public string? DisplayText { get; set; }

    public LabTestCatalogItem TestCatalogItem { get; set; } = null!;

    public string EvaluateFlag(decimal value)
    {
        if (CriticalLow.HasValue && value < CriticalLow.Value) return "CRITICAL_LOW";
        if (CriticalHigh.HasValue && value > CriticalHigh.Value) return "CRITICAL_HIGH";
        if (NormalLow.HasValue && value < NormalLow.Value) return "LOW";
        if (NormalHigh.HasValue && value > NormalHigh.Value) return "HIGH";
        return "NORMAL";
    }

    public string FormatRange(string unit)
    {
        if (!string.IsNullOrWhiteSpace(DisplayText)) return DisplayText;
        if (NormalLow.HasValue && NormalHigh.HasValue)
            return $"{NormalLow.Value:0.##} - {NormalHigh.Value:0.##} {unit}".Trim();
        if (NormalHigh.HasValue)
            return $"<= {NormalHigh.Value:0.##} {unit}".Trim();
        if (NormalLow.HasValue)
            return $">= {NormalLow.Value:0.##} {unit}".Trim();
        return "-";
    }
}

public sealed class LabOrder : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public Guid PatientId { get; set; }
    public Guid? EncounterId { get; set; }
    public Guid OrderingDoctorId { get; set; }
    public Guid? DepartmentId { get; set; }
    public string Priority { get; set; } = "ROUTINE"; // ROUTINE, URGENT, STAT
    public string Status { get; set; } = "ORDERED"; // ORDERED, SAMPLE_COLLECTED, IN_LAB, RESULTED, VERIFIED, CANCELLED
    public Guid? InvoiceId { get; set; }
    public string? ClinicalIndication { get; set; }
    public DateTime OrderedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<LabOrderItem> Items { get; set; } = new List<LabOrderItem>();
    public ICollection<LabSample> Samples { get; set; } = new List<LabSample>();

    public void MarkCreated()
    {
        RaiseDomainEvent(new LabOrderCreatedDomainEvent(Id, BranchId, PatientId, EncounterId, OrderNumber, Priority));
    }
}

public sealed class LabOrderItem : Entity
{
    public Guid LabOrderId { get; set; }
    public Guid LabTestCatalogItemId { get; set; }
    public string TestCode { get; set; } = string.Empty;
    public string TestName { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public string Status { get; set; } = "PENDING"; // PENDING, RESULT_ENTERED, VERIFIED, AMENDED

    public LabOrder LabOrder { get; set; } = null!;
    public ICollection<LabResult> Results { get; set; } = new List<LabResult>();
}

public sealed class LabSample : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid LabOrderId { get; set; }
    public string Barcode { get; set; } = string.Empty;
    public string SampleType { get; set; } = "BLOOD";
    public string Status { get; set; } = "COLLECTED"; // COLLECTED, RECEIVED, REJECTED
    public Guid? CollectedByUserId { get; set; }
    public DateTime CollectedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? ReceivedByUserId { get; set; }
    public DateTime? ReceivedAtUtc { get; set; }
    public string? RejectionReason { get; set; }

    public LabOrder LabOrder { get; set; } = null!;
}

public sealed class LabResult : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid LabOrderItemId { get; set; }
    public int Version { get; set; } = 1;
    public bool IsCurrent { get; set; } = true;
    public decimal? NumericValue { get; set; }
    public string? TextValue { get; set; }
    public string Unit { get; set; } = string.Empty;
    public string ReferenceRangeText { get; set; } = "-";
    public string Flag { get; set; } = "NORMAL"; // NORMAL, LOW, HIGH, CRITICAL_LOW, CRITICAL_HIGH, ABNORMAL
    public bool IsVerified { get; set; }
    public Guid? EnteredByUserId { get; set; }
    public DateTime EnteredAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? VerifiedByUserId { get; set; }
    public DateTime? VerifiedAtUtc { get; set; }
    public string? AmendmentReason { get; set; }

    public LabOrderItem OrderItem { get; set; } = null!;

    public void Verify(Guid labOrderId, Guid patientId, string testCode, string testName, Guid verifierUserId)
    {
        IsVerified = true;
        VerifiedByUserId = verifierUserId;
        VerifiedAtUtc = DateTime.UtcNow;

        RaiseDomainEvent(new LabResultVerifiedDomainEvent(labOrderId, LabOrderItemId, Id, patientId, testCode, Flag, verifierUserId));
        if (Flag.StartsWith("CRITICAL", StringComparison.OrdinalIgnoreCase))
        {
            var display = NumericValue.HasValue ? $"{NumericValue.Value:0.##} {Unit}".Trim() : (TextValue ?? "-");
            RaiseDomainEvent(new CriticalLabValueDomainEvent(labOrderId, LabOrderItemId, BranchId, patientId, testCode, testName, display, Flag));
        }
    }
}

public sealed class LabSequenceCounter
{
    public Guid OrganizationId { get; set; }
    public string Prefix { get; set; } = "LAB";
    public int Year { get; set; }
    public long LastValue { get; set; }
}

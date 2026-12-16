using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Patients.Module.Domain;

public sealed class MpiPatient : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public Guid RegisteredBranchId { get; set; }
    public Guid? UserId { get; set; }
    public string Mrn { get; set; } = string.Empty;
    public string? NationalIdEncrypted { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string? MiddleName { get; set; }
    public string LastName { get; set; } = string.Empty;
    public DateOnly DateOfBirth { get; set; }
    public string Gender { get; set; } = string.Empty;
    public string? BloodGroup { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? AddressJson { get; set; }
    public string? EmergencyContactJson { get; set; }
    public string PrimaryPayerType { get; set; } = "SELF"; // SELF, INSURANCE, CORPORATE
    public string? InsuranceMetaJson { get; set; }
    public bool IsDeceased { get; set; }
    public bool IsMerged { get; set; }
    public Guid? MergedIntoPatientId { get; set; }

    public ICollection<PatientAllergy> Allergies { get; set; } = new List<PatientAllergy>();
    public ICollection<PatientConsent> Consents { get; set; } = new List<PatientConsent>();

    public static MpiPatient Register(
        Guid organizationId,
        Guid registeredBranchId,
        string mrn,
        string firstName,
        string lastName,
        DateOnly dateOfBirth,
        string gender,
        Guid? userId = null,
        string? middleName = null,
        string? bloodGroup = null,
        string? phone = null,
        string? email = null,
        string? addressJson = null,
        string? emergencyContactJson = null,
        string primaryPayerType = "SELF",
        string? insuranceMetaJson = null)
    {
        var patient = new MpiPatient
        {
            OrganizationId = organizationId,
            RegisteredBranchId = registeredBranchId,
            UserId = userId,
            Mrn = mrn,
            FirstName = firstName.Trim(),
            MiddleName = middleName?.Trim(),
            LastName = lastName.Trim(),
            DateOfBirth = dateOfBirth,
            Gender = gender.Trim(),
            BloodGroup = bloodGroup?.Trim(),
            Phone = phone?.Trim(),
            Email = email?.Trim().ToLowerInvariant(),
            AddressJson = addressJson,
            EmergencyContactJson = emergencyContactJson,
            PrimaryPayerType = primaryPayerType.Trim().ToUpperInvariant(),
            InsuranceMetaJson = insuranceMetaJson
        };

        patient.RaiseDomainEvent(new PatientRegisteredDomainEvent(patient.Id, organizationId, registeredBranchId, mrn));
        return patient;
    }

    public void MarkMergedInto(Guid targetPatientId)
    {
        IsMerged = true;
        MergedIntoPatientId = targetPatientId;
        RaiseDomainEvent(new PatientMergedDomainEvent(Id, targetPatientId, OrganizationId));
    }
}

public sealed class PatientAllergy : Entity
{
    public Guid PatientId { get; set; }
    public string AllergenType { get; set; } = "DRUG"; // DRUG, FOOD, ENV
    public string SubstanceName { get; set; } = string.Empty;
    public string Severity { get; set; } = "MODERATE"; // MILD, MODERATE, SEVERE, ANAPHYLAXIS
    public string? Reaction { get; set; }
    public bool IsActive { get; set; } = true;

    public MpiPatient Patient { get; set; } = null!;
}

public sealed class PatientConsent : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid PatientId { get; set; }
    public string ConsentType { get; set; } = "GENERAL_TREATMENT"; // GENERAL_TREATMENT, PRIVACY_HIPAA, PROCEDURE
    public DateTime SignedAtUtc { get; set; } = DateTime.UtcNow;
    public string SignedByName { get; set; } = string.Empty;
    public string? DocumentUrl { get; set; }

    public MpiPatient Patient { get; set; } = null!;
}

public sealed class MrnCounter
{
    public Guid OrganizationId { get; set; }
    public int Year { get; set; }
    public long LastValue { get; set; }
}

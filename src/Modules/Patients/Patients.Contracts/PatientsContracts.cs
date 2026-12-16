using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Patients.Contracts;

public interface IPatientQueryApi
{
    Task<PatientMpiDto?> GetByIdAsync(Guid patientId, CancellationToken ct = default);
    Task<PatientMpiDto?> GetByMrnAsync(string mrn, CancellationToken ct = default);
    Task<PatientMpiDto?> GetByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<PatientAllergyDto>> GetActiveAllergiesAsync(Guid patientId, CancellationToken ct = default);
}

public sealed record PatientMpiDto(
    Guid Id,
    Guid OrganizationId,
    Guid RegisteredBranchId,
    Guid? UserId,
    string Mrn,
    string FirstName,
    string? MiddleName,
    string LastName,
    DateOnly DateOfBirth,
    string Gender,
    string? BloodGroup,
    string? Phone,
    string? Email,
    string? AddressJson,
    string? EmergencyContactJson,
    string PrimaryPayerType,
    bool IsDeceased,
    bool IsMerged,
    Guid? MergedIntoPatientId,
    DateTime CreatedAtUtc);

public sealed record PatientAllergyDto(
    Guid Id,
    Guid PatientId,
    string AllergenType,
    string SubstanceName,
    string Severity,
    string? Reaction,
    bool IsActive,
    DateTime CreatedAtUtc);

public sealed record PatientConsentDto(
    Guid Id,
    Guid PatientId,
    Guid BranchId,
    string ConsentType,
    DateTime SignedAtUtc,
    string SignedByName,
    string? DocumentUrl);

public sealed record PatientRegisteredDomainEvent(
    Guid PatientId,
    Guid OrganizationId,
    Guid RegisteredBranchId,
    string Mrn) : DomainEventBase;

public sealed record PatientMergedDomainEvent(
    Guid SourcePatientId,
    Guid TargetPatientId,
    Guid OrganizationId) : DomainEventBase;

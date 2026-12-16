namespace HospitalErp.Modules.Identity.Contracts;

public interface IIdentityModuleSeeder
{
    Task SeedAsync(CancellationToken ct = default);
}

public interface IBranchQueryApi
{
    Task<bool> BranchExistsAsync(Guid branchId, CancellationToken ct = default);
    Task<BranchSummaryDto?> GetBranchByIdAsync(Guid branchId, CancellationToken ct = default);
    Task<Guid> GetDefaultBranchIdAsync(CancellationToken ct = default);
}

public interface IStaffQueryApi
{
    Task<StaffSummaryDto?> GetStaffByUserIdAsync(Guid userId, CancellationToken ct = default);
}

public sealed record BranchSummaryDto(
    Guid Id,
    Guid OrganizationId,
    string Code,
    string Name,
    string? Address,
    string? Phone,
    string? Email,
    string? LicenseNumber,
    bool IsActive);

public sealed record DepartmentSummaryDto(
    Guid Id,
    Guid BranchId,
    string Code,
    string Name,
    string Type,
    string? CostCenterCode,
    bool IsActive);

public sealed record StaffSummaryDto(
    Guid Id,
    Guid UserId,
    string EmployeeCode,
    Guid PrimaryBranchId,
    Guid? PrimaryDepartmentId,
    string Designation,
    string? Specialization,
    string? MedicalLicenseNo,
    DateOnly? LicenseExpiryDate,
    decimal ConsultationFee,
    decimal FollowUpFee,
    bool IsAvailableForOpd);

public sealed record RoleSummaryDto(
    Guid Id,
    string Name,
    string Description,
    bool IsSystemRole,
    IReadOnlyList<string> Permissions);

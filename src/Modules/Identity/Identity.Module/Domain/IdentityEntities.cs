using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Identity.Module.Domain;

public sealed class Organization : Entity
{
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? TaxId { get; set; }
    public string DefaultCurrency { get; set; } = "USD";
    public string Timezone { get; set; } = "UTC";
    public bool IsActive { get; set; } = true;

    public ICollection<Branch> Branches { get; set; } = new List<Branch>();

    public static Organization Create(Guid id, string name, string code, string currency = "USD", string timezone = "UTC")
    {
        var org = new Organization
        {
            Id = id,
            Name = name.Trim(),
            Code = code.Trim().ToUpperInvariant(),
            DefaultCurrency = currency.Trim().ToUpperInvariant(),
            Timezone = timezone.Trim(),
            IsActive = true
        };
        return org;
    }
}

public sealed class Branch : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? LicenseNumber { get; set; }
    public bool IsActive { get; set; } = true;
    public string? SettingsJson { get; set; }

    public Organization Organization { get; set; } = null!;
    public ICollection<Department> Departments { get; set; } = new List<Department>();

    public static Branch Create(Guid? id, Guid organizationId, string code, string name, string? address = null, string? phone = null, string? email = null, string? licenseNumber = null)
    {
        var branch = new Branch
        {
            OrganizationId = organizationId,
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            Address = address?.Trim(),
            Phone = phone?.Trim(),
            Email = email?.Trim(),
            LicenseNumber = licenseNumber?.Trim(),
            IsActive = true
        };
        if (id.HasValue) branch.Id = id.Value;
        return branch;
    }
}

public sealed class Department : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = "CLINICAL"; // CLINICAL, DIAGNOSTIC, PHARMACY, EMERGENCY, ADMIN
    public string? CostCenterCode { get; set; }
    public bool IsActive { get; set; } = true;

    public Branch Branch { get; set; } = null!;
}

public sealed class Role : Entity
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool IsSystemRole { get; set; } = true;

    public ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
}

public sealed class Permission : Entity
{
    public string Code { get; set; } = string.Empty;
    public string Module { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    public ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
}

public sealed class RolePermission
{
    public Guid RoleId { get; set; }
    public Guid PermissionId { get; set; }

    public Role Role { get; set; } = null!;
    public Permission Permission { get; set; } = null!;
}

public sealed class UserBranchRole : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid UserId { get; set; }
    public Guid BranchId { get; set; }
    public Guid RoleId { get; set; }
    public Guid? DepartmentId { get; set; }
    public bool IsActive { get; set; } = true;

    public Branch Branch { get; set; } = null!;
    public Role Role { get; set; } = null!;
}

public sealed class StaffProfile : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public Guid UserId { get; set; }
    public string EmployeeCode { get; set; } = string.Empty;
    public Guid PrimaryBranchId { get; set; }
    public Guid? PrimaryDepartmentId { get; set; }
    public string Designation { get; set; } = string.Empty;
    public string? Specialization { get; set; }
    public string? MedicalLicenseNo { get; set; }
    public DateOnly? LicenseExpiryDate { get; set; }
    public decimal ConsultationFee { get; set; }
    public decimal FollowUpFee { get; set; }
    public bool IsAvailableForOpd { get; set; } = true;

    public Branch PrimaryBranch { get; set; } = null!;
}

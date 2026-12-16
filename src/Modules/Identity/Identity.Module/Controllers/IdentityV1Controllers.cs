using System.ComponentModel.DataAnnotations;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Modules.Identity.Module.Data;
using HospitalErp.Modules.Identity.Module.Domain;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalErp.Modules.Identity.Module.Controllers;

[ApiController]
[Route("api/v1/branches")]
public sealed class BranchesV1Controller : ControllerBase
{
    private readonly IdentityModuleDbContext _db;
    private readonly IExecutionContext _executionContext;

    public BranchesV1Controller(IdentityModuleDbContext db, IExecutionContext executionContext)
    {
        _db = db;
        _executionContext = executionContext;
    }

    [HttpGet]
    [HasPermission(Permissions.Identity.BranchRead)]
    public async Task<IActionResult> GetBranches(CancellationToken ct = default)
    {
        var items = await _db.Branches
            .AsNoTracking()
            .Where(b => b.OrganizationId == _executionContext.OrganizationId)
            .OrderBy(b => b.Name)
            .Select(b => new BranchSummaryDto(
                b.Id, b.OrganizationId, b.Code, b.Name, b.Address, b.Phone, b.Email, b.LicenseNumber, b.IsActive))
            .ToListAsync(ct);

        return Ok(new { success = true, data = items });
    }

    [HttpPost]
    [HasPermission(Permissions.Identity.BranchManage)]
    public async Task<IActionResult> CreateBranch([FromBody] CreateBranchDto dto, CancellationToken ct = default)
    {
        var normalizedCode = dto.Code.Trim().ToUpperInvariant();
        var exists = await _db.Branches.AnyAsync(
            b => b.OrganizationId == _executionContext.OrganizationId && b.Code == normalizedCode, ct);

        if (exists)
            return BadRequest(new { success = false, message = $"Branch code '{normalizedCode}' already exists." });

        var branch = Branch.Create(
            null, _executionContext.OrganizationId, normalizedCode, dto.Name,
            dto.Address, dto.Phone, dto.Email, dto.LicenseNumber);

        _db.Branches.Add(branch);
        await _db.SaveChangesAsync(ct);

        var summary = new BranchSummaryDto(
            branch.Id, branch.OrganizationId, branch.Code, branch.Name,
            branch.Address, branch.Phone, branch.Email, branch.LicenseNumber, branch.IsActive);

        return CreatedAtAction(nameof(GetBranches), new { id = branch.Id }, new { success = true, data = summary });
    }

    [HttpGet("{branchId:guid}/departments")]
    [HasPermission(Permissions.Identity.DepartmentRead)]
    public async Task<IActionResult> GetDepartments(Guid branchId, CancellationToken ct = default)
    {
        var items = await _db.Departments
            .AsNoTracking()
            .Where(d => d.BranchId == branchId)
            .OrderBy(d => d.Name)
            .Select(d => new DepartmentSummaryDto(d.Id, d.BranchId, d.Code, d.Name, d.Type, d.CostCenterCode, d.IsActive))
            .ToListAsync(ct);

        return Ok(new { success = true, data = items });
    }

    [HttpPost("{branchId:guid}/departments")]
    [HasPermission(Permissions.Identity.DepartmentManage)]
    public async Task<IActionResult> CreateDepartment(Guid branchId, [FromBody] CreateDepartmentDto dto, CancellationToken ct = default)
    {
        var branch = await _db.Branches.FirstOrDefaultAsync(b => b.Id == branchId, ct);
        if (branch == null)
            return NotFound(new { success = false, message = "Branch not found." });

        var normalizedCode = dto.Code.Trim().ToUpperInvariant();
        if (await _db.Departments.AnyAsync(d => d.BranchId == branchId && d.Code == normalizedCode, ct))
            return BadRequest(new { success = false, message = $"Department code '{normalizedCode}' already exists in this branch." });

        var department = new Department
        {
            OrganizationId = branch.OrganizationId,
            BranchId = branchId,
            Code = normalizedCode,
            Name = dto.Name.Trim(),
            Type = dto.Type.Trim().ToUpperInvariant(),
            CostCenterCode = dto.CostCenterCode?.Trim(),
            IsActive = true
        };

        _db.Departments.Add(department);
        await _db.SaveChangesAsync(ct);

        var summary = new DepartmentSummaryDto(
            department.Id, department.BranchId, department.Code, department.Name,
            department.Type, department.CostCenterCode, department.IsActive);

        return Ok(new { success = true, data = summary });
    }
}

[ApiController]
[Route("api/v1/rbac")]
public sealed class RbacV1Controller : ControllerBase
{
    private readonly IdentityModuleDbContext _db;
    private readonly IPermissionResolver _permissionResolver;
    private readonly IExecutionContext _executionContext;

    public RbacV1Controller(
        IdentityModuleDbContext db,
        IPermissionResolver permissionResolver,
        IExecutionContext executionContext)
    {
        _db = db;
        _permissionResolver = permissionResolver;
        _executionContext = executionContext;
    }

    [HttpGet("roles")]
    [HasPermission(Permissions.Identity.RoleRead)]
    public async Task<IActionResult> GetRoles(CancellationToken ct = default)
    {
        var roles = await _db.Roles
            .AsNoTracking()
            .Include(r => r.RolePermissions)
            .ThenInclude(rp => rp.Permission)
            .OrderBy(r => r.Name)
            .ToListAsync(ct);

        var result = roles.Select(r => new RoleSummaryDto(
            r.Id,
            r.Name,
            r.Description,
            r.IsSystemRole,
            r.RolePermissions.Select(rp => rp.Permission.Code).OrderBy(c => c).ToList()));

        return Ok(new { success = true, data = result });
    }

    [HttpGet("my-permissions")]
    [Authorize]
    public async Task<IActionResult> GetMyPermissions(CancellationToken ct = default)
    {
        if (!_executionContext.UserId.HasValue)
            return Unauthorized();

        var perms = await _permissionResolver.GetPermissionsAsync(
            _executionContext.UserId.Value,
            _executionContext.BranchId,
            _executionContext.Role,
            ct);

        var branchAssignments = await _db.UserBranchRoles
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(x => x.Branch)
            .Include(x => x.Role)
            .Where(x => !x.IsDeleted && x.IsActive && x.UserId == _executionContext.UserId.Value)
            .Select(x => new
            {
                branchId = x.BranchId,
                branchCode = x.Branch.Code,
                branchName = x.Branch.Name,
                role = x.Role.Name,
                departmentId = x.DepartmentId
            })
            .ToListAsync(ct);

        return Ok(new
        {
            success = true,
            data = new
            {
                userId = _executionContext.UserId.Value,
                organizationId = _executionContext.OrganizationId,
                activeBranchId = _executionContext.BranchId,
                permissions = perms.OrderBy(p => p).ToList(),
                branchAssignments
            }
        });
    }

    [HttpPost("assignments")]
    [HasPermission(Permissions.Identity.RoleManage)]
    public async Task<IActionResult> AssignBranchRole([FromBody] AssignBranchRoleDto dto, CancellationToken ct = default)
    {
        var branch = await _db.Branches.FirstOrDefaultAsync(b => b.Id == dto.BranchId, ct);
        if (branch == null)
            return NotFound(new { success = false, message = "Branch not found." });

        var role = await _db.Roles.FirstOrDefaultAsync(r => r.Name == dto.RoleName, ct);
        if (role == null)
            return NotFound(new { success = false, message = $"Role '{dto.RoleName}' not found." });

        var existing = await _db.UserBranchRoles
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.UserId == dto.UserId && x.BranchId == dto.BranchId && x.RoleId == role.Id, ct);

        if (existing != null)
        {
            existing.IsDeleted = false;
            existing.DeletedAtUtc = null;
            existing.IsActive = true;
            existing.DepartmentId = dto.DepartmentId;
        }
        else
        {
            _db.UserBranchRoles.Add(new UserBranchRole
            {
                OrganizationId = branch.OrganizationId,
                UserId = dto.UserId,
                BranchId = dto.BranchId,
                RoleId = role.Id,
                DepartmentId = dto.DepartmentId,
                IsActive = true
            });
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true, message = $"Assigned role '{role.Name}' on branch '{branch.Code}'." });
    }
}

[ApiController]
[Route("api/v1/staff")]
public sealed class StaffV1Controller : ControllerBase
{
    private readonly IdentityModuleDbContext _db;
    private readonly IExecutionContext _executionContext;

    public StaffV1Controller(IdentityModuleDbContext db, IExecutionContext executionContext)
    {
        _db = db;
        _executionContext = executionContext;
    }

    [HttpGet]
    [HasPermission(Permissions.Identity.StaffRead)]
    public async Task<IActionResult> GetStaff([FromQuery] Guid? branchId = null, [FromQuery] string? specialization = null, CancellationToken ct = default)
    {
        var query = _db.StaffProfiles.AsNoTracking()
            .Where(s => s.OrganizationId == _executionContext.OrganizationId);

        var targetBranch = branchId ?? (_executionContext.BypassBranchFilter ? null : _executionContext.BranchId);
        if (targetBranch.HasValue)
            query = query.Where(s => s.PrimaryBranchId == targetBranch.Value);

        if (!string.IsNullOrWhiteSpace(specialization))
        {
            var lower = specialization.Trim().ToLower();
            query = query.Where(s => s.Specialization != null && s.Specialization.ToLower().Contains(lower));
        }

        var items = await query
            .OrderBy(s => s.EmployeeCode)
            .Select(s => new StaffSummaryDto(
                s.Id, s.UserId, s.EmployeeCode, s.PrimaryBranchId, s.PrimaryDepartmentId,
                s.Designation, s.Specialization, s.MedicalLicenseNo, s.LicenseExpiryDate,
                s.ConsultationFee, s.FollowUpFee, s.IsAvailableForOpd))
            .ToListAsync(ct);

        return Ok(new { success = true, data = items });
    }

    [HttpPost]
    [HasPermission(Permissions.Identity.StaffCreate)]
    public async Task<IActionResult> CreateStaffProfile([FromBody] CreateStaffProfileDto dto, CancellationToken ct = default)
    {
        if (!await _db.Branches.AnyAsync(b => b.Id == dto.PrimaryBranchId, ct))
            return BadRequest(new { success = false, message = "Primary branch not found." });

        var empCode = dto.EmployeeCode.Trim().ToUpperInvariant();
        if (await _db.StaffProfiles.AnyAsync(s => s.UserId == dto.UserId || s.EmployeeCode == empCode, ct))
            return BadRequest(new { success = false, message = "Staff profile already exists for this user or employee code." });

        var profile = new StaffProfile
        {
            OrganizationId = _executionContext.OrganizationId,
            UserId = dto.UserId,
            EmployeeCode = empCode,
            PrimaryBranchId = dto.PrimaryBranchId,
            PrimaryDepartmentId = dto.PrimaryDepartmentId,
            Designation = dto.Designation.Trim(),
            Specialization = dto.Specialization?.Trim(),
            MedicalLicenseNo = dto.MedicalLicenseNo?.Trim(),
            LicenseExpiryDate = dto.LicenseExpiryDate,
            ConsultationFee = dto.ConsultationFee,
            FollowUpFee = dto.FollowUpFee,
            IsAvailableForOpd = dto.IsAvailableForOpd
        };

        _db.StaffProfiles.Add(profile);
        await _db.SaveChangesAsync(ct);

        var summary = new StaffSummaryDto(
            profile.Id, profile.UserId, profile.EmployeeCode, profile.PrimaryBranchId, profile.PrimaryDepartmentId,
            profile.Designation, profile.Specialization, profile.MedicalLicenseNo, profile.LicenseExpiryDate,
            profile.ConsultationFee, profile.FollowUpFee, profile.IsAvailableForOpd);

        return Ok(new { success = true, data = summary });
    }
}

public sealed class CreateBranchDto
{
    [Required, MaxLength(20)] public string Code { get; set; } = string.Empty;
    [Required, MaxLength(150)] public string Name { get; set; } = string.Empty;
    [MaxLength(400)] public string? Address { get; set; }
    [MaxLength(30)] public string? Phone { get; set; }
    [EmailAddress, MaxLength(100)] public string? Email { get; set; }
    [MaxLength(80)] public string? LicenseNumber { get; set; }
}

public sealed class CreateDepartmentDto
{
    [Required, MaxLength(20)] public string Code { get; set; } = string.Empty;
    [Required, MaxLength(100)] public string Name { get; set; } = string.Empty;
    [Required, MaxLength(30)] public string Type { get; set; } = "CLINICAL";
    [MaxLength(30)] public string? CostCenterCode { get; set; }
}

public sealed class AssignBranchRoleDto
{
    [Required] public Guid UserId { get; set; }
    [Required] public Guid BranchId { get; set; }
    [Required, MaxLength(60)] public string RoleName { get; set; } = string.Empty;
    public Guid? DepartmentId { get; set; }
}

public sealed class CreateStaffProfileDto
{
    [Required] public Guid UserId { get; set; }
    [Required, MaxLength(30)] public string EmployeeCode { get; set; } = string.Empty;
    [Required] public Guid PrimaryBranchId { get; set; }
    public Guid? PrimaryDepartmentId { get; set; }
    [Required, MaxLength(80)] public string Designation { get; set; } = string.Empty;
    [MaxLength(100)] public string? Specialization { get; set; }
    [MaxLength(80)] public string? MedicalLicenseNo { get; set; }
    public DateOnly? LicenseExpiryDate { get; set; }
    [Range(0, 100000)] public decimal ConsultationFee { get; set; }
    [Range(0, 100000)] public decimal FollowUpFee { get; set; }
    public bool IsAvailableForOpd { get; set; } = true;
}

using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Modules.Identity.Module.Data;
using HospitalErp.Modules.Identity.Module.Domain;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalErp.Modules.Identity.Module.Services;

public sealed class IdentityModuleSeeder : IIdentityModuleSeeder
{
    public static readonly Guid DefaultBranchId = Guid.Parse("01900000-0000-7000-8000-000000000010");
    private readonly IdentityModuleDbContext _db;

    public IdentityModuleSeeder(IdentityModuleDbContext db)
    {
        _db = db;
    }

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var orgId = HttpExecutionContext.DefaultOrganizationId;

        if (!await _db.Organizations.IgnoreQueryFilters().AnyAsync(o => o.Id == orgId, ct))
        {
            _db.Organizations.Add(Organization.Create(orgId, "PatientCare Health Network", "PCN", "USD", "UTC"));
            await _db.SaveChangesAsync(ct);
        }

        if (!await _db.Branches.IgnoreQueryFilters().AnyAsync(b => b.Id == DefaultBranchId, ct))
        {
            _db.Branches.Add(Branch.Create(
                DefaultBranchId,
                orgId,
                "MAIN",
                "Main Hospital Campus",
                "100 Medical Center Blvd",
                "+1-800-555-0100",
                "main@hospital.com",
                "LIC-MAIN-001"));
            await _db.SaveChangesAsync(ct);
        }

        // Seed Core Hospital Departments on Main Branch
        var defaultDepartments = new (string Code, string Name, string Type, string CostCenter)[]
        {
            ("OPD", "Outpatient Department", "CLINICAL", "CC-OPD-01"),
            ("ER", "Emergency & Casualty", "EMERGENCY", "CC-ER-01"),
            ("PHARM", "Hospital Pharmacy", "PHARMACY", "CC-PHARM-01"),
            ("LAB", "Clinical Pathology & Lab", "DIAGNOSTIC", "CC-LAB-01"),
            ("ADMIN", "Hospital Administration", "ADMIN", "CC-ADM-01")
        };

        foreach (var dept in defaultDepartments)
        {
            var exists = await _db.Departments.IgnoreQueryFilters()
                .AnyAsync(d => d.BranchId == DefaultBranchId && d.Code == dept.Code, ct);
            if (!exists)
            {
                _db.Departments.Add(new Department
                {
                    OrganizationId = orgId,
                    BranchId = DefaultBranchId,
                    Code = dept.Code,
                    Name = dept.Name,
                    Type = dept.Type,
                    CostCenterCode = dept.CostCenter,
                    IsActive = true
                });
            }
        }

        await _db.SaveChangesAsync(ct);

        // Seed Permissions & 12 Hospital Roles Matrix
        var roleMatrix = BuildRolePermissionMatrix();
        var allPermCodes = roleMatrix.Values.SelectMany(x => x).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var existingPerms = await _db.Permissions.IgnoreQueryFilters().ToDictionaryAsync(p => p.Code, StringComparer.OrdinalIgnoreCase, ct);
        foreach (var code in allPermCodes)
        {
            if (!existingPerms.ContainsKey(code))
            {
                var module = code == Permissions.All ? "system" : code.Split('.')[0];
                var perm = new Permission { Code = code, Module = module, Description = $"Permission {code}" };
                _db.Permissions.Add(perm);
                existingPerms[code] = perm;
            }
        }
        await _db.SaveChangesAsync(ct);

        var existingRoles = await _db.Roles.IgnoreQueryFilters()
            .Include(r => r.RolePermissions)
            .ToDictionaryAsync(r => r.Name, StringComparer.OrdinalIgnoreCase, ct);

        foreach (var (roleName, permCodes) in roleMatrix)
        {
            if (!existingRoles.TryGetValue(roleName, out var role))
            {
                role = new Role
                {
                    Name = roleName,
                    Description = $"System role: {roleName}",
                    IsSystemRole = true
                };
                _db.Roles.Add(role);
                await _db.SaveChangesAsync(ct);
                existingRoles[roleName] = role;
            }

            var assignedIds = role.RolePermissions.Select(rp => rp.PermissionId).ToHashSet();
            foreach (var code in permCodes)
            {
                var permId = existingPerms[code].Id;
                if (!assignedIds.Contains(permId))
                {
                    _db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permId });
                    assignedIds.Add(permId);
                }
            }
        }

        await _db.SaveChangesAsync(ct);
    }

    public static Dictionary<string, string[]> BuildRolePermissionMatrix() => new(StringComparer.OrdinalIgnoreCase)
    {
        [HospitalRoles.SuperAdmin] = new[] { Permissions.All },
        [HospitalRoles.BranchAdmin] = new[]
        {
            Permissions.Identity.BranchRead, Permissions.Identity.BranchManage,
            Permissions.Identity.DepartmentRead, Permissions.Identity.DepartmentManage,
            Permissions.Identity.StaffRead, Permissions.Identity.StaffCreate, Permissions.Identity.StaffManage,
            Permissions.Identity.RoleRead, Permissions.Identity.RoleManage,
            Permissions.Patients.MpiRead, Permissions.Patients.MpiCreate, Permissions.Patients.MpiUpdate, Permissions.Patients.MpiMerge,
            Permissions.Outpatient.AppointmentRead, Permissions.Outpatient.AppointmentManage, Permissions.Outpatient.ScheduleManageAll,
            Permissions.Billing.TariffManage, Permissions.Billing.InvoiceRead, Permissions.Billing.DiscountApprove, Permissions.Billing.RefundApprove,
            Permissions.Audit.LogsRead, Permissions.Audit.PhiAccessRead,
            Permissions.Reports.BranchRead,
            Permissions.Ipd.WardRead, Permissions.Ipd.WardManage, Permissions.Ipd.AdmissionRead, Permissions.Ipd.AdmissionCreate, Permissions.Ipd.BedTransfer,
            Permissions.Emergency.VisitRead, Permissions.Emergency.VisitRegister,
            Permissions.Radiology.CatalogManage, Permissions.Radiology.OrderRead, Permissions.Radiology.ReportRead,
            Permissions.Fhir.ResourceRead,
            Permissions.Finance.JournalRead, Permissions.Finance.ReportRead, Permissions.Finance.PeriodClose,
            Permissions.Insurance.PayerManage, Permissions.Insurance.PolicyManage, Permissions.Insurance.PreAuthManage,
            Permissions.Insurance.ClaimRead, Permissions.Insurance.ClaimSubmit, Permissions.Insurance.ClaimSettle,
            Permissions.Procurement.VendorManage, Permissions.Procurement.RequisitionCreate, Permissions.Procurement.RequisitionApprove,
            Permissions.Procurement.PurchaseOrderManage, Permissions.Procurement.GrnReceive,
            Permissions.Assets.AssetRead, Permissions.Assets.AssetManage, Permissions.Assets.MaintenanceExecute,
            Permissions.Hr.RosterRead, Permissions.Hr.RosterManage, Permissions.Hr.LeaveManage, Permissions.Hr.PayrollRun, Permissions.Hr.PayrollRead
        },
        [HospitalRoles.Doctor] = new[]
        {
            Permissions.Identity.BranchRead, Permissions.Identity.DepartmentRead, Permissions.Identity.StaffRead,
            Permissions.Patients.MpiRead, Permissions.Patients.AllergyManage, Permissions.Patients.ConsentManage,
            Permissions.Outpatient.AppointmentRead, Permissions.Outpatient.ScheduleManageOwn, Permissions.Outpatient.QueueRead, Permissions.Outpatient.QueueManage,
            Permissions.Clinical.EncounterRead, Permissions.Clinical.EncounterWrite, Permissions.Clinical.NoteSign,
            Permissions.Clinical.VitalsWrite, Permissions.Clinical.OrderCreate, Permissions.Clinical.HistoryReadCrossBranch,
            Permissions.Pharmacy.FormularyRead, Permissions.Pharmacy.RefillRead, Permissions.Pharmacy.RefillDecide,
            Permissions.Laboratory.OrderRead, Permissions.Laboratory.ResultRead,
            Permissions.Ipd.WardRead, Permissions.Ipd.AdmissionRead, Permissions.Ipd.AdmissionCreate, Permissions.Ipd.BedTransfer, Permissions.Ipd.DischargeExecute,
            Permissions.Emergency.VisitRead, Permissions.Emergency.TriageAssign, Permissions.Emergency.DispositionExecute,
            Permissions.Radiology.OrderRead, Permissions.Radiology.ReportDraft, Permissions.Radiology.ReportFinalize, Permissions.Radiology.ReportRead,
            Permissions.Fhir.ResourceRead,
            Permissions.Audit.BreakGlassInvoke
        },
        [HospitalRoles.Nurse] = new[]
        {
            Permissions.Identity.BranchRead, Permissions.Identity.DepartmentRead,
            Permissions.Patients.MpiRead, Permissions.Patients.AllergyManage, Permissions.Patients.ConsentManage,
            Permissions.Outpatient.AppointmentRead, Permissions.Outpatient.QueueRead, Permissions.Outpatient.TriageRecord,
            Permissions.Clinical.EncounterRead, Permissions.Clinical.VitalsWrite,
            Permissions.Laboratory.OrderRead, Permissions.Laboratory.SampleCollect,
            Permissions.Ipd.WardRead, Permissions.Ipd.AdmissionRead, Permissions.Ipd.BedTransfer, Permissions.Ipd.MarAdminister, Permissions.Ipd.NursingNoteWrite,
            Permissions.Emergency.VisitRead, Permissions.Emergency.VisitRegister, Permissions.Emergency.TriageAssign,
            Permissions.Radiology.OrderRead, Permissions.Radiology.StudyAcquire,
            Permissions.Audit.BreakGlassInvoke
        },
        [HospitalRoles.Receptionist] = new[]
        {
            Permissions.Identity.BranchRead, Permissions.Identity.DepartmentRead, Permissions.Identity.StaffRead,
            Permissions.Patients.MpiRead, Permissions.Patients.MpiCreate, Permissions.Patients.MpiUpdate, Permissions.Patients.ConsentManage,
            Permissions.Outpatient.AppointmentRead, Permissions.Outpatient.AppointmentManage, Permissions.Outpatient.QueueRead, Permissions.Outpatient.QueueManage,
            Permissions.Ipd.WardRead, Permissions.Ipd.AdmissionRead, Permissions.Ipd.AdmissionCreate,
            Permissions.Emergency.VisitRead, Permissions.Emergency.VisitRegister,
            Permissions.Billing.InvoiceRead, Permissions.Billing.PaymentCollect
        },
        [HospitalRoles.Pharmacist] = new[]
        {
            Permissions.Identity.BranchRead,
            Permissions.Patients.MpiRead,
            Permissions.Pharmacy.FormularyRead, Permissions.Pharmacy.FormularyManage, Permissions.Pharmacy.BatchManage,
            Permissions.Pharmacy.DispenseExecute, Permissions.Pharmacy.RefillRead, Permissions.Pharmacy.RefillDecide,
            Permissions.Billing.ChargePost
        },
        [HospitalRoles.LabTechnician] = new[]
        {
            Permissions.Identity.BranchRead,
            Permissions.Patients.MpiRead,
            Permissions.Laboratory.OrderRead, Permissions.Laboratory.SampleCollect, Permissions.Laboratory.ResultEnter
        },
        [HospitalRoles.Pathologist] = new[]
        {
            Permissions.Identity.BranchRead,
            Permissions.Patients.MpiRead,
            Permissions.Laboratory.CatalogManage, Permissions.Laboratory.OrderRead,
            Permissions.Laboratory.SampleCollect, Permissions.Laboratory.ResultEnter,
            Permissions.Laboratory.ResultVerify, Permissions.Laboratory.ResultRead
        },
        [HospitalRoles.BillingCashier] = new[]
        {
            Permissions.Identity.BranchRead,
            Permissions.Patients.MpiRead,
            Permissions.Billing.InvoiceRead, Permissions.Billing.InvoiceCreate,
            Permissions.Billing.ChargePost, Permissions.Billing.PaymentCollect, Permissions.Billing.ShiftManage,
            Permissions.Insurance.PolicyManage, Permissions.Insurance.PreAuthManage, Permissions.Insurance.ClaimRead, Permissions.Insurance.ClaimSubmit
        },
        [HospitalRoles.BillingSupervisor] = new[]
        {
            Permissions.Identity.BranchRead,
            Permissions.Patients.MpiRead,
            Permissions.Billing.TariffManage, Permissions.Billing.InvoiceRead, Permissions.Billing.InvoiceCreate,
            Permissions.Billing.ChargePost, Permissions.Billing.PaymentCollect, Permissions.Billing.ShiftManage,
            Permissions.Billing.DiscountApprove, Permissions.Billing.RefundApprove, Permissions.Billing.InvoiceVoid,
            Permissions.Insurance.PayerManage, Permissions.Insurance.PolicyManage, Permissions.Insurance.PreAuthManage,
            Permissions.Insurance.ClaimRead, Permissions.Insurance.ClaimSubmit, Permissions.Insurance.ClaimSettle,
            Permissions.Finance.AccountManage, Permissions.Finance.JournalRead, Permissions.Finance.JournalPost,
            Permissions.Finance.ReportRead, Permissions.Finance.PeriodClose,
            Permissions.Reports.BranchRead
        },
        [HospitalRoles.Storekeeper] = new[]
        {
            Permissions.Identity.BranchRead,
            Permissions.Pharmacy.FormularyRead, Permissions.Pharmacy.BatchManage,
            Permissions.Inventory.StockRead, Permissions.Inventory.StockTransfer,
            Permissions.Procurement.VendorManage, Permissions.Procurement.RequisitionCreate,
            Permissions.Procurement.PurchaseOrderManage, Permissions.Procurement.GrnReceive,
            Permissions.Assets.AssetRead, Permissions.Assets.AssetManage, Permissions.Assets.MaintenanceExecute
        },
        [HospitalRoles.Patient] = new[]
        {
            Permissions.Portal.ProfileSelf, Permissions.Portal.AppointmentSelf,
            Permissions.Portal.RecordsSelf, Permissions.Portal.PrescriptionsSelf,
            Permissions.Portal.InvoicesSelf, Permissions.Portal.LabResultsSelf
        }
    };
}

public sealed class DatabasePermissionResolver : IPermissionResolver
{
    private readonly IdentityModuleDbContext _db;

    public DatabasePermissionResolver(IdentityModuleDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlySet<string>> GetPermissionsAsync(
        Guid userId,
        Guid? branchId,
        string? legacyRole,
        CancellationToken ct = default)
    {
        var assignmentQuery = _db.UserBranchRoles
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(ubr => !ubr.IsDeleted && ubr.IsActive && ubr.UserId == userId);

        if (branchId.HasValue)
        {
            assignmentQuery = assignmentQuery.Where(ubr => ubr.BranchId == branchId.Value);
        }

        var dbPermissions = await assignmentQuery
            .SelectMany(ubr => ubr.Role.RolePermissions)
            .Select(rp => rp.Permission.Code)
            .Distinct()
            .ToListAsync(ct);

        var result = new HashSet<string>(dbPermissions, StringComparer.OrdinalIgnoreCase);

        // Seamless bridge for existing JWT role claims before explicit branch assignments are migrated
        if (!string.IsNullOrWhiteSpace(legacyRole))
        {
            var mappedRoleName = legacyRole.Equals("Admin", StringComparison.OrdinalIgnoreCase)
                ? HospitalRoles.SuperAdmin
                : legacyRole;

            var rolePerms = await _db.Roles
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(r => !r.IsDeleted && r.Name == mappedRoleName)
                .SelectMany(r => r.RolePermissions)
                .Select(rp => rp.Permission.Code)
                .ToListAsync(ct);

            foreach (var p in rolePerms)
                result.Add(p);

            // Fallback in-memory matrix if roles table not yet seeded in lightweight unit tests
            if (result.Count == 0 && IdentityModuleSeeder.BuildRolePermissionMatrix().TryGetValue(mappedRoleName, out var fallback))
            {
                foreach (var p in fallback)
                    result.Add(p);
            }
        }

        return result;
    }
}

public sealed class IdentityQueryService : IBranchQueryApi, IStaffQueryApi
{
    private readonly IdentityModuleDbContext _db;

    public IdentityQueryService(IdentityModuleDbContext db)
    {
        _db = db;
    }

    public Task<bool> BranchExistsAsync(Guid branchId, CancellationToken ct = default) =>
        _db.Branches.AsNoTracking().AnyAsync(b => b.Id == branchId && b.IsActive, ct);

    public Task<BranchSummaryDto?> GetBranchByIdAsync(Guid branchId, CancellationToken ct = default) =>
        _db.Branches.AsNoTracking()
            .Where(b => b.Id == branchId)
            .Select(b => new BranchSummaryDto(
                b.Id, b.OrganizationId, b.Code, b.Name, b.Address, b.Phone, b.Email, b.LicenseNumber, b.IsActive))
            .FirstOrDefaultAsync(ct);

    public async Task<Guid> GetDefaultBranchIdAsync(CancellationToken ct = default)
    {
        var first = await _db.Branches.AsNoTracking().OrderBy(b => b.CreatedAtUtc).Select(b => b.Id).FirstOrDefaultAsync(ct);
        return first == Guid.Empty ? IdentityModuleSeeder.DefaultBranchId : first;
    }

    public Task<StaffSummaryDto?> GetStaffByUserIdAsync(Guid userId, CancellationToken ct = default) =>
        _db.StaffProfiles.AsNoTracking()
            .Where(s => s.UserId == userId)
            .Select(s => new StaffSummaryDto(
                s.Id, s.UserId, s.EmployeeCode, s.PrimaryBranchId, s.PrimaryDepartmentId,
                s.Designation, s.Specialization, s.MedicalLicenseNo, s.LicenseExpiryDate,
                s.ConsultationFee, s.FollowUpFee, s.IsAvailableForOpd))
            .FirstOrDefaultAsync(ct);
}

public static class IdentityModuleRegistration
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<IdentityModuleDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", IdentityModuleDbContext.Schema));
            options.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });

        services.AddScoped<IIdentityModuleSeeder, IdentityModuleSeeder>();
        services.AddScoped<IPermissionResolver, DatabasePermissionResolver>();
        services.AddScoped<IdentityQueryService>();
        services.AddScoped<IBranchQueryApi>(sp => sp.GetRequiredService<IdentityQueryService>());
        services.AddScoped<IStaffQueryApi>(sp => sp.GetRequiredService<IdentityQueryService>());
        return services;
    }
}

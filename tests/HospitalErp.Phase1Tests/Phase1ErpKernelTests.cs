using System.Security.Claims;
using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Audit.Contracts;
using HospitalErp.Modules.Audit.Module.Data;
using HospitalErp.Modules.Audit.Module.Services;
using HospitalErp.Modules.Identity.Module.Data;
using HospitalErp.Modules.Identity.Module.Domain;
using HospitalErp.Modules.Identity.Module.Services;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Modules.Patients.Module.Data;
using HospitalErp.Modules.Patients.Module.Domain;
using HospitalErp.Modules.Patients.Module.Services;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;

namespace HospitalErp.Phase1Tests;

internal sealed class TestExecutionContext : IExecutionContext
{
    public Guid? UserId { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; } = HttpExecutionContext.DefaultOrganizationId;
    public Guid? BranchId { get; set; } = IdentityModuleSeeder.DefaultBranchId;
    public string? Role { get; set; } = HospitalRoles.SuperAdmin;
    public string? IpAddress { get; set; } = "10.0.0.15";
    public string CorrelationId { get; set; } = "corr-test-1";
    public bool IsAuthenticated { get; set; } = true;
    public bool BypassBranchFilter { get; set; }
}

public class Phase1ErpKernelTests
{
    private static ServiceProvider BuildTestServiceProvider(TestExecutionContext execCtx, string dbPrefix)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IExecutionContext>(execCtx);
        services.AddScoped<AuditableSoftDeleteInterceptor>();

        services.AddDbContext<AuditDbContext>(opt => opt.UseInMemoryDatabase($"{dbPrefix}_audit"));
        services.AddScoped<AuditSinkService>();
        services.AddScoped<IAuditSink>(sp => sp.GetRequiredService<AuditSinkService>());
        services.AddScoped<IPhiAccessLogger>(sp => sp.GetRequiredService<AuditSinkService>());
        services.AddScoped<IOutboxProcessor>(sp => sp.GetRequiredService<AuditSinkService>());

        services.AddDbContext<IdentityModuleDbContext>((sp, opt) =>
        {
            opt.UseInMemoryDatabase($"{dbPrefix}_identity");
            opt.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });
        services.AddScoped<IdentityModuleSeeder>();
        services.AddScoped<IPermissionResolver, DatabasePermissionResolver>();
        services.AddScoped<PermissionAuthorizationHandler>();

        services.AddDbContext<PatientsModuleDbContext>((sp, opt) =>
        {
            opt.UseInMemoryDatabase($"{dbPrefix}_patients");
            opt.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });
        services.AddScoped<IMrnGenerator, SequenceMrnGenerator>();
        services.AddScoped<IPatientQueryApi, PatientMpiQueryService>();

        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task IdentitySeeder_SeedsDefaultOrgBranchDepartmentsAndAll12RolesIdempotently()
    {
        var ctx = new TestExecutionContext { BypassBranchFilter = true };
        using var sp = BuildTestServiceProvider(ctx, Guid.NewGuid().ToString());
        using var scope = sp.CreateScope();

        var seeder = scope.ServiceProvider.GetRequiredService<IdentityModuleSeeder>();
        await seeder.SeedAsync();
        await seeder.SeedAsync(); // Idempotent second run

        var db = scope.ServiceProvider.GetRequiredService<IdentityModuleDbContext>();
        Assert.Equal(1, await db.Organizations.CountAsync());
        Assert.Equal(1, await db.Branches.CountAsync());
        Assert.Equal(5, await db.Departments.CountAsync());
        Assert.Equal(12, await db.Roles.CountAsync());
        Assert.True(await db.Permissions.CountAsync() >= 30);
    }

    [Fact]
    public async Task PermissionResolver_EnforcesBranchScopedRoleAssignments()
    {
        var dbPrefix = Guid.NewGuid().ToString();
        var ctx = new TestExecutionContext { BypassBranchFilter = true };
        using var sp = BuildTestServiceProvider(ctx, dbPrefix);
        using var scope = sp.CreateScope();

        var seeder = scope.ServiceProvider.GetRequiredService<IdentityModuleSeeder>();
        await seeder.SeedAsync();

        var db = scope.ServiceProvider.GetRequiredService<IdentityModuleDbContext>();
        var branchA = IdentityModuleSeeder.DefaultBranchId;
        var branchB = Branch.Create(null, ctx.OrganizationId, "WEST", "West Wing Hospital");
        db.Branches.Add(branchB);
        await db.SaveChangesAsync();

        var pharmacistRole = await db.Roles.FirstAsync(r => r.Name == HospitalRoles.Pharmacist);
        var staffUserId = Guid.NewGuid();
        db.UserBranchRoles.Add(new UserBranchRole
        {
            OrganizationId = ctx.OrganizationId,
            UserId = staffUserId,
            BranchId = branchA,
            RoleId = pharmacistRole.Id,
            IsActive = true
        });
        await db.SaveChangesAsync();

        var resolver = scope.ServiceProvider.GetRequiredService<IPermissionResolver>();

        var permsOnA = await resolver.GetPermissionsAsync(staffUserId, branchA, legacyRole: null);
        var permsOnB = await resolver.GetPermissionsAsync(staffUserId, branchB.Id, legacyRole: null);

        Assert.Contains(Permissions.Pharmacy.DispenseExecute, permsOnA);
        Assert.DoesNotContain(Permissions.Billing.RefundApprove, permsOnA);
        Assert.Empty(permsOnB); // No assignment on Branch B
    }

    [Fact]
    public async Task PermissionAuthorizationHandler_GrantsAuthorizedAndDeniesUnauthorized()
    {
        var ctx = new TestExecutionContext { BypassBranchFilter = true };
        using var sp = BuildTestServiceProvider(ctx, Guid.NewGuid().ToString());
        using var scope = sp.CreateScope();

        await scope.ServiceProvider.GetRequiredService<IdentityModuleSeeder>().SeedAsync();
        var handler = scope.ServiceProvider.GetRequiredService<PermissionAuthorizationHandler>();

        var nursePrincipal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, HospitalRoles.Nurse)
        }, "TestAuth"));

        var allowedReq = new PermissionRequirement(Permissions.Outpatient.TriageRecord);
        var allowedCtx = new AuthorizationHandlerContext(new[] { allowedReq }, nursePrincipal, null);
        await handler.HandleAsync(allowedCtx);
        Assert.True(allowedCtx.HasSucceeded);

        var deniedReq = new PermissionRequirement(Permissions.Billing.RefundApprove);
        var deniedCtx = new AuthorizationHandlerContext(new[] { deniedReq }, nursePrincipal, null);
        await handler.HandleAsync(deniedCtx);
        Assert.False(deniedCtx.HasSucceeded);
    }

    [Fact]
    public async Task BranchQueryFilter_IsolatesBranchScopedDepartmentsForNonSuperAdmin()
    {
        var dbPrefix = Guid.NewGuid().ToString();
        var branchAId = Guid.CreateVersion7();
        var branchBId = Guid.CreateVersion7();

        // Seed two branches as SuperAdmin (bypass filter)
        var adminCtx = new TestExecutionContext { BypassBranchFilter = true };
        using (var spSeed = BuildTestServiceProvider(adminCtx, dbPrefix))
        using (var scope = spSeed.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityModuleDbContext>();
            db.Branches.AddRange(
                Branch.Create(branchAId, adminCtx.OrganizationId, "BR-A", "Branch A"),
                Branch.Create(branchBId, adminCtx.OrganizationId, "BR-B", "Branch B"));
            db.Departments.AddRange(
                new Department { OrganizationId = adminCtx.OrganizationId, BranchId = branchAId, Code = "CARD-A", Name = "Cardiology A", Type = "CLINICAL" },
                new Department { OrganizationId = adminCtx.OrganizationId, BranchId = branchBId, Code = "CARD-B", Name = "Cardiology B", Type = "CLINICAL" });
            await db.SaveChangesAsync();
        }

        // Query as Branch A staff (BypassBranchFilter = false)
        var branchACtx = new TestExecutionContext
        {
            BranchId = branchAId,
            Role = HospitalRoles.Receptionist,
            BypassBranchFilter = false
        };
        using (var spBranchA = BuildTestServiceProvider(branchACtx, dbPrefix))
        using (var scope = spBranchA.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityModuleDbContext>();
            var visible = await db.Departments.ToListAsync();
            Assert.Single(visible);
            Assert.Equal("CARD-A", visible[0].Code);
        }
    }

    [Fact]
    public async Task PatientsMpi_GeneratesSequentialMrns_SoftDeletes_Audits_MasksSensitiveFields_AndWritesOutbox()
    {
        var dbPrefix = Guid.NewGuid().ToString();
        var actorId = Guid.NewGuid();
        var ctx = new TestExecutionContext { UserId = actorId, BypassBranchFilter = true };

        using var sp = BuildTestServiceProvider(ctx, dbPrefix);
        using var scope = sp.CreateScope();

        var patientsDb = scope.ServiceProvider.GetRequiredService<PatientsModuleDbContext>();
        var auditDb = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var mrnGen = scope.ServiceProvider.GetRequiredService<IMrnGenerator>();
        var outbox = scope.ServiceProvider.GetRequiredService<IOutboxProcessor>();

        var mrn1 = await mrnGen.NextMrnAsync(ctx.OrganizationId);
        var mrn2 = await mrnGen.NextMrnAsync(ctx.OrganizationId);

        Assert.EndsWith("-000001", mrn1);
        Assert.EndsWith("-000002", mrn2);

        // Register two walk-in patients (UserId == null) without collision
        var p1 = MpiPatient.Register(ctx.OrganizationId, IdentityModuleSeeder.DefaultBranchId, mrn1, "Alice", "Carter", new DateOnly(1991, 4, 12), "Female");
        p1.NationalIdEncrypted = "SECRET-SSN-VALUE";
        var p2 = MpiPatient.Register(ctx.OrganizationId, IdentityModuleSeeder.DefaultBranchId, mrn2, "Bob", "Miller", new DateOnly(1984, 9, 2), "Male");

        patientsDb.Patients.AddRange(p1, p2);
        await patientsDb.SaveChangesAsync();

        // Soft-delete p2 via Remove() -> must become IsDeleted = true, hidden by global filter
        patientsDb.Patients.Remove(p2);
        await patientsDb.SaveChangesAsync();

        var activePatients = await patientsDb.Patients.ToListAsync();
        Assert.Single(activePatients);
        Assert.Equal(mrn1, activePatients[0].Mrn);

        var archivedP2 = await patientsDb.Patients.IgnoreQueryFilters().FirstAsync(p => p.Id == p2.Id);
        Assert.True(archivedP2.IsDeleted);
        Assert.Equal(actorId, archivedP2.DeletedByUserId);

        // Verify immutable AuditLog entries & sensitive field redaction
        var auditLogs = await auditDb.AuditLogs.ToListAsync();
        Assert.Contains(auditLogs, l => l.EntityName == nameof(MpiPatient) && l.Action == "Insert" && l.NewValuesJson!.Contains("***REDACTED***") && !l.NewValuesJson.Contains("SECRET-SSN-VALUE"));
        Assert.Contains(auditLogs, l => l.EntityName == nameof(MpiPatient) && l.EntityId == p2.Id.ToString() && l.Action == "SoftDelete");

        // Verify Transactional Outbox persisted both PatientRegisteredDomainEvent messages & processes cleanly
        var pendingCount = await auditDb.OutboxMessages.CountAsync(m => m.ProcessedAtUtc == null);
        Assert.Equal(2, pendingCount);

        var processed = await outbox.ProcessPendingBatchAsync(50);
        Assert.Equal(2, processed);
        Assert.Equal(0, await auditDb.OutboxMessages.CountAsync(m => m.ProcessedAtUtc == null));
    }

    [Fact]
    public async Task PhiAccessLogger_RecordsBreakGlassEmergencyAccess()
    {
        var ctx = new TestExecutionContext();
        using var sp = BuildTestServiceProvider(ctx, Guid.NewGuid().ToString());
        using var scope = sp.CreateScope();

        var phiLogger = scope.ServiceProvider.GetRequiredService<IPhiAccessLogger>();
        var auditDb = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var patientId = Guid.NewGuid();

        var auditId = await phiLogger.LogAccessAsync(new PhiAccessLogRequest(
            ActorUserId: ctx.UserId,
            OrganizationId: ctx.OrganizationId,
            BranchId: ctx.BranchId,
            PatientId: patientId,
            ResourceType: "PatientChart",
            ResourceId: patientId.ToString(),
            AccessType: "BREAK_GLASS",
            IsBreakGlass: true,
            Reason: "Unconscious ER patient brought in by ambulance; need allergy list."));

        var saved = await auditDb.PhiAccessLogs.FindAsync(auditId);
        Assert.NotNull(saved);
        Assert.True(saved.IsBreakGlass);
        Assert.Equal("BREAK_GLASS", saved.AccessType);
    }
}

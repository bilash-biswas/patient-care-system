using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Assets.Module.Data;
using HospitalErp.Modules.Audit.Module.Data;
using HospitalErp.Modules.Billing.Module.Data;
using HospitalErp.Modules.Clinical.Module.Data;
using HospitalErp.Modules.Emergency.Module.Data;
using HospitalErp.Modules.Finance.Module.Data;
using HospitalErp.Modules.Hr.Module.Data;
using HospitalErp.Modules.Identity.Module.Data;
using HospitalErp.Modules.Insurance.Module.Data;
using HospitalErp.Modules.Ipd.Module.Data;
using HospitalErp.Modules.Laboratory.Module.Data;
using HospitalErp.Modules.Outpatient.Module.Data;
using HospitalErp.Modules.Patients.Module.Data;
using HospitalErp.Modules.Pharmacy.Module.Data;
using HospitalErp.Modules.Procurement.Module.Data;
using HospitalErp.Modules.Radiology.Module.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using PatientManagementSystem.Data;

namespace HospitalErp.E2ETests;

public sealed class ErpWebApplicationFactory : WebApplicationFactory<Program>
{
    public const string TestJwtSecret = "HospitalErp_E2E_Test_Jwt_Secret_Key_At_Least_32_Chars_Long!";
    public const string TestIssuer = "PatientManagementSystem";
    public const string TestAudience = "PatientManagementSystemClient";

    private readonly string _dbPrefix = $"e2e_{Guid.NewGuid():N}";
    private readonly string? _postgresConnectionString;

    public ErpWebApplicationFactory(string? postgresConnectionString = null)
    {
        _postgresConnectionString = postgresConnectionString;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("JwtSettings:Secret", TestJwtSecret);
        builder.UseSetting("JwtSettings:Issuer", TestIssuer);
        builder.UseSetting("JwtSettings:Audience", TestAudience);
        builder.UseSetting("ConnectionStrings:DefaultConnection", _postgresConnectionString
            ?? "Host=localhost;Database=UnusedInMemoryTestDb;Username=postgres;Password=postgres;");

        if (string.IsNullOrWhiteSpace(_postgresConnectionString))
        {
            builder.ConfigureServices(services =>
            {
                ReplaceWithInMemory<ApplicationDbContext>(services, $"{_dbPrefix}_legacy", useInterceptor: false);
                ReplaceWithInMemory<AuditDbContext>(services, $"{_dbPrefix}_audit", useInterceptor: false);
                ReplaceWithInMemory<IdentityModuleDbContext>(services, $"{_dbPrefix}_identity", useInterceptor: true);
                ReplaceWithInMemory<PatientsModuleDbContext>(services, $"{_dbPrefix}_patients", useInterceptor: true);
                ReplaceWithInMemory<BillingModuleDbContext>(services, $"{_dbPrefix}_billing", useInterceptor: true);
                ReplaceWithInMemory<OpdModuleDbContext>(services, $"{_dbPrefix}_opd", useInterceptor: true);
                ReplaceWithInMemory<ClinicalModuleDbContext>(services, $"{_dbPrefix}_clinical", useInterceptor: true);
                ReplaceWithInMemory<PharmacyModuleDbContext>(services, $"{_dbPrefix}_pharmacy", useInterceptor: true);
                ReplaceWithInMemory<LabModuleDbContext>(services, $"{_dbPrefix}_lab", useInterceptor: true);
                ReplaceWithInMemory<IpdModuleDbContext>(services, $"{_dbPrefix}_ipd", useInterceptor: true);
                ReplaceWithInMemory<ErModuleDbContext>(services, $"{_dbPrefix}_er", useInterceptor: true);
                ReplaceWithInMemory<RadiologyModuleDbContext>(services, $"{_dbPrefix}_radiology", useInterceptor: true);
                ReplaceWithInMemory<FinanceModuleDbContext>(services, $"{_dbPrefix}_finance", useInterceptor: true);
                ReplaceWithInMemory<InsuranceModuleDbContext>(services, $"{_dbPrefix}_insurance", useInterceptor: true);
                ReplaceWithInMemory<ProcurementModuleDbContext>(services, $"{_dbPrefix}_procurement", useInterceptor: true);
                ReplaceWithInMemory<AssetsModuleDbContext>(services, $"{_dbPrefix}_assets", useInterceptor: true);
                ReplaceWithInMemory<HrModuleDbContext>(services, $"{_dbPrefix}_hr", useInterceptor: true);
            });
        }
    }

    private static void ReplaceWithInMemory<TContext>(IServiceCollection services, string dbName, bool useInterceptor)
        where TContext : DbContext
    {
        services.RemoveAll<DbContextOptions<TContext>>();
        services.RemoveAll<TContext>();
        // Remove EF Core 9 IDbContextOptionsConfiguration<TContext> so Npgsql configuration does not collide with InMemory
        var optConfigType = typeof(Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<TContext>);
        services.RemoveAll(optConfigType);

        services.AddDbContext<TContext>((sp, opts) =>
        {
            opts.UseInMemoryDatabase(dbName);
            if (useInterceptor)
            {
                opts.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
            }
        });
    }

    public static string CreateJwtToken(string role, Guid? userId = null, Guid? branchId = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, (userId ?? Guid.NewGuid()).ToString()),
            new(ClaimTypes.Role, role),
            new("org_id", "01900000-0000-7000-8000-000000000001")
        };
        if (branchId.HasValue)
        {
            claims.Add(new Claim("branch_id", branchId.Value.ToString()));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestJwtSecret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: TestIssuer,
            audience: TestAudience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(2),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

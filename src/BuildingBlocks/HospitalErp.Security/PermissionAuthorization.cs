using System.Security.Claims;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HospitalErp.Security;

public interface IPermissionResolver
{
    Task<IReadOnlySet<string>> GetPermissionsAsync(Guid userId, Guid? branchId, string? legacyRole, CancellationToken ct = default);
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class HasPermissionAttribute : AuthorizeAttribute
{
    public const string PolicyPrefix = "PERM:";
    public string Permission { get; }

    public HasPermissionAttribute(string permission)
    {
        Permission = permission;
        Policy = $"{PolicyPrefix}{permission}";
    }
}

public sealed class PermissionRequirement : IAuthorizationRequirement
{
    public string Permission { get; }
    public PermissionRequirement(string permission) => Permission = permission;
}

public sealed class PermissionPolicyProvider : DefaultAuthorizationPolicyProvider
{
    public PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : base(options) { }

    public override Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (policyName.StartsWith(HasPermissionAttribute.PolicyPrefix, StringComparison.Ordinal))
        {
            var permission = policyName[HasPermissionAttribute.PolicyPrefix.Length..];
            var policy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new PermissionRequirement(permission))
                .Build();
            return Task.FromResult<AuthorizationPolicy?>(policy);
        }

        return base.GetPolicyAsync(policyName);
    }
}

public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IExecutionContext _executionContext;

    public PermissionAuthorizationHandler(IServiceProvider serviceProvider, IExecutionContext executionContext)
    {
        _serviceProvider = serviceProvider;
        _executionContext = executionContext;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        // Fast path: check explicit permission claims embedded in JWT
        var claimPermissions = context.User.FindAll("perm").Select(c => c.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (claimPermissions.Contains(Permissions.All) || claimPermissions.Contains(requirement.Permission))
        {
            context.Succeed(requirement);
            return;
        }

        var userIdClaim = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            return;
        }

        var legacyRole = context.User.FindFirst(ClaimTypes.Role)?.Value;
        using var scope = _serviceProvider.CreateScope();
        var resolver = scope.ServiceProvider.GetService<IPermissionResolver>();

        if (resolver != null)
        {
            var permissions = await resolver.GetPermissionsAsync(userId, _executionContext.BranchId, legacyRole);
            if (permissions.Contains(Permissions.All) || permissions.Contains(requirement.Permission))
            {
                context.Succeed(requirement);
            }
        }
    }
}

public sealed class HttpExecutionContext : IExecutionContext
{
    public static readonly Guid DefaultOrganizationId = Guid.Parse("01900000-0000-7000-8000-000000000001");
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpExecutionContext(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid? UserId
    {
        get
        {
            var raw = _httpContextAccessor.HttpContext?.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(raw, out var id) ? id : null;
        }
    }

    public Guid OrganizationId
    {
        get
        {
            var raw = _httpContextAccessor.HttpContext?.User?.FindFirst("org_id")?.Value
                ?? _httpContextAccessor.HttpContext?.Request.Headers["X-Organization-Id"].FirstOrDefault();
            return Guid.TryParse(raw, out var id) ? id : DefaultOrganizationId;
        }
    }

    public Guid? BranchId
    {
        get
        {
            var headerBranch = _httpContextAccessor.HttpContext?.Request.Headers["X-Branch-Id"].FirstOrDefault();
            if (Guid.TryParse(headerBranch, out var headerId))
            {
                return headerId;
            }

            var claimBranch = _httpContextAccessor.HttpContext?.User?.FindFirst("branch_id")?.Value;
            return Guid.TryParse(claimBranch, out var claimId) ? claimId : null;
        }
    }

    public string? Role => _httpContextAccessor.HttpContext?.User?.FindFirst(ClaimTypes.Role)?.Value;

    public string? IpAddress => _httpContextAccessor.HttpContext?.Connection?.RemoteIpAddress?.ToString();

    public string CorrelationId =>
        _httpContextAccessor.HttpContext?.TraceIdentifier ?? Guid.CreateVersion7().ToString("N");

    public bool IsAuthenticated => _httpContextAccessor.HttpContext?.User?.Identity?.IsAuthenticated == true;

    public bool BypassBranchFilter =>
        string.Equals(Role, "Admin", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Role, HospitalRoles.SuperAdmin, StringComparison.OrdinalIgnoreCase);
}

public static class SecurityServiceCollectionExtensions
{
    public static IServiceCollection AddHospitalErpSecurity(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<IExecutionContext, HttpExecutionContext>();
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
        return services;
    }
}

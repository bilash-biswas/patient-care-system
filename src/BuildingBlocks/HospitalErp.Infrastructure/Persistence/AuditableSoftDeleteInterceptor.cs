using System.Linq.Expressions;
using System.Text.Json;
using HospitalErp.SharedKernel.Domain;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalErp.Infrastructure.Persistence;

public sealed class AuditableSoftDeleteInterceptor : SaveChangesInterceptor
{
    private static readonly HashSet<string> SensitivePropertyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "PasswordHash", "Password", "Secret", "Token", "RefreshToken", "NationalIdEncrypted"
    };

    private readonly IServiceProvider _serviceProvider;
    private readonly List<AuditRecordPayload> _pendingAudits = new();
    private readonly List<OutboxEventPayload> _pendingOutbox = new();

    public AuditableSoftDeleteInterceptor(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        CaptureChanges(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        CaptureChanges(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        await FlushPendingAuditAndOutboxAsync(cancellationToken);
        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        FlushPendingAuditAndOutboxAsync(CancellationToken.None).GetAwaiter().GetResult();
        return base.SavedChanges(eventData, result);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        _pendingAudits.Clear();
        _pendingOutbox.Clear();
        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        _pendingAudits.Clear();
        _pendingOutbox.Clear();
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    private void CaptureChanges(DbContext? context)
    {
        if (context == null) return;

        // Avoid recursive auditing when AuditDbContext itself is saving audit/outbox rows
        if (context.GetType().Name.Contains("AuditDbContext", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var execCtx = _serviceProvider.GetService<IExecutionContext>();
        var now = DateTime.UtcNow;
        var actorId = execCtx?.UserId;
        var moduleName = context.GetType().Name.Replace("DbContext", string.Empty, StringComparison.Ordinal);

        _pendingAudits.Clear();
        _pendingOutbox.Clear();

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State == EntityState.Detached || entry.State == EntityState.Unchanged)
                continue;

            var action = entry.State switch
            {
                EntityState.Added => "Insert",
                EntityState.Modified => "Update",
                EntityState.Deleted => "Delete",
                _ => "Unknown"
            };

            if (entry.Entity is IAuditableEntity auditable)
            {
                if (entry.State == EntityState.Added)
                {
                    auditable.CreatedAtUtc = now;
                    auditable.CreatedByUserId ??= actorId;
                }
                else if (entry.State == EntityState.Modified)
                {
                    auditable.UpdatedAtUtc = now;
                    auditable.UpdatedByUserId = actorId;
                }
            }

            if (entry.State == EntityState.Deleted && entry.Entity is ISoftDeletable softDeletable)
            {
                entry.State = EntityState.Modified;
                softDeletable.IsDeleted = true;
                softDeletable.DeletedAtUtc = now;
                softDeletable.DeletedByUserId = actorId;
                action = "SoftDelete";
            }

            if (entry.Entity is Entity domainEntity)
            {
                foreach (var domainEvent in domainEntity.DomainEvents)
                {
                    _pendingOutbox.Add(new OutboxEventPayload(
                        domainEvent.EventId,
                        domainEvent.EventType,
                        JsonSerializer.Serialize(domainEvent, domainEvent.GetType()),
                        domainEvent.OccurredAtUtc));
                }
                domainEntity.ClearDomainEvents();
            }

            var entityId = ExtractPrimaryKey(entry);
            var (oldJson, newJson) = SerializeDiff(entry, action);
            var orgId = entry.Entity is IOrganizationScoped orgScoped ? orgScoped.OrganizationId : execCtx?.OrganizationId;
            var branchId = entry.Entity is IBranchScoped branchScoped ? branchScoped.BranchId : execCtx?.BranchId;

            _pendingAudits.Add(new AuditRecordPayload(
                ActorUserId: actorId,
                OrganizationId: orgId,
                BranchId: branchId,
                ModuleName: moduleName,
                EntityName: entry.Entity.GetType().Name,
                EntityId: entityId,
                Action: action,
                OldValuesJson: oldJson,
                NewValuesJson: newJson,
                IpAddress: execCtx?.IpAddress,
                CorrelationId: execCtx?.CorrelationId ?? Guid.CreateVersion7().ToString("N"),
                OccurredAtUtc: now));
        }
    }

    private async Task FlushPendingAuditAndOutboxAsync(CancellationToken ct)
    {
        if (_pendingAudits.Count == 0 && _pendingOutbox.Count == 0)
            return;

        var auditSink = _serviceProvider.GetService<IAuditSink>();
        if (auditSink == null)
        {
            _pendingAudits.Clear();
            _pendingOutbox.Clear();
            return;
        }

        var auditsCopy = _pendingAudits.ToList();
        var outboxCopy = _pendingOutbox.ToList();
        _pendingAudits.Clear();
        _pendingOutbox.Clear();

        if (auditsCopy.Count > 0)
        {
            await auditSink.WriteAuditEntriesAsync(auditsCopy, ct);
        }

        if (outboxCopy.Count > 0)
        {
            await auditSink.WriteOutboxEventsAsync(outboxCopy, ct);
        }
    }

    private static string ExtractPrimaryKey(EntityEntry entry)
    {
        var pk = entry.Metadata.FindPrimaryKey();
        if (pk == null) return string.Empty;

        var values = pk.Properties.Select(p => entry.Property(p.Name).CurrentValue?.ToString() ?? string.Empty);
        return string.Join("|", values);
    }

    private static (string? OldJson, string? NewJson) SerializeDiff(EntityEntry entry, string action)
    {
        var oldValues = new Dictionary<string, object?>();
        var newValues = new Dictionary<string, object?>();

        foreach (var prop in entry.Properties)
        {
            if (prop.Metadata.IsShadowProperty()) continue;
            var name = prop.Metadata.Name;

            object? Sanitize(object? value) =>
                SensitivePropertyNames.Contains(name) && value != null ? "***REDACTED***" : value;

            if (action == "Insert")
            {
                newValues[name] = Sanitize(prop.CurrentValue);
            }
            else if (action == "SoftDelete" || action == "Delete")
            {
                oldValues[name] = Sanitize(prop.OriginalValue);
                newValues[name] = Sanitize(prop.CurrentValue);
            }
            else if (prop.IsModified)
            {
                oldValues[name] = Sanitize(prop.OriginalValue);
                newValues[name] = Sanitize(prop.CurrentValue);
            }
        }

        return (
            oldValues.Count > 0 ? JsonSerializer.Serialize(oldValues) : null,
            newValues.Count > 0 ? JsonSerializer.Serialize(newValues) : null);
    }
}

/// <summary>
/// Base DbContext for all ERP modules. Enforces schema isolation, soft-delete filters, and branch filters.
/// </summary>
public abstract class ModuleDbContextBase : DbContext
{
    private readonly IExecutionContext? _executionContext;

    protected abstract string SchemaName { get; }

    protected Guid? CurrentBranchId => _executionContext?.BranchId;
    protected bool BypassBranchFilter => _executionContext?.BypassBranchFilter ?? true;

    protected ModuleDbContextBase(DbContextOptions options, IExecutionContext? executionContext = null)
        : base(options)
    {
        _executionContext = executionContext;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(SchemaName);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var clrType = entityType.ClrType;
            var isSoftDeletable = typeof(ISoftDeletable).IsAssignableFrom(clrType);
            var isBranchScoped = typeof(IBranchScoped).IsAssignableFrom(clrType);

            if (!isSoftDeletable && !isBranchScoped)
                continue;

            var parameter = Expression.Parameter(clrType, "e");
            Expression? combined = null;

            if (isSoftDeletable)
            {
                var isDeletedProp = Expression.Property(parameter, nameof(ISoftDeletable.IsDeleted));
                combined = Expression.Equal(isDeletedProp, Expression.Constant(false));
            }

            if (isBranchScoped)
            {
                var ctxExpr = Expression.Constant(this);
                var bypassExpr = Expression.Property(ctxExpr, nameof(BypassBranchFilter));
                var currentBranchExpr = Expression.Property(ctxExpr, nameof(CurrentBranchId));
                var branchNullExpr = Expression.Equal(currentBranchExpr, Expression.Constant(null, typeof(Guid?)));
                var entityBranchExpr = Expression.Convert(
                    Expression.Property(parameter, nameof(IBranchScoped.BranchId)),
                    typeof(Guid?));
                var branchMatchExpr = Expression.Equal(entityBranchExpr, currentBranchExpr);

                var branchFilter = Expression.OrElse(bypassExpr, Expression.OrElse(branchNullExpr, branchMatchExpr));
                combined = combined == null ? branchFilter : Expression.AndAlso(combined, branchFilter);
            }

            if (combined != null)
            {
                var lambda = Expression.Lambda(combined, parameter);
                modelBuilder.Entity(clrType).HasQueryFilter(lambda);
            }
        }
    }
}

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddHospitalErpInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<AuditableSoftDeleteInterceptor>();
        services.AddSingleton<HospitalErp.Infrastructure.Documents.IErpPdfGenerator, HospitalErp.Infrastructure.Documents.QuestPdfGenerator>();
        services.AddSingleton<HospitalErp.SharedKernel.Security.IFieldEncryptionService, HospitalErp.Infrastructure.Security.AesGcmFieldEncryptionService>();
        return services;
    }
}

using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Modules.Patients.Module.Data;
using HospitalErp.Modules.Patients.Module.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalErp.Modules.Patients.Module.Services;

public interface IMrnGenerator
{
    Task<string> NextMrnAsync(Guid organizationId, string prefix = "HSP", CancellationToken ct = default);
}

public sealed class SequenceMrnGenerator : IMrnGenerator
{
    private readonly PatientsModuleDbContext _db;

    public SequenceMrnGenerator(PatientsModuleDbContext db)
    {
        _db = db;
    }

    public async Task<string> NextMrnAsync(Guid organizationId, string prefix = "HSP", CancellationToken ct = default)
    {
        var year = DateTime.UtcNow.Year;
        var counter = await _db.MrnCounters
            .FirstOrDefaultAsync(c => c.OrganizationId == organizationId && c.Year == year, ct);

        if (counter == null)
        {
            counter = new MrnCounter { OrganizationId = organizationId, Year = year, LastValue = 1 };
            _db.MrnCounters.Add(counter);
        }
        else
        {
            counter.LastValue += 1;
        }

        await _db.SaveChangesAsync(ct);
        return $"{prefix.Trim().ToUpperInvariant()}-{year}-{counter.LastValue:D6}";
    }
}

public sealed class PatientMpiQueryService : IPatientQueryApi
{
    private readonly PatientsModuleDbContext _db;

    public PatientMpiQueryService(PatientsModuleDbContext db)
    {
        _db = db;
    }

    public Task<PatientMpiDto?> GetByIdAsync(Guid patientId, CancellationToken ct = default) =>
        _db.Patients.AsNoTracking()
            .Where(p => p.Id == patientId)
            .Select(p => MapToDto(p))
            .FirstOrDefaultAsync(ct);

    public Task<PatientMpiDto?> GetByMrnAsync(string mrn, CancellationToken ct = default)
    {
        var normalized = mrn.Trim().ToUpperInvariant();
        return _db.Patients.AsNoTracking()
            .Where(p => p.Mrn == normalized)
            .Select(p => MapToDto(p))
            .FirstOrDefaultAsync(ct);
    }

    public Task<PatientMpiDto?> GetByUserIdAsync(Guid userId, CancellationToken ct = default) =>
        _db.Patients.AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(p => MapToDto(p))
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<PatientAllergyDto>> GetActiveAllergiesAsync(Guid patientId, CancellationToken ct = default) =>
        await _db.Allergies.AsNoTracking()
            .Where(a => a.PatientId == patientId && a.IsActive)
            .OrderByDescending(a => a.CreatedAtUtc)
            .Select(a => new PatientAllergyDto(
                a.Id, a.PatientId, a.AllergenType, a.SubstanceName, a.Severity, a.Reaction, a.IsActive, a.CreatedAtUtc))
            .ToListAsync(ct);

    public static PatientMpiDto MapToDto(MpiPatient p) => new(
        p.Id, p.OrganizationId, p.RegisteredBranchId, p.UserId, p.Mrn,
        p.FirstName, p.MiddleName, p.LastName, p.DateOfBirth, p.Gender,
        p.BloodGroup, p.Phone, p.Email, p.AddressJson, p.EmergencyContactJson,
        p.PrimaryPayerType, p.IsDeceased, p.IsMerged, p.MergedIntoPatientId, p.CreatedAtUtc);
}

public static class PatientsModuleRegistration
{
    public static IServiceCollection AddPatientsModule(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<PatientsModuleDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", PatientsModuleDbContext.Schema));
            options.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });

        services.AddScoped<IMrnGenerator, SequenceMrnGenerator>();
        services.AddScoped<IPatientQueryApi, PatientMpiQueryService>();
        return services;
    }
}

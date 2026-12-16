using System.ComponentModel.DataAnnotations;
using HospitalErp.Modules.Audit.Contracts;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Modules.Patients.Module.Data;
using HospitalErp.Modules.Patients.Module.Domain;
using HospitalErp.Modules.Patients.Module.Services;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using HospitalErp.SharedKernel.Security;
using HospitalErp.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalErp.Modules.Patients.Module.Controllers;

[ApiController]
[Route("api/v1/patients")]
public sealed class PatientsV1Controller : ControllerBase
{
    private readonly PatientsModuleDbContext _db;
    private readonly IMrnGenerator _mrnGenerator;
    private readonly IBranchQueryApi _branchQueryApi;
    private readonly IPhiAccessLogger _phiLogger;
    private readonly IExecutionContext _executionContext;
    private readonly IFieldEncryptionService? _fieldEncryption;

    public PatientsV1Controller(
        PatientsModuleDbContext db,
        IMrnGenerator mrnGenerator,
        IBranchQueryApi branchQueryApi,
        IPhiAccessLogger phiLogger,
        IExecutionContext executionContext,
        IFieldEncryptionService? fieldEncryption = null)
    {
        _db = db;
        _mrnGenerator = mrnGenerator;
        _branchQueryApi = branchQueryApi;
        _phiLogger = phiLogger;
        _executionContext = executionContext;
        _fieldEncryption = fieldEncryption;
    }

    [HttpGet]
    [HasPermission(Permissions.Patients.MpiRead)]
    public async Task<IActionResult> SearchPatients(
        [FromQuery] string? search = null,
        [FromQuery] bool includeMerged = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Patients.AsNoTracking()
            .Where(p => p.OrganizationId == _executionContext.OrganizationId);

        if (!includeMerged)
            query = query.Where(p => !p.IsMerged);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(p =>
                p.Mrn.ToLower().Contains(term) ||
                p.FirstName.ToLower().Contains(term) ||
                p.LastName.ToLower().Contains(term) ||
                (p.Phone != null && p.Phone.ToLower().Contains(term)) ||
                (p.Email != null && p.Email.ToLower().Contains(term)));
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(p => p.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows.Select(PatientMpiQueryService.MapToDto).ToList();
        return Ok(new { success = true, data = new PagedResult<PatientMpiDto>(items, page, pageSize, total) });
    }

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.Patients.MpiRead)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct = default)
    {
        var patient = await _db.Patients.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id && p.OrganizationId == _executionContext.OrganizationId, ct);

        if (patient == null)
            return NotFound(new { success = false, message = "Patient not found." });

        await LogPhiViewAsync(patient.Id, "PatientMpi", patient.Id.ToString(), ct);
        return Ok(new { success = true, data = PatientMpiQueryService.MapToDto(patient) });
    }

    [HttpGet("by-mrn/{mrn}")]
    [HasPermission(Permissions.Patients.MpiRead)]
    public async Task<IActionResult> GetByMrn(string mrn, CancellationToken ct = default)
    {
        var normalized = mrn.Trim().ToUpperInvariant();
        var patient = await _db.Patients.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Mrn == normalized && p.OrganizationId == _executionContext.OrganizationId, ct);

        if (patient == null)
            return NotFound(new { success = false, message = $"Patient with MRN '{normalized}' not found." });

        await LogPhiViewAsync(patient.Id, "PatientMpi", patient.Mrn, ct);
        return Ok(new { success = true, data = PatientMpiQueryService.MapToDto(patient) });
    }

    [HttpPost]
    [HasPermission(Permissions.Patients.MpiCreate)]
    public async Task<IActionResult> RegisterPatient([FromBody] RegisterMpiPatientDto dto, CancellationToken ct = default)
    {
        var branchId = dto.RegisteredBranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        if (!await _branchQueryApi.BranchExistsAsync(branchId, ct))
            return BadRequest(new { success = false, message = "Registered branch does not exist or is inactive." });

        if (dto.UserId.HasValue && await _db.Patients.AnyAsync(p => p.UserId == dto.UserId.Value, ct))
            return BadRequest(new { success = false, message = "A patient record is already linked to this portal user." });

        var mrn = await _mrnGenerator.NextMrnAsync(_executionContext.OrganizationId, "HSP", ct);
        var patient = MpiPatient.Register(
            organizationId: _executionContext.OrganizationId,
            registeredBranchId: branchId,
            mrn: mrn,
            firstName: dto.FirstName,
            lastName: dto.LastName,
            dateOfBirth: dto.DateOfBirth,
            gender: dto.Gender,
            userId: dto.UserId,
            middleName: dto.MiddleName,
            bloodGroup: dto.BloodGroup,
            phone: dto.Phone,
            email: dto.Email,
            addressJson: dto.AddressJson,
            emergencyContactJson: dto.EmergencyContactJson,
            primaryPayerType: dto.PrimaryPayerType ?? "SELF",
            insuranceMetaJson: dto.InsuranceMetaJson);

        if (!string.IsNullOrWhiteSpace(dto.NationalId))
        {
            patient.NationalIdEncrypted = _fieldEncryption != null
                ? _fieldEncryption.Encrypt(dto.NationalId)
                : dto.NationalId.Trim();
        }

        _db.Patients.Add(patient);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetById), new { id = patient.Id },
            new { success = true, data = PatientMpiQueryService.MapToDto(patient) });
    }

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.Patients.MpiUpdate)]
    public async Task<IActionResult> UpdatePatient(Guid id, [FromBody] UpdateMpiPatientDto dto, CancellationToken ct = default)
    {
        var patient = await _db.Patients
            .FirstOrDefaultAsync(p => p.Id == id && p.OrganizationId == _executionContext.OrganizationId, ct);

        if (patient == null)
            return NotFound(new { success = false, message = "Patient not found." });

        if (!string.IsNullOrWhiteSpace(dto.FirstName)) patient.FirstName = dto.FirstName.Trim();
        if (dto.MiddleName != null) patient.MiddleName = dto.MiddleName.Trim();
        if (!string.IsNullOrWhiteSpace(dto.LastName)) patient.LastName = dto.LastName.Trim();
        if (dto.DateOfBirth.HasValue) patient.DateOfBirth = dto.DateOfBirth.Value;
        if (!string.IsNullOrWhiteSpace(dto.Gender)) patient.Gender = dto.Gender.Trim();
        if (dto.BloodGroup != null) patient.BloodGroup = dto.BloodGroup.Trim();
        if (dto.Phone != null) patient.Phone = dto.Phone.Trim();
        if (dto.Email != null) patient.Email = dto.Email.Trim().ToLowerInvariant();
        if (dto.AddressJson != null) patient.AddressJson = dto.AddressJson;
        if (dto.EmergencyContactJson != null) patient.EmergencyContactJson = dto.EmergencyContactJson;
        if (!string.IsNullOrWhiteSpace(dto.PrimaryPayerType)) patient.PrimaryPayerType = dto.PrimaryPayerType.Trim().ToUpperInvariant();
        if (dto.InsuranceMetaJson != null) patient.InsuranceMetaJson = dto.InsuranceMetaJson;
        if (!string.IsNullOrWhiteSpace(dto.NationalId))
        {
            patient.NationalIdEncrypted = _fieldEncryption != null
                ? _fieldEncryption.Encrypt(dto.NationalId)
                : dto.NationalId.Trim();
        }
        if (dto.IsDeceased.HasValue) patient.IsDeceased = dto.IsDeceased.Value;

        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true, data = PatientMpiQueryService.MapToDto(patient) });
    }

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.Patients.MpiMerge)]
    public async Task<IActionResult> SoftDeletePatient(Guid id, CancellationToken ct = default)
    {
        var patient = await _db.Patients
            .FirstOrDefaultAsync(p => p.Id == id && p.OrganizationId == _executionContext.OrganizationId, ct);

        if (patient == null)
            return NotFound(new { success = false, message = "Patient not found." });

        // AuditableSoftDeleteInterceptor converts Remove() into soft-delete + immutable AuditLog entry
        _db.Patients.Remove(patient);
        await _db.SaveChangesAsync(ct);

        return Ok(new { success = true, message = "Patient archived (soft-deleted) cleanly." });
    }

    [HttpPost("{sourceId:guid}/merge")]
    [HasPermission(Permissions.Patients.MpiMerge)]
    public async Task<IActionResult> MergePatient(Guid sourceId, [FromBody] MergePatientDto dto, CancellationToken ct = default)
    {
        if (sourceId == dto.TargetPatientId)
            return BadRequest(new { success = false, message = "Cannot merge a patient into themselves." });

        var source = await _db.Patients.Include(p => p.Allergies)
            .FirstOrDefaultAsync(p => p.Id == sourceId && p.OrganizationId == _executionContext.OrganizationId, ct);
        var target = await _db.Patients.Include(p => p.Allergies)
            .FirstOrDefaultAsync(p => p.Id == dto.TargetPatientId && p.OrganizationId == _executionContext.OrganizationId, ct);

        if (source == null || target == null)
            return NotFound(new { success = false, message = "Source or target patient not found." });

        if (source.IsMerged)
            return BadRequest(new { success = false, message = "Source patient is already merged." });

        foreach (var allergy in source.Allergies.Where(a => a.IsActive))
        {
            var duplicate = target.Allergies.Any(t =>
                t.IsActive &&
                t.SubstanceName.Equals(allergy.SubstanceName, StringComparison.OrdinalIgnoreCase));
            if (!duplicate)
            {
                _db.Allergies.Add(new PatientAllergy
                {
                    PatientId = target.Id,
                    AllergenType = allergy.AllergenType,
                    SubstanceName = allergy.SubstanceName,
                    Severity = allergy.Severity,
                    Reaction = allergy.Reaction,
                    IsActive = true
                });
            }
        }

        source.MarkMergedInto(target.Id);
        await _db.SaveChangesAsync(ct);

        return Ok(new { success = true, message = $"Merged MRN {source.Mrn} into {target.Mrn}." });
    }

    [HttpGet("{patientId:guid}/allergies")]
    [HasPermission(Permissions.Patients.MpiRead)]
    public async Task<IActionResult> GetAllergies(Guid patientId, CancellationToken ct = default)
    {
        var items = await _db.Allergies.AsNoTracking()
            .Where(a => a.PatientId == patientId && a.IsActive)
            .OrderByDescending(a => a.CreatedAtUtc)
            .Select(a => new PatientAllergyDto(
                a.Id, a.PatientId, a.AllergenType, a.SubstanceName, a.Severity, a.Reaction, a.IsActive, a.CreatedAtUtc))
            .ToListAsync(ct);

        return Ok(new { success = true, data = items });
    }

    [HttpPost("{patientId:guid}/allergies")]
    [HasPermission(Permissions.Patients.AllergyManage)]
    public async Task<IActionResult> AddAllergy(Guid patientId, [FromBody] CreateAllergyDto dto, CancellationToken ct = default)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == patientId && p.OrganizationId == _executionContext.OrganizationId, ct))
            return NotFound(new { success = false, message = "Patient not found." });

        var allergy = new PatientAllergy
        {
            PatientId = patientId,
            AllergenType = dto.AllergenType.Trim().ToUpperInvariant(),
            SubstanceName = dto.SubstanceName.Trim(),
            Severity = dto.Severity.Trim().ToUpperInvariant(),
            Reaction = dto.Reaction?.Trim(),
            IsActive = true
        };

        _db.Allergies.Add(allergy);
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            success = true,
            data = new PatientAllergyDto(
                allergy.Id, allergy.PatientId, allergy.AllergenType,
                allergy.SubstanceName, allergy.Severity, allergy.Reaction, allergy.IsActive, allergy.CreatedAtUtc)
        });
    }

    [HttpDelete("{patientId:guid}/allergies/{allergyId:guid}")]
    [HasPermission(Permissions.Patients.AllergyManage)]
    public async Task<IActionResult> RemoveAllergy(Guid patientId, Guid allergyId, CancellationToken ct = default)
    {
        var allergy = await _db.Allergies.FirstOrDefaultAsync(a => a.Id == allergyId && a.PatientId == patientId, ct);
        if (allergy == null)
            return NotFound(new { success = false, message = "Allergy not found." });

        allergy.IsActive = false;
        _db.Allergies.Remove(allergy);
        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true, message = "Allergy archived." });
    }

    [HttpGet("{patientId:guid}/consents")]
    [HasPermission(Permissions.Patients.MpiRead)]
    public async Task<IActionResult> GetConsents(Guid patientId, CancellationToken ct = default)
    {
        var items = await _db.Consents.AsNoTracking()
            .Where(c => c.PatientId == patientId)
            .OrderByDescending(c => c.SignedAtUtc)
            .Select(c => new PatientConsentDto(c.Id, c.PatientId, c.BranchId, c.ConsentType, c.SignedAtUtc, c.SignedByName, c.DocumentUrl))
            .ToListAsync(ct);

        return Ok(new { success = true, data = items });
    }

    [HttpPost("{patientId:guid}/consents")]
    [HasPermission(Permissions.Patients.ConsentManage)]
    public async Task<IActionResult> RecordConsent(Guid patientId, [FromBody] RecordConsentDto dto, CancellationToken ct = default)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == patientId && p.OrganizationId == _executionContext.OrganizationId, ct))
            return NotFound(new { success = false, message = "Patient not found." });

        var branchId = dto.BranchId ?? _executionContext.BranchId ?? await _branchQueryApi.GetDefaultBranchIdAsync(ct);
        var consent = new PatientConsent
        {
            OrganizationId = _executionContext.OrganizationId,
            BranchId = branchId,
            PatientId = patientId,
            ConsentType = dto.ConsentType.Trim().ToUpperInvariant(),
            SignedAtUtc = DateTime.UtcNow,
            SignedByName = dto.SignedByName.Trim(),
            DocumentUrl = dto.DocumentUrl?.Trim()
        };

        _db.Consents.Add(consent);
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            success = true,
            data = new PatientConsentDto(consent.Id, consent.PatientId, consent.BranchId, consent.ConsentType, consent.SignedAtUtc, consent.SignedByName, consent.DocumentUrl)
        });
    }

    private Task LogPhiViewAsync(Guid patientId, string resourceType, string resourceId, CancellationToken ct) =>
        _phiLogger.LogAccessAsync(new PhiAccessLogRequest(
            ActorUserId: _executionContext.UserId,
            OrganizationId: _executionContext.OrganizationId,
            BranchId: _executionContext.BranchId,
            PatientId: patientId,
            ResourceType: resourceType,
            ResourceId: resourceId,
            AccessType: "VIEW",
            IsBreakGlass: false,
            Reason: null,
            IpAddress: _executionContext.IpAddress,
            CorrelationId: _executionContext.CorrelationId), ct);
}

public sealed class RegisterMpiPatientDto
{
    public Guid? RegisteredBranchId { get; set; }
    public Guid? UserId { get; set; }
    [Required, MaxLength(60)] public string FirstName { get; set; } = string.Empty;
    [MaxLength(60)] public string? MiddleName { get; set; }
    [Required, MaxLength(60)] public string LastName { get; set; } = string.Empty;
    [Required] public DateOnly DateOfBirth { get; set; }
    [Required, MaxLength(20)] public string Gender { get; set; } = string.Empty;
    [MaxLength(10)] public string? BloodGroup { get; set; }
    [MaxLength(25)] public string? Phone { get; set; }
    [EmailAddress, MaxLength(100)] public string? Email { get; set; }
    public string? AddressJson { get; set; }
    public string? EmergencyContactJson { get; set; }
    [MaxLength(20)] public string? PrimaryPayerType { get; set; } = "SELF";
    public string? InsuranceMetaJson { get; set; }
    [MaxLength(64)] public string? NationalId { get; set; }
}

public sealed class UpdateMpiPatientDto
{
    [MaxLength(60)] public string? FirstName { get; set; }
    [MaxLength(60)] public string? MiddleName { get; set; }
    [MaxLength(60)] public string? LastName { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    [MaxLength(20)] public string? Gender { get; set; }
    [MaxLength(10)] public string? BloodGroup { get; set; }
    [MaxLength(25)] public string? Phone { get; set; }
    [EmailAddress, MaxLength(100)] public string? Email { get; set; }
    public string? AddressJson { get; set; }
    public string? EmergencyContactJson { get; set; }
    [MaxLength(20)] public string? PrimaryPayerType { get; set; }
    public string? InsuranceMetaJson { get; set; }
    [MaxLength(64)] public string? NationalId { get; set; }
    public bool? IsDeceased { get; set; }
}

public sealed class MergePatientDto
{
    [Required] public Guid TargetPatientId { get; set; }
}

public sealed class CreateAllergyDto
{
    [Required, MaxLength(20)] public string AllergenType { get; set; } = "DRUG";
    [Required, MaxLength(150)] public string SubstanceName { get; set; } = string.Empty;
    [Required, MaxLength(20)] public string Severity { get; set; } = "MODERATE";
    [MaxLength(500)] public string? Reaction { get; set; }
}

public sealed class RecordConsentDto
{
    public Guid? BranchId { get; set; }
    [Required, MaxLength(40)] public string ConsentType { get; set; } = "GENERAL_TREATMENT";
    [Required, MaxLength(120)] public string SignedByName { get; set; } = string.Empty;
    [MaxLength(500)] public string? DocumentUrl { get; set; }
}

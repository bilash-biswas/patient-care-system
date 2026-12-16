using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Billing.Contracts;
using HospitalErp.Modules.Laboratory.Contracts;
using HospitalErp.Modules.Laboratory.Module.Data;
using HospitalErp.Modules.Laboratory.Module.Domain;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Security;
using HospitalErp.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalErp.Modules.Laboratory.Module.Services;

public sealed class LabModuleSeeder : ILabModuleSeeder
{
    private readonly LabModuleDbContext _db;

    public LabModuleSeeder(LabModuleDbContext db) => _db = db;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var orgId = HttpExecutionContext.DefaultOrganizationId;

        await EnsureTestAsync(orgId, "LAB-HGB", "Hemoglobin (Hgb)", "HEMATOLOGY", "BLOOD", "718-7", "LAB-CBC", 25.00m, 4, "g/dL", new[]
        {
            ("MALE", 0, 50000, (decimal?)13.5m, (decimal?)17.5m, (decimal?)7.0m, (decimal?)20.0m),
            ("FEMALE", 0, 50000, (decimal?)12.0m, (decimal?)15.5m, (decimal?)7.0m, (decimal?)20.0m),
            ("ALL", 0, 50000, (decimal?)12.0m, (decimal?)17.5m, (decimal?)7.0m, (decimal?)20.0m)
        }, ct);

        await EnsureTestAsync(orgId, "LAB-WBC", "White Blood Cell Count (WBC)", "HEMATOLOGY", "BLOOD", "6690-2", "LAB-CBC", 25.00m, 4, "10^3/uL", new[]
        {
            ("ALL", 0, 50000, (decimal?)4.5m, (decimal?)11.0m, (decimal?)2.0m, (decimal?)30.0m)
        }, ct);

        await EnsureTestAsync(orgId, "LAB-GLUCOSE-F", "Fasting Blood Glucose", "BIOCHEMISTRY", "BLOOD", "1558-6", "LAB-GLUCOSE-F", 15.00m, 2, "mg/dL", new[]
        {
            ("ALL", 0, 50000, (decimal?)70.0m, (decimal?)99.0m, (decimal?)50.0m, (decimal?)400.0m)
        }, ct);

        await EnsureTestAsync(orgId, "LAB-HBA1C", "Hemoglobin A1c (HbA1c)", "BIOCHEMISTRY", "BLOOD", "4548-4", "LAB-HBA1C", 35.00m, 6, "%", new[]
        {
            ("ALL", 0, 50000, (decimal?)4.0m, (decimal?)5.6m, (decimal?)null, (decimal?)12.0m)
        }, ct);

        await EnsureTestAsync(orgId, "LAB-CREAT", "Serum Creatinine", "BIOCHEMISTRY", "SERUM", "2160-0", "LAB-CREAT", 18.00m, 4, "mg/dL", new[]
        {
            ("MALE", 0, 50000, (decimal?)0.74m, (decimal?)1.35m, (decimal?)null, (decimal?)5.0m),
            ("FEMALE", 0, 50000, (decimal?)0.59m, (decimal?)1.04m, (decimal?)null, (decimal?)5.0m),
            ("ALL", 0, 50000, (decimal?)0.60m, (decimal?)1.35m, (decimal?)null, (decimal?)5.0m)
        }, ct);

        await EnsureTestAsync(orgId, "LAB-K", "Serum Potassium (K+)", "BIOCHEMISTRY", "SERUM", "2823-3", null, 20.00m, 2, "mmol/L", new[]
        {
            ("ALL", 0, 50000, (decimal?)3.5m, (decimal?)5.1m, (decimal?)2.8m, (decimal?)6.2m)
        }, ct);

        await EnsureTestAsync(orgId, "LAB-LIPID-LDL", "LDL Cholesterol", "BIOCHEMISTRY", "SERUM", "2089-1", "LAB-LIPID", 45.00m, 6, "mg/dL", new[]
        {
            ("ALL", 0, 50000, (decimal?)0m, (decimal?)100.0m, (decimal?)null, (decimal?)250.0m)
        }, ct);

        await _db.SaveChangesAsync(ct);
    }

    private async Task EnsureTestAsync(
        Guid orgId, string code, string name, string dept, string sampleType, string loinc, string? chargeCode,
        decimal price, int tatHours, string unit,
        (string Gender, int MinDays, int MaxDays, decimal? Low, decimal? High, decimal? CritLow, decimal? CritHigh)[] ranges,
        CancellationToken ct)
    {
        var exists = await _db.TestCatalog.IgnoreQueryFilters()
            .AnyAsync(t => t.OrganizationId == orgId && t.TestCode == code, ct);
        if (exists) return;

        var test = new LabTestCatalogItem
        {
            OrganizationId = orgId,
            TestCode = code,
            Name = name,
            Department = dept,
            SampleType = sampleType,
            LoincCode = loinc,
            ChargeMasterCode = chargeCode,
            DefaultPrice = price,
            TurnaroundHours = tatHours,
            Unit = unit,
            IsActive = true
        };

        foreach (var r in ranges)
        {
            test.ReferenceRanges.Add(new LabReferenceRange
            {
                LabTestCatalogItemId = test.Id,
                Gender = r.Gender,
                MinAgeDays = r.MinDays,
                MaxAgeDays = r.MaxDays,
                NormalLow = r.Low,
                NormalHigh = r.High,
                CriticalLow = r.CritLow,
                CriticalHigh = r.CritHigh
            });
        }

        _db.TestCatalog.Add(test);
    }
}

public sealed record CreateLabOrderCommand(
    Guid OrganizationId,
    Guid BranchId,
    Guid PatientId,
    Guid? EncounterId,
    Guid OrderingDoctorId,
    Guid? DepartmentId,
    string Priority,
    string? ClinicalIndication,
    IReadOnlyList<Guid> TestCatalogItemIds);

public sealed class LabWorkflowService : ILabQueryApi
{
    private readonly LabModuleDbContext _db;
    private readonly IPatientQueryApi _patientQueryApi;
    private readonly IBillingChargeApi _billingChargeApi;

    public LabWorkflowService(
        LabModuleDbContext db,
        IPatientQueryApi patientQueryApi,
        IBillingChargeApi billingChargeApi)
    {
        _db = db;
        _patientQueryApi = patientQueryApi;
        _billingChargeApi = billingChargeApi;
    }

    public async Task<IReadOnlyList<LabOrderDto>> GetPatientLabOrdersAsync(Guid patientId, CancellationToken ct = default)
    {
        var rows = await _db.LabOrders.AsNoTracking()
            .Include(o => o.Items).ThenInclude(i => i.Results)
            .Include(o => o.Samples)
            .Where(o => o.PatientId == patientId)
            .OrderByDescending(o => o.OrderedAtUtc)
            .ToListAsync(ct);
        return rows.Select(MapOrder).ToList();
    }

    public async Task<string> NextNumberAsync(Guid organizationId, string prefix, CancellationToken ct = default)
    {
        var year = DateTime.UtcNow.Year;
        var norm = prefix.Trim().ToUpperInvariant();
        var counter = await _db.SequenceCounters.FirstOrDefaultAsync(
            c => c.OrganizationId == organizationId && c.Prefix == norm && c.Year == year, ct);

        if (counter == null)
        {
            counter = new LabSequenceCounter { OrganizationId = organizationId, Prefix = norm, Year = year, LastValue = 1 };
            _db.SequenceCounters.Add(counter);
        }
        else
        {
            counter.LastValue += 1;
        }

        await _db.SaveChangesAsync(ct);
        return $"{norm}-{year}-{counter.LastValue:D6}";
    }

    public async Task<Result<LabOrderDto>> CreateOrderAsync(CreateLabOrderCommand cmd, CancellationToken ct = default)
    {
        if (cmd.TestCatalogItemIds.Count == 0)
            return Result.Failure<LabOrderDto>("validation_error", "At least one laboratory test must be selected.");

        var patient = await _patientQueryApi.GetByIdAsync(cmd.PatientId, ct);
        if (patient == null)
            return Result.Failure<LabOrderDto>("not_found", "Patient not found in MPI.");

        var uniqueIds = cmd.TestCatalogItemIds.Distinct().ToList();
        var tests = await _db.TestCatalog.AsNoTracking()
            .Where(t => uniqueIds.Contains(t.Id) && t.IsActive)
            .ToListAsync(ct);

        if (tests.Count != uniqueIds.Count)
            return Result.Failure<LabOrderDto>("not_found", "One or more selected lab tests were not found.");

        var orderNumber = await NextNumberAsync(cmd.OrganizationId, "LAB", ct);
        var order = new LabOrder
        {
            OrganizationId = cmd.OrganizationId,
            BranchId = cmd.BranchId,
            OrderNumber = orderNumber,
            PatientId = cmd.PatientId,
            EncounterId = cmd.EncounterId,
            OrderingDoctorId = cmd.OrderingDoctorId,
            DepartmentId = cmd.DepartmentId,
            Priority = string.IsNullOrWhiteSpace(cmd.Priority) ? "ROUTINE" : cmd.Priority.Trim().ToUpperInvariant(),
            Status = "ORDERED",
            ClinicalIndication = cmd.ClinicalIndication?.Trim(),
            OrderedAtUtc = DateTime.UtcNow
        };

        foreach (var test in tests)
        {
            order.Items.Add(new LabOrderItem
            {
                LabOrderId = order.Id,
                LabTestCatalogItemId = test.Id,
                TestCode = test.TestCode,
                TestName = test.Name,
                Unit = test.Unit,
                Status = "PENDING"
            });
        }

        order.MarkCreated();
        _db.LabOrders.Add(order);
        await _db.SaveChangesAsync(ct);

        // Post lab test charges into the Billing module
        Guid? invoiceId = null;
        foreach (var test in tests)
        {
            invoiceId = await _billingChargeApi.PostChargeLineAsync(new PostChargeLineRequest(
                OrganizationId: cmd.OrganizationId,
                BranchId: cmd.BranchId,
                PatientId: cmd.PatientId,
                EncounterId: cmd.EncounterId,
                AppointmentId: null,
                DepartmentId: cmd.DepartmentId,
                SourceModule: "LAB",
                SourceReferenceId: order.Id,
                ChargeMasterCode: test.ChargeMasterCode,
                Description: $"Lab Test: {test.Name} ({test.TestCode})",
                Quantity: 1m,
                OverrideUnitPrice: test.ChargeMasterCode == null ? test.DefaultPrice : null), ct);
        }

        if (invoiceId.HasValue)
        {
            order.InvoiceId = invoiceId;
            await _db.SaveChangesAsync(ct);
        }

        return Result.Success(MapOrder(order));
    }

    public async Task<Result<LabSampleDto>> CollectSampleAsync(
        Guid organizationId, Guid branchId, Guid orderId, string sampleType, Guid? collectedByUserId, CancellationToken ct = default)
    {
        var order = await _db.LabOrders.FirstOrDefaultAsync(o => o.Id == orderId, ct);
        if (order == null)
            return Result.Failure<LabSampleDto>("not_found", "Lab order not found.");

        var barcode = await NextNumberAsync(organizationId, "SMP", ct);
        var sample = new LabSample
        {
            OrganizationId = organizationId,
            BranchId = branchId,
            LabOrderId = orderId,
            Barcode = barcode,
            SampleType = string.IsNullOrWhiteSpace(sampleType) ? "BLOOD" : sampleType.Trim().ToUpperInvariant(),
            Status = "COLLECTED",
            CollectedByUserId = collectedByUserId,
            CollectedAtUtc = DateTime.UtcNow
        };

        if (order.Status == "ORDERED") order.Status = "SAMPLE_COLLECTED";

        _db.LabSamples.Add(sample);
        await _db.SaveChangesAsync(ct);
        return Result.Success(MapSample(sample));
    }

    public async Task<Result<LabSampleDto>> ReceiveOrRejectSampleAsync(
        Guid sampleId, bool accepted, string? rejectionReason, Guid? receivedByUserId, CancellationToken ct = default)
    {
        var sample = await _db.LabSamples.Include(s => s.LabOrder).FirstOrDefaultAsync(s => s.Id == sampleId, ct);
        if (sample == null)
            return Result.Failure<LabSampleDto>("not_found", "Lab sample not found.");

        if (accepted)
        {
            sample.Status = "RECEIVED";
            sample.ReceivedByUserId = receivedByUserId;
            sample.ReceivedAtUtc = DateTime.UtcNow;
            sample.RejectionReason = null;
            if (sample.LabOrder.Status is "ORDERED" or "SAMPLE_COLLECTED")
                sample.LabOrder.Status = "IN_LAB";
        }
        else
        {
            sample.Status = "REJECTED";
            sample.ReceivedByUserId = receivedByUserId;
            sample.ReceivedAtUtc = DateTime.UtcNow;
            sample.RejectionReason = string.IsNullOrWhiteSpace(rejectionReason) ? "Sample rejected by lab." : rejectionReason.Trim();
        }

        await _db.SaveChangesAsync(ct);
        return Result.Success(MapSample(sample));
    }

    public async Task<Result<LabResultDto>> EnterResultAsync(
        Guid orderItemId, decimal? numericValue, string? textValue, string? manualFlag, Guid? enteredByUserId, CancellationToken ct = default)
    {
        var item = await _db.LabOrderItems
            .Include(i => i.LabOrder)
            .Include(i => i.Results)
            .FirstOrDefaultAsync(i => i.Id == orderItemId, ct);

        if (item == null)
            return Result.Failure<LabResultDto>("not_found", "Lab order item not found.");

        var current = item.Results.FirstOrDefault(r => r.IsCurrent);
        if (current != null && current.IsVerified)
            return Result.Failure<LabResultDto>("result_verified", "Verified lab results are immutable; submit a versioned amendment instead.");

        var (rangeText, computedFlag) = await EvaluateReferenceRangeAsync(item.LabTestCatalogItemId, item.Unit, item.LabOrder.PatientId, numericValue, manualFlag, ct);

        if (current == null)
        {
            current = new LabResult
            {
                OrganizationId = item.LabOrder.OrganizationId,
                BranchId = item.LabOrder.BranchId,
                LabOrderItemId = item.Id,
                Version = 1,
                IsCurrent = true,
                NumericValue = numericValue,
                TextValue = textValue?.Trim(),
                Unit = item.Unit,
                ReferenceRangeText = rangeText,
                Flag = computedFlag,
                IsVerified = false,
                EnteredByUserId = enteredByUserId,
                EnteredAtUtc = DateTime.UtcNow
            };
            item.Results.Add(current);
            _db.LabResults.Add(current);
        }
        else
        {
            current.NumericValue = numericValue;
            current.TextValue = textValue?.Trim();
            current.ReferenceRangeText = rangeText;
            current.Flag = computedFlag;
            current.EnteredByUserId = enteredByUserId;
            current.EnteredAtUtc = DateTime.UtcNow;
        }

        item.Status = "RESULT_ENTERED";
        if (item.LabOrder.Status is "ORDERED" or "SAMPLE_COLLECTED" or "IN_LAB")
            item.LabOrder.Status = "RESULTED";

        await _db.SaveChangesAsync(ct);
        return Result.Success(MapResult(current));
    }

    public async Task<Result<LabResultDto>> VerifyResultAsync(Guid orderItemId, Guid verifierUserId, CancellationToken ct = default)
    {
        var item = await _db.LabOrderItems
            .Include(i => i.LabOrder).ThenInclude(o => o.Items)
            .Include(i => i.Results)
            .FirstOrDefaultAsync(i => i.Id == orderItemId, ct);

        if (item == null)
            return Result.Failure<LabResultDto>("not_found", "Lab order item not found.");

        var current = item.Results.FirstOrDefault(r => r.IsCurrent);
        if (current == null)
            return Result.Failure<LabResultDto>("no_result", "No result has been entered yet for this test item.");

        if (current.IsVerified)
            return Result.Failure<LabResultDto>("already_verified", "Result is already verified.");

        current.Verify(item.LabOrderId, item.LabOrder.PatientId, item.TestCode, item.TestName, verifierUserId);
        item.Status = current.Version > 1 ? "AMENDED" : "VERIFIED";

        if (item.LabOrder.Items.All(i => i.Status is "VERIFIED" or "AMENDED"))
        {
            item.LabOrder.Status = "VERIFIED";
        }

        await _db.SaveChangesAsync(ct);
        return Result.Success(MapResult(current));
    }

    public async Task<Result<LabResultDto>> AmendVerifiedResultAsync(
        Guid orderItemId, decimal? numericValue, string? textValue, string? manualFlag,
        string amendmentReason, Guid pathologistUserId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(amendmentReason))
            return Result.Failure<LabResultDto>("validation_error", "AmendmentReason is required for amending a verified lab result.");

        var item = await _db.LabOrderItems
            .Include(i => i.LabOrder)
            .Include(i => i.Results)
            .FirstOrDefaultAsync(i => i.Id == orderItemId, ct);

        if (item == null)
            return Result.Failure<LabResultDto>("not_found", "Lab order item not found.");

        var prior = item.Results.FirstOrDefault(r => r.IsCurrent);
        if (prior == null || !prior.IsVerified)
            return Result.Failure<LabResultDto>("not_verified", "Only verified results require an immutable amendment; edit the draft result directly instead.");

        prior.IsCurrent = false;
        var (rangeText, computedFlag) = await EvaluateReferenceRangeAsync(item.LabTestCatalogItemId, item.Unit, item.LabOrder.PatientId, numericValue, manualFlag, ct);

        var amended = new LabResult
        {
            OrganizationId = item.LabOrder.OrganizationId,
            BranchId = item.LabOrder.BranchId,
            LabOrderItemId = item.Id,
            Version = prior.Version + 1,
            IsCurrent = true,
            NumericValue = numericValue,
            TextValue = textValue?.Trim(),
            Unit = item.Unit,
            ReferenceRangeText = rangeText,
            Flag = computedFlag,
            EnteredByUserId = pathologistUserId,
            EnteredAtUtc = DateTime.UtcNow,
            AmendmentReason = amendmentReason.Trim()
        };
        amended.Verify(item.LabOrderId, item.LabOrder.PatientId, item.TestCode, item.TestName, pathologistUserId);

        item.Results.Add(amended);
        _db.LabResults.Add(amended);
        item.Status = "AMENDED";

        await _db.SaveChangesAsync(ct);
        return Result.Success(MapResult(amended));
    }

    private async Task<(string RangeText, string Flag)> EvaluateReferenceRangeAsync(
        Guid testCatalogItemId, string unit, Guid patientId, decimal? numericValue, string? manualFlag, CancellationToken ct)
    {
        var ranges = await _db.ReferenceRanges.AsNoTracking()
            .Where(r => r.LabTestCatalogItemId == testCatalogItemId)
            .ToListAsync(ct);

        if (ranges.Count == 0)
            return ("-", string.IsNullOrWhiteSpace(manualFlag) ? "NORMAL" : manualFlag.Trim().ToUpperInvariant());

        var patient = await _patientQueryApi.GetByIdAsync(patientId, ct);
        var ageDays = patient != null
            ? Math.Max(0, (DateOnly.FromDateTime(DateTime.UtcNow).DayNumber - patient.DateOfBirth.DayNumber))
            : 365 * 30;
        var gender = NormalizeGender(patient?.Gender);

        // Prefer gender-specific range matching age, falling back to ALL
        var matched = ranges
            .Where(r => ageDays >= r.MinAgeDays && ageDays <= r.MaxAgeDays &&
                        (string.Equals(r.Gender, gender, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(r.Gender, "ALL", StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(r => string.Equals(r.Gender, gender, StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault() ?? ranges.First();

        var rangeText = matched.FormatRange(unit);
        if (numericValue.HasValue)
        {
            return (rangeText, matched.EvaluateFlag(numericValue.Value));
        }

        return (rangeText, string.IsNullOrWhiteSpace(manualFlag) ? "NORMAL" : manualFlag.Trim().ToUpperInvariant());
    }

    private static string NormalizeGender(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "ALL";
        var v = raw.Trim().ToUpperInvariant();
        if (v is "M" or "MALE") return "MALE";
        if (v is "F" or "FEMALE") return "FEMALE";
        return "ALL";
    }

    public static LabTestCatalogItemDto MapCatalog(LabTestCatalogItem t) => new(
        t.Id, t.OrganizationId, t.TestCode, t.Name, t.Department, t.SampleType, t.LoincCode,
        t.ChargeMasterCode, t.DefaultPrice, t.TurnaroundHours, t.Unit, t.IsActive,
        t.ReferenceRanges.Select(r => new LabReferenceRangeDto(
            r.Id, r.Gender, r.MinAgeDays, r.MaxAgeDays, r.NormalLow, r.NormalHigh,
            r.CriticalLow, r.CriticalHigh, r.DisplayText)).ToList());

    public static LabSampleDto MapSample(LabSample s) => new(
        s.Id, s.LabOrderId, s.Barcode, s.SampleType, s.Status, s.CollectedByUserId,
        s.CollectedAtUtc, s.ReceivedByUserId, s.ReceivedAtUtc, s.RejectionReason);

    public static LabResultDto MapResult(LabResult r) => new(
        r.Id, r.LabOrderItemId, r.Version, r.IsCurrent, r.NumericValue, r.TextValue,
        r.Unit, r.ReferenceRangeText, r.Flag, r.IsVerified, r.EnteredByUserId,
        r.EnteredAtUtc, r.VerifiedByUserId, r.VerifiedAtUtc, r.AmendmentReason);

    public static LabOrderDto MapOrder(LabOrder o) => new(
        o.Id, o.OrderNumber, o.BranchId, o.PatientId, o.EncounterId, o.OrderingDoctorId,
        o.DepartmentId, o.Priority, o.Status, o.InvoiceId, o.ClinicalIndication, o.OrderedAtUtc,
        o.Items.Select(i =>
        {
            var history = i.Results.OrderByDescending(r => r.Version).Select(MapResult).ToList();
            return new LabOrderItemDto(i.Id, i.LabTestCatalogItemId, i.TestCode, i.TestName, i.Unit, i.Status,
                history.FirstOrDefault(r => r.IsCurrent), history);
        }).ToList(),
        o.Samples.OrderByDescending(s => s.CollectedAtUtc).Select(MapSample).ToList());
}

public static class LaboratoryModuleRegistration
{
    public static IServiceCollection AddLaboratoryModule(this IServiceCollection services, string? connectionString)
    {
        services.AddDbContext<LabModuleDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", LabModuleDbContext.Schema));
            options.AddInterceptors(sp.GetRequiredService<AuditableSoftDeleteInterceptor>());
        });

        services.AddScoped<ILabModuleSeeder, LabModuleSeeder>();
        services.AddScoped<LabWorkflowService>();
        services.AddScoped<ILabQueryApi>(sp => sp.GetRequiredService<LabWorkflowService>());
        return services;
    }
}

using System.Reflection;
using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Assets.Contracts;
using HospitalErp.Modules.Assets.Module.Data;
using HospitalErp.Modules.Audit.Contracts;
using HospitalErp.Modules.Audit.Module.Data;
using HospitalErp.Modules.Billing.Contracts;
using HospitalErp.Modules.Billing.Module.Data;
using HospitalErp.Modules.Clinical.Contracts;
using HospitalErp.Modules.Clinical.Module.Data;
using HospitalErp.Modules.Emergency.Contracts;
using HospitalErp.Modules.Emergency.Module.Data;
using HospitalErp.Modules.Fhir.Contracts;
using HospitalErp.Modules.Fhir.Module.Services;
using HospitalErp.Modules.Finance.Contracts;
using HospitalErp.Modules.Finance.Module.Data;
using HospitalErp.Modules.Hr.Contracts;
using HospitalErp.Modules.Hr.Module.Data;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Modules.Identity.Module.Data;
using HospitalErp.Modules.Insurance.Contracts;
using HospitalErp.Modules.Insurance.Module.Data;
using HospitalErp.Modules.Ipd.Contracts;
using HospitalErp.Modules.Ipd.Module.Data;
using HospitalErp.Modules.Laboratory.Contracts;
using HospitalErp.Modules.Laboratory.Module.Data;
using HospitalErp.Modules.Outpatient.Contracts;
using HospitalErp.Modules.Outpatient.Module.Data;
using HospitalErp.Modules.Patients.Contracts;
using HospitalErp.Modules.Patients.Module.Data;
using HospitalErp.Modules.Pharmacy.Contracts;
using HospitalErp.Modules.Pharmacy.Module.Data;
using HospitalErp.Modules.Procurement.Contracts;
using HospitalErp.Modules.Procurement.Module.Data;
using HospitalErp.Modules.Radiology.Contracts;
using HospitalErp.Modules.Radiology.Module.Data;
using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.ArchitectureTests;

public class ModularMonolithArchitectureTests
{
    private static readonly Assembly[] ModuleAssemblies =
    {
        typeof(AuditDbContext).Assembly,
        typeof(IdentityModuleDbContext).Assembly,
        typeof(PatientsModuleDbContext).Assembly,
        typeof(BillingModuleDbContext).Assembly,
        typeof(OpdModuleDbContext).Assembly,
        typeof(ClinicalModuleDbContext).Assembly,
        typeof(PharmacyModuleDbContext).Assembly,
        typeof(LabModuleDbContext).Assembly,
        typeof(IpdModuleDbContext).Assembly,
        typeof(ErModuleDbContext).Assembly,
        typeof(RadiologyModuleDbContext).Assembly,
        typeof(FhirR4ExportService).Assembly,
        typeof(FinanceModuleDbContext).Assembly,
        typeof(InsuranceModuleDbContext).Assembly,
        typeof(ProcurementModuleDbContext).Assembly,
        typeof(AssetsModuleDbContext).Assembly,
        typeof(HrModuleDbContext).Assembly
    };

    private static readonly Assembly[] ContractAssemblies =
    {
        typeof(IPhiAccessLogger).Assembly,
        typeof(IBranchQueryApi).Assembly,
        typeof(IPatientQueryApi).Assembly,
        typeof(IBillingChargeApi).Assembly,
        typeof(IOpdAppointmentApi).Assembly,
        typeof(IEncounterQueryApi).Assembly,
        typeof(IFormularyQueryApi).Assembly,
        typeof(ILabModuleSeeder).Assembly,
        typeof(IIpdAdmissionApi).Assembly,
        typeof(ErVisitDto).Assembly,
        typeof(IRadiologyQueryApi).Assembly,
        typeof(IFhirR4Exporter).Assembly,
        typeof(IFinanceGlApi).Assembly,
        typeof(IInsuranceModuleSeeder).Assembly,
        typeof(IProcurementModuleSeeder).Assembly,
        typeof(IBiomedicalMaintenanceAlertJob).Assembly,
        typeof(IHrModuleSeeder).Assembly
    };

    [Fact]
    public void SharedKernel_MustNotDependOnModulesOrInfrastructure()
    {
        var refs = typeof(Entity).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        Assert.DoesNotContain(refs, r => r.EndsWith(".Module", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(refs, r => r.EndsWith(".Contracts", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(refs, r => r.Contains("Infrastructure", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(refs, r => r.Contains("Security", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ContractsAssemblies_MustNeverDependOnModuleImplementations()
    {
        foreach (var contractAsm in ContractAssemblies)
        {
            var refs = contractAsm.GetReferencedAssemblies().Select(a => a.Name!).ToList();
            Assert.DoesNotContain(refs, r => r.EndsWith(".Module", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void Modules_MustNotReferenceOtherModuleImplementations_OnlyContracts()
    {
        Assert.Equal(17, ModuleAssemblies.Length);
        var allModuleNames = ModuleAssemblies.Select(a => a.GetName().Name!).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var moduleAsm in ModuleAssemblies)
        {
            var selfName = moduleAsm.GetName().Name!;
            var forbiddenRefs = moduleAsm.GetReferencedAssemblies()
                .Select(a => a.Name!)
                .Where(refName => allModuleNames.Contains(refName) && !refName.Equals(selfName, StringComparison.OrdinalIgnoreCase))
                .ToList();

            Assert.Empty(forbiddenRefs);
        }
    }

    [Fact]
    public void OperationalModuleDbContexts_MustInheritFromModuleDbContextBase()
    {
        var operationalContexts = new[]
        {
            typeof(IdentityModuleDbContext),
            typeof(PatientsModuleDbContext),
            typeof(BillingModuleDbContext),
            typeof(OpdModuleDbContext),
            typeof(ClinicalModuleDbContext),
            typeof(PharmacyModuleDbContext),
            typeof(LabModuleDbContext),
            typeof(IpdModuleDbContext),
            typeof(ErModuleDbContext),
            typeof(RadiologyModuleDbContext),
            typeof(FinanceModuleDbContext),
            typeof(InsuranceModuleDbContext),
            typeof(ProcurementModuleDbContext),
            typeof(AssetsModuleDbContext),
            typeof(HrModuleDbContext)
        };

        foreach (var ctx in operationalContexts)
        {
            Assert.True(typeof(ModuleDbContextBase).IsAssignableFrom(ctx), $"{ctx.Name} must inherit from ModuleDbContextBase.");
        }
    }
}

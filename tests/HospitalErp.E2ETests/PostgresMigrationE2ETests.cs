using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HospitalErp.SharedKernel.Security;
using Testcontainers.PostgreSql;

namespace HospitalErp.E2ETests;

/// <summary>
/// Live PostgreSQL 15 integration test suite that applies ALL 17 EF Core migrations (MigrateAsync)
/// and runs all 11 module seeders against a real PostgreSQL instance.
/// Uses TEST_POSTGRES_CONNECTION in CI, or spins up an ephemeral postgres:15-alpine container via Testcontainers locally.
/// </summary>
[Trait("Category", "Postgres")]
public sealed class PostgresMigrationE2ETests
{
    private static readonly Guid MainBranchId = Guid.Parse("01900000-0000-7000-8000-000000000010");

    [Fact]
    public async Task All17SchemaMigrations_Seeders_AndHttpEndpoints_SucceedOnLivePostgres15()
    {
        var envConn = Environment.GetEnvironmentVariable("TEST_POSTGRES_CONNECTION");
        PostgreSqlContainer? container = null;
        string connectionString;

        if (!string.IsNullOrWhiteSpace(envConn))
        {
            connectionString = envConn;
        }
        else
        {
            container = new PostgreSqlBuilder()
                .WithImage("postgres:15-alpine")
                .WithDatabase("HospitalErpTestDb")
                .WithUsername("postgres")
                .WithPassword("postgres_test_pw")
                .Build();
            await container.StartAsync();
            connectionString = container.GetConnectionString();
        }

        try
        {
            await using var factory = new ErpWebApplicationFactory(connectionString);
            using var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer", ErpWebApplicationFactory.CreateJwtToken(HospitalRoles.SuperAdmin, branchId: MainBranchId));
            client.DefaultRequestHeaders.Add("X-Branch-Id", MainBranchId.ToString());

            // Boot triggers MigrateAsync() on all 17 DbContexts + all 11 idempotent seeders!
            var branches = await client.GetAsync("/api/v1/branches");
            Assert.Equal(HttpStatusCode.OK, branches.StatusCode);

            var patRes = await client.PostAsJsonAsync("/api/v1/patients", new
            {
                firstName = "Live", lastName = "PostgresPatient", dateOfBirth = "1990-01-15", gender = "Female", nationalId = "PG-ID-12345"
            });
            Assert.Equal(HttpStatusCode.Created, patRes.StatusCode);

            var tbRes = await client.GetAsync("/api/v1/finance/reports/trial-balance");
            Assert.Equal(HttpStatusCode.OK, tbRes.StatusCode);
            using var tbDoc = JsonDocument.Parse(await tbRes.Content.ReadAsStringAsync());
            Assert.True(tbDoc.RootElement.GetProperty("data").GetProperty("isBalanced").GetBoolean());

            var fhirMeta = await client.GetAsync("/fhir/r4/metadata");
            Assert.Equal(HttpStatusCode.OK, fhirMeta.StatusCode);
        }
        finally
        {
            if (container != null)
            {
                await container.DisposeAsync();
            }
        }
    }
}

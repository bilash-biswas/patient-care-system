using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using PatientManagementSystem.Data;
using PatientManagementSystem.Helpers;
using PatientManagementSystem.Services;
using Hangfire;
using Hangfire.PostgreSql;
using Hangfire.Dashboard;
using HospitalErp.Infrastructure.Persistence;
using HospitalErp.Modules.Audit.Contracts;
using HospitalErp.Modules.Audit.Module.Controllers;
using HospitalErp.Modules.Audit.Module.Data;
using HospitalErp.Modules.Audit.Module.Services;
using HospitalErp.Modules.Identity.Contracts;
using HospitalErp.Modules.Identity.Module.Controllers;
using HospitalErp.Modules.Identity.Module.Data;
using HospitalErp.Modules.Identity.Module.Services;
using HospitalErp.Modules.Patients.Module.Controllers;
using HospitalErp.Modules.Patients.Module.Data;
using HospitalErp.Modules.Patients.Module.Services;
using HospitalErp.Modules.Billing.Contracts;
using HospitalErp.Modules.Billing.Module.Controllers;
using HospitalErp.Modules.Billing.Module.Data;
using HospitalErp.Modules.Billing.Module.Services;
using HospitalErp.Modules.Outpatient.Module.Controllers;
using HospitalErp.Modules.Outpatient.Module.Data;
using HospitalErp.Modules.Outpatient.Module.Hubs;
using HospitalErp.Modules.Outpatient.Module.Services;
using HospitalErp.Modules.Clinical.Contracts;
using HospitalErp.Modules.Clinical.Module.Controllers;
using HospitalErp.Modules.Clinical.Module.Data;
using HospitalErp.Modules.Clinical.Module.Services;
using HospitalErp.Modules.Pharmacy.Contracts;
using HospitalErp.Modules.Pharmacy.Module.Controllers;
using HospitalErp.Modules.Pharmacy.Module.Data;
using HospitalErp.Modules.Pharmacy.Module.Services;
using HospitalErp.Modules.Laboratory.Contracts;
using HospitalErp.Modules.Laboratory.Module.Controllers;
using HospitalErp.Modules.Laboratory.Module.Data;
using HospitalErp.Modules.Laboratory.Module.Services;
using HospitalErp.Modules.Ipd.Contracts;
using HospitalErp.Modules.Ipd.Module.Controllers;
using HospitalErp.Modules.Ipd.Module.Data;
using HospitalErp.Modules.Ipd.Module.Services;
using HospitalErp.Modules.Emergency.Module.Controllers;
using HospitalErp.Modules.Emergency.Module.Data;
using HospitalErp.Modules.Emergency.Module.Services;
using HospitalErp.Modules.Radiology.Contracts;
using HospitalErp.Modules.Radiology.Module.Controllers;
using HospitalErp.Modules.Radiology.Module.Data;
using HospitalErp.Modules.Radiology.Module.Services;
using HospitalErp.Modules.Fhir.Module.Controllers;
using HospitalErp.Modules.Fhir.Module.Services;
using HospitalErp.Modules.Finance.Contracts;
using HospitalErp.Modules.Finance.Module.Controllers;
using HospitalErp.Modules.Finance.Module.Data;
using HospitalErp.Modules.Finance.Module.Services;
using HospitalErp.Modules.Insurance.Contracts;
using HospitalErp.Modules.Insurance.Module.Controllers;
using HospitalErp.Modules.Insurance.Module.Data;
using HospitalErp.Modules.Insurance.Module.Services;
using HospitalErp.Modules.Procurement.Contracts;
using HospitalErp.Modules.Procurement.Module.Controllers;
using HospitalErp.Modules.Procurement.Module.Data;
using HospitalErp.Modules.Procurement.Module.Services;
using HospitalErp.Modules.Assets.Contracts;
using HospitalErp.Modules.Assets.Module.Controllers;
using HospitalErp.Modules.Assets.Module.Data;
using HospitalErp.Modules.Assets.Module.Services;
using HospitalErp.Modules.Hr.Contracts;
using HospitalErp.Modules.Hr.Module.Controllers;
using HospitalErp.Modules.Hr.Module.Data;
using HospitalErp.Modules.Hr.Module.Services;
using HospitalErp.Security;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container
builder.Services.AddControllers()
    .AddApplicationPart(typeof(AuditV1Controller).Assembly)
    .AddApplicationPart(typeof(BranchesV1Controller).Assembly)
    .AddApplicationPart(typeof(PatientsV1Controller).Assembly)
    .AddApplicationPart(typeof(BillingV1Controller).Assembly)
    .AddApplicationPart(typeof(OutpatientV1Controller).Assembly)
    .AddApplicationPart(typeof(ClinicalV1Controller).Assembly)
    .AddApplicationPart(typeof(PharmacyV1Controller).Assembly)
    .AddApplicationPart(typeof(LabV1Controller).Assembly)
    .AddApplicationPart(typeof(IpdV1Controller).Assembly)
    .AddApplicationPart(typeof(ErV1Controller).Assembly)
    .AddApplicationPart(typeof(RadiologyV1Controller).Assembly)
    .AddApplicationPart(typeof(FhirR4Controller).Assembly)
    .AddApplicationPart(typeof(FinanceV1Controller).Assembly)
    .AddApplicationPart(typeof(InsuranceV1Controller).Assembly)
    .AddApplicationPart(typeof(ProcurementV1Controller).Assembly)
    .AddApplicationPart(typeof(AssetsV1Controller).Assembly)
    .AddApplicationPart(typeof(HrV1Controller).Assembly)
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
    });

builder.Services.AddSignalR();
builder.Services.AddHealthChecks();

// Configure Swagger/OpenAPI
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "Patient Management System API",
        Version = "v1",
        Description = "API for managing patients, appointments, and medical records."
    });

    // Configure JWT Authentication for Swagger
    options.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = Microsoft.OpenApi.Models.ParameterLocation.Header,
        Description = "JWT Authorization header using the Bearer scheme. \r\n\r\n Enter 'Bearer' [space] and then your token in the text input below.\r\n\r\nExample: \"Bearer 12345abcdef\""
    });

    options.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
    {
        {
            new Microsoft.OpenApi.Models.OpenApiSecurityScheme
            {
                Reference = new Microsoft.OpenApi.Models.OpenApiReference
                {
                    Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            new string[] {}
        }
    });

    // Include XML comments
    var xmlFile = $"{System.Reflection.Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = System.IO.Path.Combine(AppContext.BaseDirectory, xmlFile);
    options.IncludeXmlComments(xmlPath);
});

// Configure DbContext with PostgreSQL
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(connectionString));

// Register Hospital ERP Modular Monolith BuildingBlocks & Modules (Phase 1 + Phase 2 Core HIMS)
builder.Services.AddHospitalErpSecurity();
builder.Services.AddHospitalErpInfrastructure();
builder.Services.AddAuditModule(connectionString);
builder.Services.AddIdentityModule(connectionString);
builder.Services.AddPatientsModule(connectionString);
builder.Services.AddBillingModule(connectionString);
builder.Services.AddOutpatientModule(connectionString);
builder.Services.AddClinicalModule(connectionString);
builder.Services.AddPharmacyModule(connectionString);
builder.Services.AddLaboratoryModule(connectionString);
builder.Services.AddIpdModule(connectionString);
builder.Services.AddEmergencyModule(connectionString);
builder.Services.AddRadiologyModule(connectionString);
builder.Services.AddFhirModule();
builder.Services.AddFinanceModule(connectionString);
builder.Services.AddInsuranceModule(connectionString);
builder.Services.AddProcurementModule(connectionString);
builder.Services.AddAssetsModule(connectionString);
builder.Services.AddHrModule(connectionString);
builder.Services.AddScoped<HospitalErp.SharedKernel.Domain.IOutboxEventHandler, CriticalLabAlertOutboxHandler>();
builder.Services.AddScoped<HospitalErp.SharedKernel.Domain.IOutboxEventHandler, CriticalRadiologyAlertOutboxHandler>();

var isTesting = builder.Environment.IsEnvironment("Testing");

if (!isTesting)
{
    // Configure Hangfire with PostgreSQL
    builder.Services.AddHangfire(configuration => configuration
        .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings()
        .UsePostgreSqlStorage(c => c.UseNpgsqlConnection(connectionString)));

    builder.Services.AddHangfireServer();

    // Configure Redis Distributed Cache
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = builder.Configuration.GetConnectionString("Redis") ?? "localhost:6379";
        options.InstanceName = "PatientMgmt_";
    });
}
else
{
    builder.Services.AddDistributedMemoryCache();
}

// Configure Rate Limiting
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddFixedWindowLimiter(policyName: "fixed", options =>
    {
        options.PermitLimit = 100;
        options.Window = TimeSpan.FromMinutes(1);
        options.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        options.QueueLimit = 2;
    });

    options.AddTokenBucketLimiter(policyName: "auth", options =>
    {
        options.TokenLimit = 10;
        options.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        options.QueueLimit = 2;
        options.ReplenishmentPeriod = TimeSpan.FromMinutes(1);
        options.TokensPerPeriod = 5;
        options.AutoReplenishment = true;
    });
});

// Configure JWT settings
var jwtSecret = builder.Configuration["JwtSettings:Secret"];
if (string.IsNullOrWhiteSpace(jwtSecret) || jwtSecret.Length < 32)
{
    throw new InvalidOperationException("JwtSettings:Secret must be configured via environment variables or User Secrets and be at least 32 characters.");
}

var jwtSettings = new JwtSettings
{
    Secret = jwtSecret,
    Issuer = builder.Configuration["JwtSettings:Issuer"] ?? "PatientManagementSystem",
    Audience = builder.Configuration["JwtSettings:Audience"] ?? "PatientManagementSystemClient",
    TokenExpirationInMinutes = int.Parse(builder.Configuration["JwtSettings:TokenExpirationInMinutes"] ?? "60"),
    RefreshTokenExpirationInDays = int.Parse(builder.Configuration["JwtSettings:RefreshTokenExpirationInDays"] ?? "7")
};
builder.Services.AddSingleton(jwtSettings);

// Register services
builder.Services.AddScoped<IJwtHelper, JwtHelper>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IPatientService, PatientService>();
builder.Services.AddScoped<INurseService, NurseService>();
builder.Services.AddScoped<IAppointmentService, AppointmentService>();
builder.Services.AddScoped<IMedicalRecordService, MedicalRecordService>();
builder.Services.AddScoped<IPrescriptionService, PrescriptionService>();
builder.Services.AddScoped<IChatService, ChatService>();
builder.Services.AddScoped<IBillingService, BillingService>();
builder.Services.AddScoped<IAdminService, AdminService>();
builder.Services.AddScoped<IReminderService, ReminderService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<IPdfGenerationService, PdfGenerationService>();
builder.Services.AddSingleton(typeof(DinkToPdf.Contracts.IConverter), new DinkToPdf.SynchronizedConverter(new DinkToPdf.PdfTools()));

// Configure AutoMapper
builder.Services.AddAutoMapper(typeof(Program).Assembly);

// Configure JWT Authentication
var key = Encoding.UTF8.GetBytes(jwtSettings.Secret);

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = builder.Environment.IsProduction();
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(key),
        ValidateIssuer = true,
        ValidIssuer = jwtSettings.Issuer,
        ValidateAudience = true,
        ValidAudience = jwtSettings.Audience,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero
    };
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            var path = context.HttpContext.Request.Path;
            if (!string.IsNullOrEmpty(accessToken) && 
                (path.StartsWithSegments("/hubs/chat") ||
                 path.StartsWithSegments("/hubs/notifications") ||
                 path.StartsWithSegments("/hubs/queue")))
            {
                context.Token = accessToken;
            }
            return Task.CompletedTask;
        }
    };
});

// Configure Authorization
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin"));
    options.AddPolicy("MedicalStaffOnly", policy => policy.RequireRole("Admin", "Doctor", "Nurse"));
    options.AddPolicy("DoctorOnly", policy => policy.RequireRole("Doctor"));
    options.AddPolicy("PatientOnly", policy => policy.RequireRole("Patient"));
});

// Add CORS (configurable via Cors:AllowedOrigins + loopback origins for Electron Desktop standalone renderer)
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? new[] { "http://localhost:3000", "http://localhost:5173" };
var allowedOriginSet = new HashSet<string>(allowedOrigins, StringComparer.OrdinalIgnoreCase);

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policyBuilder =>
    {
        policyBuilder.SetIsOriginAllowed(origin =>
        {
            if (allowedOriginSet.Contains(origin)) return true;
            if (Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                (uri.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
                 uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
            return false;
        })
        .AllowAnyMethod()
        .AllowAnyHeader()
        .AllowCredentials();
    });
});

var app = builder.Build();

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseExceptionMiddleware();

// Enable Swagger UI
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "v1");
        options.RoutePrefix = string.Empty; // Set Swagger UI at the root
    });
}

app.UseCors("AllowFrontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapHealthChecks("/health");
app.MapControllers();
app.MapHub<PatientManagementSystem.Hubs.NotificationHub>("/hubs/notifications");
app.MapHub<PatientManagementSystem.Hubs.ChatHub>("/hubs/chat");
app.MapHub<OpdQueueHub>("/hubs/queue");

// Apply EF Core migrations cleanly across legacy + Modular Monolith schemas and seed safely
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var dbContext = services.GetRequiredService<ApplicationDbContext>();
    if (dbContext.Database.IsRelational())
    {
        await dbContext.Database.MigrateAsync();
        await services.GetRequiredService<AuditDbContext>().Database.MigrateAsync();
        await services.GetRequiredService<IdentityModuleDbContext>().Database.MigrateAsync();
        await services.GetRequiredService<PatientsModuleDbContext>().Database.MigrateAsync();
        await services.GetRequiredService<BillingModuleDbContext>().Database.MigrateAsync();
        await services.GetRequiredService<OpdModuleDbContext>().Database.MigrateAsync();
        await services.GetRequiredService<ClinicalModuleDbContext>().Database.MigrateAsync();
        await services.GetRequiredService<PharmacyModuleDbContext>().Database.MigrateAsync();
        await services.GetRequiredService<LabModuleDbContext>().Database.MigrateAsync();
        await services.GetRequiredService<IpdModuleDbContext>().Database.MigrateAsync();
        await services.GetRequiredService<ErModuleDbContext>().Database.MigrateAsync();
        await services.GetRequiredService<RadiologyModuleDbContext>().Database.MigrateAsync();
        await services.GetRequiredService<FinanceModuleDbContext>().Database.MigrateAsync();
        await services.GetRequiredService<InsuranceModuleDbContext>().Database.MigrateAsync();
        await services.GetRequiredService<ProcurementModuleDbContext>().Database.MigrateAsync();
        await services.GetRequiredService<AssetsModuleDbContext>().Database.MigrateAsync();
        await services.GetRequiredService<HrModuleDbContext>().Database.MigrateAsync();
    }
    await SeedData.InitializeAsync(services);
    await services.GetRequiredService<IIdentityModuleSeeder>().SeedAsync();
    await services.GetRequiredService<IBillingModuleSeeder>().SeedAsync();
    await services.GetRequiredService<IClinicalModuleSeeder>().SeedAsync();
    await services.GetRequiredService<IPharmacyModuleSeeder>().SeedAsync();
    await services.GetRequiredService<ILabModuleSeeder>().SeedAsync();
    await services.GetRequiredService<IIpdModuleSeeder>().SeedAsync();
    await services.GetRequiredService<IRadiologyModuleSeeder>().SeedAsync();
    await services.GetRequiredService<IFinanceModuleSeeder>().SeedAsync();
    await services.GetRequiredService<IInsuranceModuleSeeder>().SeedAsync();
    await services.GetRequiredService<IProcurementModuleSeeder>().SeedAsync();
    await services.GetRequiredService<IHrModuleSeeder>().SeedAsync();

    if (app.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("SeedSettings:EnableBulkSeed"))
    {
        await SeedData.SeedBulkDataAsync(services);
    }
}

if (!isTesting)
{
    // Enable Hangfire Dashboard
    app.UseHangfireDashboard("/hangfire", new DashboardOptions
    {
        Authorization = new[] { new HangfireAdminAuthorizationFilter() }
    });

    // Schedule Daily Reminders (Runs at 8:00 AM UTC every day)
    RecurringJob.AddOrUpdate<IReminderService>(
        "send-appointment-reminders",
        service => service.SendUpcomingAppointmentReminders(),
        "0 8 * * *");

    // Schedule Transactional Outbox Dispatcher (Runs every minute)
    RecurringJob.AddOrUpdate<IOutboxProcessor>(
        "process-erp-outbox",
        processor => processor.ProcessPendingBatchAsync(50, CancellationToken.None),
        "* * * * *");

    // Schedule Pharmacy Daily Low-Stock & Expiry Alert Scan (Runs at 6:00 AM UTC daily)
    RecurringJob.AddOrUpdate<IPharmacyAlertJob>(
        "pharmacy-daily-stock-expiry-alerts",
        job => job.RunDailyAlertsAsync(CancellationToken.None),
        "0 6 * * *");

    // Schedule IPD Nightly Daily Bed Charge Posting (Runs at 00:05 UTC daily)
    RecurringJob.AddOrUpdate<IDailyBedBillingJob>(
        "ipd-nightly-bed-charges",
        job => job.PostDailyBedChargesAsync(DateOnly.FromDateTime(DateTime.UtcNow), CancellationToken.None),
        "5 0 * * *");

    // Schedule Biomedical CMMS Daily Calibration & PM Compliance Scan (Runs at 07:00 UTC daily)
    RecurringJob.AddOrUpdate<IBiomedicalMaintenanceAlertJob>(
        "biomedical-daily-compliance-scan",
        job => job.RunDailyComplianceScanAsync(CancellationToken.None),
        "0 7 * * *");
}

app.Run();

public partial class Program { }

public class HangfireAdminAuthorizationFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var httpContext = context.GetHttpContext();
        
        // Allow in development environment for convenience, but secure in production
        var env = httpContext.RequestServices.GetRequiredService<IWebHostEnvironment>();
        if (env.IsDevelopment())
        {
            return true;
        }

        // Allow authenticated Admins only
        return httpContext.User.Identity?.IsAuthenticated == true && 
               httpContext.User.IsInRole("Admin");
    }
}
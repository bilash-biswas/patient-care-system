using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Emergency.Module.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialErSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "er");

            migrationBuilder.CreateTable(
                name: "er_visits",
                schema: "er",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    VisitNumber = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: true),
                    TemporaryAlias = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    IsUnknownPatient = table.Column<bool>(type: "boolean", nullable: false),
                    EncounterId = table.Column<Guid>(type: "uuid", nullable: true),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    ArrivalMode = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    ChiefComplaint = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    EsiTriageLevel = table.Column<int>(type: "integer", nullable: true),
                    AssignedBay = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    AttendingDoctorId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    Disposition = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: true),
                    AdmittedIpdAdmissionId = table.Column<Guid>(type: "uuid", nullable: true),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: true),
                    ArrivedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TriagedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DispositionAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeletedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_er_visits", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "sequence_counters",
                schema: "er",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Prefix = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    LastValue = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sequence_counters", x => new { x.OrganizationId, x.Prefix, x.Year });
                });

            migrationBuilder.CreateTable(
                name: "er_triage_assessments",
                schema: "er",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    ErVisitId = table.Column<Guid>(type: "uuid", nullable: false),
                    EsiLevel = table.Column<int>(type: "integer", nullable: false),
                    ChiefComplaint = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    AirwayStatus = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    BreathingStatus = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CirculationStatus = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    GcsScore = table.Column<int>(type: "integer", nullable: true),
                    TempC = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: true),
                    HeartRateBpm = table.Column<int>(type: "integer", nullable: true),
                    BpSystolic = table.Column<int>(type: "integer", nullable: true),
                    BpDiastolic = table.Column<int>(type: "integer", nullable: true),
                    Spo2Pct = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: true),
                    PainScore = table.Column<int>(type: "integer", nullable: true),
                    TriagedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    AssessedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeletedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_er_triage_assessments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_er_triage_assessments_er_visits_ErVisitId",
                        column: x => x.ErVisitId,
                        principalSchema: "er",
                        principalTable: "er_visits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_er_triage_assessments_ErVisitId",
                schema: "er",
                table: "er_triage_assessments",
                column: "ErVisitId");

            migrationBuilder.CreateIndex(
                name: "IX_er_visits_BranchId_PatientId",
                schema: "er",
                table: "er_visits",
                columns: new[] { "BranchId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_er_visits_BranchId_Status_EsiTriageLevel",
                schema: "er",
                table: "er_visits",
                columns: new[] { "BranchId", "Status", "EsiTriageLevel" });

            migrationBuilder.CreateIndex(
                name: "IX_er_visits_VisitNumber",
                schema: "er",
                table: "er_visits",
                column: "VisitNumber",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "er_triage_assessments",
                schema: "er");

            migrationBuilder.DropTable(
                name: "sequence_counters",
                schema: "er");

            migrationBuilder.DropTable(
                name: "er_visits",
                schema: "er");
        }
    }
}

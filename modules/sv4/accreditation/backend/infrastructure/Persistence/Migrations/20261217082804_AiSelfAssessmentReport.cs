using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ObeAunQa.Modules.Accreditation.infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AiSelfAssessmentReport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ai_usage_operation_ck",
                schema: "accreditation",
                table: "ai_usage");

            migrationBuilder.CreateTable(
                name: "self_assessment_reports",
                schema: "accreditation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    accreditation_id = table.Column<long>(type: "bigint", nullable: false),
                    version_id = table.Column<long>(type: "bigint", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    facts = table.Column<string>(type: "jsonb", nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    approved_by = table.Column<long>(type: "bigint", nullable: true),
                    approved_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    evidence_id = table.Column<long>(type: "bigint", nullable: true),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("self_assessment_reports_pkey", x => x.id);
                    table.CheckConstraint("self_assessment_reports_status_ck", "status IN ('draft', 'approved')");
                    table.ForeignKey(
                        name: "self_assessment_reports_accreditation_id_fkey",
                        column: x => x.accreditation_id,
                        principalSchema: "accreditation",
                        principalTable: "program_accreditations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "self_assessment_reports_evidence_id_fkey",
                        column: x => x.evidence_id,
                        principalSchema: "accreditation",
                        principalTable: "evidences",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "self_assessment_sections",
                schema: "accreditation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    report_id = table.Column<long>(type: "bigint", nullable: false),
                    criterion_id = table.Column<long>(type: "bigint", nullable: false),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    content = table.Column<string>(type: "jsonb", nullable: true),
                    sources = table.Column<string>(type: "jsonb", nullable: false),
                    suggested_rating = table.Column<int>(type: "integer", nullable: true),
                    rating = table.Column<int>(type: "integer", nullable: true),
                    rating_rationale = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    model = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    prompt_version = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    dropped_refs = table.Column<int>(type: "integer", nullable: false),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    generated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<long>(type: "bigint", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    approved_by = table.Column<long>(type: "bigint", nullable: true),
                    approved_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("self_assessment_sections_pkey", x => x.id);
                    table.CheckConstraint("self_assessment_sections_rating_ck", "(rating IS NULL OR rating BETWEEN 1 AND 7) AND (suggested_rating IS NULL OR suggested_rating BETWEEN 1 AND 7)");
                    table.CheckConstraint("self_assessment_sections_status_ck", "status IN ('pending', 'generated', 'failed', 'edited', 'approved')");
                    table.ForeignKey(
                        name: "self_assessment_sections_criterion_id_fkey",
                        column: x => x.criterion_id,
                        principalSchema: "accreditation",
                        principalTable: "aun_criteria",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "self_assessment_sections_report_id_fkey",
                        column: x => x.report_id,
                        principalSchema: "accreditation",
                        principalTable: "self_assessment_reports",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ai_usage_operation_ck",
                schema: "accreditation",
                table: "ai_usage",
                sql: "operation IN ('claims', 'rubric', 'evidence', 'suggestions', 'report')");

            migrationBuilder.CreateIndex(
                name: "IX_self_assessment_reports_evidence_id",
                schema: "accreditation",
                table: "self_assessment_reports",
                column: "evidence_id");

            migrationBuilder.CreateIndex(
                name: "IX_self_assessment_reports_school_id",
                schema: "accreditation",
                table: "self_assessment_reports",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "self_assessment_reports_round_ix",
                schema: "accreditation",
                table: "self_assessment_reports",
                column: "accreditation_id");

            migrationBuilder.CreateIndex(
                name: "IX_self_assessment_sections_criterion_id",
                schema: "accreditation",
                table: "self_assessment_sections",
                column: "criterion_id");

            migrationBuilder.CreateIndex(
                name: "IX_self_assessment_sections_school_id",
                schema: "accreditation",
                table: "self_assessment_sections",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "self_assessment_sections_uq",
                schema: "accreditation",
                table: "self_assessment_sections",
                columns: new[] { "report_id", "criterion_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "self_assessment_sections",
                schema: "accreditation");

            migrationBuilder.DropTable(
                name: "self_assessment_reports",
                schema: "accreditation");

            migrationBuilder.DropCheckConstraint(
                name: "ai_usage_operation_ck",
                schema: "accreditation",
                table: "ai_usage");

            migrationBuilder.AddCheckConstraint(
                name: "ai_usage_operation_ck",
                schema: "accreditation",
                table: "ai_usage",
                sql: "operation IN ('claims', 'rubric', 'evidence', 'suggestions')");
        }
    }
}

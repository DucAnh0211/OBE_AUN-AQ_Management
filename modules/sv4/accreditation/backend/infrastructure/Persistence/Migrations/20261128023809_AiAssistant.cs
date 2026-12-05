using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ObeAunQa.Modules.Accreditation.infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AiAssistant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "reason",
                schema: "accreditation",
                table: "requirement_evidence_links",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ai_analyzed_at",
                schema: "accreditation",
                table: "evidences",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ai_doc_type",
                schema: "accreditation",
                table: "evidences",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ai_error",
                schema: "accreditation",
                table: "evidences",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ai_model",
                schema: "accreditation",
                table: "evidences",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ai_prompt_version",
                schema: "accreditation",
                table: "evidences",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ai_status",
                schema: "accreditation",
                table: "evidences",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ai_summary",
                schema: "accreditation",
                table: "evidences",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "doc_type",
                schema: "accreditation",
                table: "evidences",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ai_usage",
                schema: "accreditation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    accreditation_id = table.Column<long>(type: "bigint", nullable: false),
                    sar_id = table.Column<long>(type: "bigint", nullable: true),
                    evidence_id = table.Column<long>(type: "bigint", nullable: true),
                    requirement_id = table.Column<long>(type: "bigint", nullable: true),
                    operation = table.Column<string>(type: "text", nullable: false),
                    model = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    prompt_version = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    input_tokens = table.Column<int>(type: "integer", nullable: false),
                    output_tokens = table.Column<int>(type: "integer", nullable: false),
                    calls = table.Column<int>(type: "integer", nullable: false),
                    duration_ms = table.Column<int>(type: "integer", nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("ai_usage_pkey", x => x.id);
                    table.CheckConstraint("ai_usage_counts_ck", "input_tokens >= 0 AND output_tokens >= 0 AND calls >= 0 AND duration_ms >= 0");
                    table.CheckConstraint("ai_usage_operation_ck", "operation IN ('claims', 'rubric', 'evidence', 'suggestions')");
                    table.ForeignKey(
                        name: "ai_usage_accreditation_id_fkey",
                        column: x => x.accreditation_id,
                        principalSchema: "accreditation",
                        principalTable: "program_accreditations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "aun_requirement_checkpoints",
                schema: "accreditation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    requirement_id = table.Column<long>(type: "bigint", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ordinal = table.Column<int>(type: "integer", nullable: false),
                    text = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    text_en = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    questions = table.Column<string[]>(type: "text[]", nullable: false),
                    question_page = table.Column<int>(type: "integer", nullable: true),
                    rubric_version = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("aun_requirement_checkpoints_pkey", x => x.id);
                    table.CheckConstraint("aun_requirement_checkpoints_ordinal_ck", "ordinal > 0");
                    table.CheckConstraint("aun_requirement_checkpoints_page_ck", "question_page IS NULL OR question_page > 0");
                    table.ForeignKey(
                        name: "aun_requirement_checkpoints_requirement_id_fkey",
                        column: x => x.requirement_id,
                        principalSchema: "accreditation",
                        principalTable: "aun_requirements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "sar_requirement_checks",
                schema: "accreditation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    sar_id = table.Column<long>(type: "bigint", nullable: false),
                    requirement_id = table.Column<long>(type: "bigint", nullable: false),
                    section_id = table.Column<long>(type: "bigint", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    model = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    prompt_version = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    rubric_version = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    input_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true),
                    dropped_quotes = table.Column<int>(type: "integer", nullable: false),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("sar_requirement_checks_pkey", x => x.id);
                    table.CheckConstraint("sar_requirement_checks_dropped_ck", "dropped_quotes >= 0");
                    table.CheckConstraint("sar_requirement_checks_status_ck", "status IN ('running', 'done', 'failed', 'no_section')");
                    table.ForeignKey(
                        name: "sar_requirement_checks_requirement_id_fkey",
                        column: x => x.requirement_id,
                        principalSchema: "accreditation",
                        principalTable: "aun_requirements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "sar_requirement_checks_sar_id_fkey",
                        column: x => x.sar_id,
                        principalSchema: "accreditation",
                        principalTable: "sar_documents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "sar_requirement_checks_section_id_fkey",
                        column: x => x.section_id,
                        principalSchema: "accreditation",
                        principalTable: "sar_sections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "sar_checkpoint_findings",
                schema: "accreditation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    check_id = table.Column<long>(type: "bigint", nullable: false),
                    checkpoint_id = table.Column<long>(type: "bigint", nullable: false),
                    ai_status = table.Column<string>(type: "text", nullable: false),
                    ai_rationale = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    quotes = table.Column<string>(type: "jsonb", nullable: false),
                    reviewer_status = table.Column<string>(type: "text", nullable: true),
                    reviewer_note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    reviewed_by = table.Column<long>(type: "bigint", nullable: true),
                    reviewed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("sar_checkpoint_findings_pkey", x => x.id);
                    table.CheckConstraint("sar_checkpoint_findings_ai_ck", "ai_status IN ('addressed', 'partial', 'missing', 'unclear')");
                    table.CheckConstraint("sar_checkpoint_findings_review_ck", "(reviewer_status IS NULL) = (reviewed_by IS NULL)");
                    table.CheckConstraint("sar_checkpoint_findings_reviewer_ck", "reviewer_status IS NULL OR reviewer_status IN ('addressed', 'partial', 'missing')");
                    table.ForeignKey(
                        name: "sar_checkpoint_findings_check_id_fkey",
                        column: x => x.check_id,
                        principalSchema: "accreditation",
                        principalTable: "sar_requirement_checks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "sar_checkpoint_findings_checkpoint_id_fkey",
                        column: x => x.checkpoint_id,
                        principalSchema: "accreditation",
                        principalTable: "aun_requirement_checkpoints",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "evidences_ai_doc_type_ck",
                schema: "accreditation",
                table: "evidences",
                sql: "ai_doc_type IS NULL OR ai_doc_type IN ('decision_regulation', 'programme_spec', 'syllabus', 'meeting_minutes', 'survey_feedback', 'report', 'exam_rubric', 'plan', 'statistics', 'other')");

            migrationBuilder.AddCheckConstraint(
                name: "evidences_ai_document_ck",
                schema: "accreditation",
                table: "evidences",
                sql: "ai_status IS NULL OR kind = 'document'");

            migrationBuilder.AddCheckConstraint(
                name: "evidences_ai_status_ck",
                schema: "accreditation",
                table: "evidences",
                sql: "ai_status IS NULL OR ai_status IN ('done', 'failed', 'skipped')");

            migrationBuilder.AddCheckConstraint(
                name: "evidences_doc_type_ck",
                schema: "accreditation",
                table: "evidences",
                sql: "doc_type IS NULL OR doc_type IN ('decision_regulation', 'programme_spec', 'syllabus', 'meeting_minutes', 'survey_feedback', 'report', 'exam_rubric', 'plan', 'statistics', 'other')");

            migrationBuilder.CreateIndex(
                name: "ai_usage_round_ix",
                schema: "accreditation",
                table: "ai_usage",
                columns: new[] { "accreditation_id", "operation" });

            migrationBuilder.CreateIndex(
                name: "ai_usage_sar_ix",
                schema: "accreditation",
                table: "ai_usage",
                column: "sar_id");

            migrationBuilder.CreateIndex(
                name: "IX_ai_usage_school_id",
                schema: "accreditation",
                table: "ai_usage",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "aun_requirement_checkpoints_code_uq",
                schema: "accreditation",
                table: "aun_requirement_checkpoints",
                columns: new[] { "requirement_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "aun_requirement_checkpoints_ordinal_uq",
                schema: "accreditation",
                table: "aun_requirement_checkpoints",
                columns: new[] { "requirement_id", "ordinal" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_sar_checkpoint_findings_checkpoint_id",
                schema: "accreditation",
                table: "sar_checkpoint_findings",
                column: "checkpoint_id");

            migrationBuilder.CreateIndex(
                name: "IX_sar_checkpoint_findings_school_id",
                schema: "accreditation",
                table: "sar_checkpoint_findings",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "sar_checkpoint_findings_uq",
                schema: "accreditation",
                table: "sar_checkpoint_findings",
                columns: new[] { "check_id", "checkpoint_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_sar_requirement_checks_requirement_id",
                schema: "accreditation",
                table: "sar_requirement_checks",
                column: "requirement_id");

            migrationBuilder.CreateIndex(
                name: "IX_sar_requirement_checks_school_id",
                schema: "accreditation",
                table: "sar_requirement_checks",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "IX_sar_requirement_checks_section_id",
                schema: "accreditation",
                table: "sar_requirement_checks",
                column: "section_id");

            migrationBuilder.CreateIndex(
                name: "sar_requirement_checks_uq",
                schema: "accreditation",
                table: "sar_requirement_checks",
                columns: new[] { "sar_id", "requirement_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_usage",
                schema: "accreditation");

            migrationBuilder.DropTable(
                name: "sar_checkpoint_findings",
                schema: "accreditation");

            migrationBuilder.DropTable(
                name: "sar_requirement_checks",
                schema: "accreditation");

            migrationBuilder.DropTable(
                name: "aun_requirement_checkpoints",
                schema: "accreditation");

            migrationBuilder.DropCheckConstraint(
                name: "evidences_ai_doc_type_ck",
                schema: "accreditation",
                table: "evidences");

            migrationBuilder.DropCheckConstraint(
                name: "evidences_ai_document_ck",
                schema: "accreditation",
                table: "evidences");

            migrationBuilder.DropCheckConstraint(
                name: "evidences_ai_status_ck",
                schema: "accreditation",
                table: "evidences");

            migrationBuilder.DropCheckConstraint(
                name: "evidences_doc_type_ck",
                schema: "accreditation",
                table: "evidences");

            migrationBuilder.DropColumn(
                name: "reason",
                schema: "accreditation",
                table: "requirement_evidence_links");

            migrationBuilder.DropColumn(
                name: "ai_analyzed_at",
                schema: "accreditation",
                table: "evidences");

            migrationBuilder.DropColumn(
                name: "ai_doc_type",
                schema: "accreditation",
                table: "evidences");

            migrationBuilder.DropColumn(
                name: "ai_error",
                schema: "accreditation",
                table: "evidences");

            migrationBuilder.DropColumn(
                name: "ai_model",
                schema: "accreditation",
                table: "evidences");

            migrationBuilder.DropColumn(
                name: "ai_prompt_version",
                schema: "accreditation",
                table: "evidences");

            migrationBuilder.DropColumn(
                name: "ai_status",
                schema: "accreditation",
                table: "evidences");

            migrationBuilder.DropColumn(
                name: "ai_summary",
                schema: "accreditation",
                table: "evidences");

            migrationBuilder.DropColumn(
                name: "doc_type",
                schema: "accreditation",
                table: "evidences");
        }
    }
}

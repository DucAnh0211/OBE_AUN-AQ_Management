using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ObeAunQa.Modules.Accreditation.infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EvidenceGraph : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "aun_evidence_expectations",
                schema: "accreditation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    criterion_id = table.Column<long>(type: "bigint", nullable: false),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    lms_source = table.Column<string>(type: "text", nullable: true),
                    source_page = table.Column<int>(type: "integer", nullable: true),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("aun_evidence_expectations_pkey", x => x.id);
                    table.CheckConstraint("aun_evidence_expectations_kind_ck", "kind IN ('document', 'lms_data')");
                    table.CheckConstraint("aun_evidence_expectations_lms_ck", "(kind = 'lms_data') = (lms_source IS NOT NULL) AND (lms_source IS NULL OR lms_source IN ('plo_catalog', 'clo_plo_matrix', 'course_list', 'assessment_scheme', 'outcome_snapshot', 'gpa_summary'))");
                    table.CheckConstraint("aun_evidence_expectations_page_ck", "source_page IS NULL OR source_page > 0");
                    table.ForeignKey(
                        name: "aun_evidence_expectations_criterion_id_fkey",
                        column: x => x.criterion_id,
                        principalSchema: "accreditation",
                        principalTable: "aun_criteria",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "sar_documents",
                schema: "accreditation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    accreditation_id = table.Column<long>(type: "bigint", nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    model = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    prompt_version = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    lease = table.Column<Guid>(type: "uuid", nullable: true),
                    lease_until = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("sar_documents_pkey", x => x.id);
                    table.CheckConstraint("sar_documents_attempts_ck", "attempts >= 0");
                    table.CheckConstraint("sar_documents_status_ck", "status IN ('uploaded', 'sectioned', 'extracting', 'extracted', 'failed')");
                    table.ForeignKey(
                        name: "sar_documents_accreditation_id_fkey",
                        column: x => x.accreditation_id,
                        principalSchema: "accreditation",
                        principalTable: "program_accreditations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "sar_documents_document_id_fkey",
                        column: x => x.document_id,
                        principalSchema: "accreditation",
                        principalTable: "source_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sar_sections",
                schema: "accreditation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    sar_id = table.Column<long>(type: "bigint", nullable: false),
                    criterion_id = table.Column<long>(type: "bigint", nullable: false),
                    requirement_id = table.Column<long>(type: "bigint", nullable: true),
                    heading = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    text = table.Column<string>(type: "text", nullable: false),
                    locator_start = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    locator_end = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    ordinal = table.Column<int>(type: "integer", nullable: false),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("sar_sections_pkey", x => x.id);
                    table.CheckConstraint("sar_sections_ordinal_ck", "ordinal > 0");
                    table.ForeignKey(
                        name: "sar_sections_criterion_id_fkey",
                        column: x => x.criterion_id,
                        principalSchema: "accreditation",
                        principalTable: "aun_criteria",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "sar_sections_requirement_id_fkey",
                        column: x => x.requirement_id,
                        principalSchema: "accreditation",
                        principalTable: "aun_requirements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "sar_sections_sar_id_fkey",
                        column: x => x.sar_id,
                        principalSchema: "accreditation",
                        principalTable: "sar_documents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "sar_claims",
                schema: "accreditation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    sar_id = table.Column<long>(type: "bigint", nullable: false),
                    section_id = table.Column<long>(type: "bigint", nullable: false),
                    ordinal = table.Column<int>(type: "integer", nullable: false),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    cited_codes = table.Column<string[]>(type: "text[]", nullable: false),
                    lms_topics = table.Column<string[]>(type: "text[]", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    model = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    reviewed_by = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("sar_claims_pkey", x => x.id);
                    table.CheckConstraint("sar_claims_ordinal_ck", "ordinal > 0");
                    table.CheckConstraint("sar_claims_status_ck", "status IN ('proposed', 'accepted', 'rejected')");
                    table.CheckConstraint("sar_claims_topics_ck", "lms_topics <@ ARRAY['plo_catalog', 'clo_plo_matrix', 'course_list', 'assessment_scheme', 'outcome_snapshot', 'gpa_summary']::text[]");
                    table.ForeignKey(
                        name: "sar_claims_sar_id_fkey",
                        column: x => x.sar_id,
                        principalSchema: "accreditation",
                        principalTable: "sar_documents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "sar_claims_section_id_fkey",
                        column: x => x.section_id,
                        principalSchema: "accreditation",
                        principalTable: "sar_sections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "evidences",
                schema: "accreditation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    accreditation_id = table.Column<long>(type: "bigint", nullable: false),
                    code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    summary = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    document_id = table.Column<Guid>(type: "uuid", nullable: true),
                    lms_source = table.Column<string>(type: "text", nullable: true),
                    source_ref = table.Column<string>(type: "jsonb", nullable: true),
                    payload = table.Column<string>(type: "jsonb", nullable: true),
                    sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true),
                    captured_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    origin_claim_id = table.Column<long>(type: "bigint", nullable: true),
                    excerpt_text = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                    locator = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    superseded_by_id = table.Column<long>(type: "bigint", nullable: true),
                    created_by = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("evidences_pkey", x => x.id);
                    table.CheckConstraint("evidences_document_ck", "kind <> 'document' OR (document_id IS NOT NULL AND lms_source IS NULL AND payload IS NULL AND excerpt_text IS NULL AND origin_claim_id IS NULL)");
                    table.CheckConstraint("evidences_excerpt_ck", "kind <> 'sar_excerpt' OR (excerpt_text IS NOT NULL AND document_id IS NULL AND lms_source IS NULL AND payload IS NULL)");
                    table.CheckConstraint("evidences_kind_ck", "kind IN ('lms_data', 'document', 'sar_excerpt')");
                    table.CheckConstraint("evidences_lms_ck", "kind <> 'lms_data' OR (lms_source IS NOT NULL AND payload IS NOT NULL AND sha256 IS NOT NULL AND captured_at IS NOT NULL AND document_id IS NULL AND excerpt_text IS NULL AND origin_claim_id IS NULL)");
                    table.CheckConstraint("evidences_lms_source_ck", "lms_source IS NULL OR lms_source IN ('plo_catalog', 'clo_plo_matrix', 'course_list', 'assessment_scheme', 'outcome_snapshot', 'gpa_summary')");
                    table.CheckConstraint("evidences_status_ck", "status IN ('temporary', 'active', 'superseded', 'disabled')");
                    table.CheckConstraint("evidences_superseded_ck", "superseded_by_id IS NULL OR (status = 'superseded' AND superseded_by_id <> id)");
                    table.CheckConstraint("evidences_temporary_ck", "status <> 'temporary' OR kind = 'sar_excerpt'");
                    table.ForeignKey(
                        name: "evidences_accreditation_id_fkey",
                        column: x => x.accreditation_id,
                        principalSchema: "accreditation",
                        principalTable: "program_accreditations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "evidences_document_id_fkey",
                        column: x => x.document_id,
                        principalSchema: "accreditation",
                        principalTable: "source_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "evidences_origin_claim_id_fkey",
                        column: x => x.origin_claim_id,
                        principalSchema: "accreditation",
                        principalTable: "sar_claims",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "evidences_superseded_by_id_fkey",
                        column: x => x.superseded_by_id,
                        principalSchema: "accreditation",
                        principalTable: "evidences",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "requirement_claim_links",
                schema: "accreditation",
                columns: table => new
                {
                    requirement_id = table.Column<long>(type: "bigint", nullable: false),
                    claim_id = table.Column<long>(type: "bigint", nullable: false),
                    source = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("requirement_claim_links_pkey", x => new { x.requirement_id, x.claim_id });
                    table.CheckConstraint("requirement_claim_links_source_ck", "source IN ('section', 'llm', 'manual')");
                    table.ForeignKey(
                        name: "requirement_claim_links_claim_id_fkey",
                        column: x => x.claim_id,
                        principalSchema: "accreditation",
                        principalTable: "sar_claims",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "requirement_claim_links_requirement_id_fkey",
                        column: x => x.requirement_id,
                        principalSchema: "accreditation",
                        principalTable: "aun_requirements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "claim_evidence_links",
                schema: "accreditation",
                columns: table => new
                {
                    claim_id = table.Column<long>(type: "bigint", nullable: false),
                    evidence_id = table.Column<long>(type: "bigint", nullable: false),
                    relation = table.Column<string>(type: "text", nullable: false),
                    source = table.Column<string>(type: "text", nullable: false),
                    confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    confirmed_by = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("claim_evidence_links_pkey", x => new { x.claim_id, x.evidence_id });
                    table.CheckConstraint("claim_evidence_links_confirmed_ck", "confirmed = (confirmed_by IS NOT NULL)");
                    table.CheckConstraint("claim_evidence_links_relation_ck", "relation IN ('cited', 'matched', 'excerpt')");
                    table.CheckConstraint("claim_evidence_links_source_ck", "source IN ('rule', 'llm', 'manual')");
                    table.ForeignKey(
                        name: "claim_evidence_links_claim_id_fkey",
                        column: x => x.claim_id,
                        principalSchema: "accreditation",
                        principalTable: "sar_claims",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "claim_evidence_links_evidence_id_fkey",
                        column: x => x.evidence_id,
                        principalSchema: "accreditation",
                        principalTable: "evidences",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "evidence_course_links",
                schema: "accreditation",
                columns: table => new
                {
                    evidence_id = table.Column<long>(type: "bigint", nullable: false),
                    program_course_id = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("evidence_course_links_pkey", x => new { x.evidence_id, x.program_course_id });
                    table.ForeignKey(
                        name: "evidence_course_links_evidence_id_fkey",
                        column: x => x.evidence_id,
                        principalSchema: "accreditation",
                        principalTable: "evidences",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "requirement_evidence_links",
                schema: "accreditation",
                columns: table => new
                {
                    requirement_id = table.Column<long>(type: "bigint", nullable: false),
                    evidence_id = table.Column<long>(type: "bigint", nullable: false),
                    source = table.Column<string>(type: "text", nullable: false),
                    confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    confirmed_by = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("requirement_evidence_links_pkey", x => new { x.requirement_id, x.evidence_id });
                    table.CheckConstraint("requirement_evidence_links_confirmed_ck", "confirmed = (confirmed_by IS NOT NULL)");
                    table.CheckConstraint("requirement_evidence_links_source_ck", "source IN ('expectation', 'lms_rule', 'llm', 'manual')");
                    table.ForeignKey(
                        name: "requirement_evidence_links_evidence_id_fkey",
                        column: x => x.evidence_id,
                        principalSchema: "accreditation",
                        principalTable: "evidences",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "requirement_evidence_links_requirement_id_fkey",
                        column: x => x.requirement_id,
                        principalSchema: "accreditation",
                        principalTable: "aun_requirements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "aun_evidence_expectations_order_uq",
                schema: "accreditation",
                table: "aun_evidence_expectations",
                columns: new[] { "criterion_id", "display_order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "aun_evidence_expectations_title_uq",
                schema: "accreditation",
                table: "aun_evidence_expectations",
                columns: new[] { "criterion_id", "title" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "claim_evidence_links_evidence_ix",
                schema: "accreditation",
                table: "claim_evidence_links",
                column: "evidence_id");

            migrationBuilder.CreateIndex(
                name: "IX_claim_evidence_links_school_id",
                schema: "accreditation",
                table: "claim_evidence_links",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "evidence_course_links_course_ix",
                schema: "accreditation",
                table: "evidence_course_links",
                column: "program_course_id");

            migrationBuilder.CreateIndex(
                name: "IX_evidence_course_links_school_id",
                schema: "accreditation",
                table: "evidence_course_links",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "evidences_code_uq",
                schema: "accreditation",
                table: "evidences",
                columns: new[] { "accreditation_id", "code" },
                unique: true,
                filter: "code IS NOT NULL AND status IN ('temporary', 'active')");

            migrationBuilder.CreateIndex(
                name: "evidences_document_ix",
                schema: "accreditation",
                table: "evidences",
                column: "document_id");

            migrationBuilder.CreateIndex(
                name: "evidences_origin_claim_ix",
                schema: "accreditation",
                table: "evidences",
                column: "origin_claim_id");

            migrationBuilder.CreateIndex(
                name: "evidences_round_ix",
                schema: "accreditation",
                table: "evidences",
                columns: new[] { "accreditation_id", "kind", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_evidences_school_id",
                schema: "accreditation",
                table: "evidences",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "IX_evidences_superseded_by_id",
                schema: "accreditation",
                table: "evidences",
                column: "superseded_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_requirement_claim_links_school_id",
                schema: "accreditation",
                table: "requirement_claim_links",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "requirement_claim_links_claim_ix",
                schema: "accreditation",
                table: "requirement_claim_links",
                column: "claim_id");

            migrationBuilder.CreateIndex(
                name: "IX_requirement_evidence_links_school_id",
                schema: "accreditation",
                table: "requirement_evidence_links",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "requirement_evidence_links_evidence_ix",
                schema: "accreditation",
                table: "requirement_evidence_links",
                column: "evidence_id");

            migrationBuilder.CreateIndex(
                name: "IX_sar_claims_school_id",
                schema: "accreditation",
                table: "sar_claims",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "sar_claims_ordinal_uq",
                schema: "accreditation",
                table: "sar_claims",
                columns: new[] { "section_id", "ordinal" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "sar_claims_status_ix",
                schema: "accreditation",
                table: "sar_claims",
                columns: new[] { "sar_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_sar_documents_document_id",
                schema: "accreditation",
                table: "sar_documents",
                column: "document_id");

            migrationBuilder.CreateIndex(
                name: "IX_sar_documents_school_id",
                schema: "accreditation",
                table: "sar_documents",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "sar_documents_document_uq",
                schema: "accreditation",
                table: "sar_documents",
                columns: new[] { "accreditation_id", "document_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "sar_documents_queue_ix",
                schema: "accreditation",
                table: "sar_documents",
                columns: new[] { "status", "lease_until" });

            migrationBuilder.CreateIndex(
                name: "IX_sar_sections_school_id",
                schema: "accreditation",
                table: "sar_sections",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "sar_sections_criterion_ix",
                schema: "accreditation",
                table: "sar_sections",
                column: "criterion_id");

            migrationBuilder.CreateIndex(
                name: "sar_sections_ordinal_uq",
                schema: "accreditation",
                table: "sar_sections",
                columns: new[] { "sar_id", "ordinal" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "sar_sections_requirement_ix",
                schema: "accreditation",
                table: "sar_sections",
                column: "requirement_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "aun_evidence_expectations",
                schema: "accreditation");

            migrationBuilder.DropTable(
                name: "claim_evidence_links",
                schema: "accreditation");

            migrationBuilder.DropTable(
                name: "evidence_course_links",
                schema: "accreditation");

            migrationBuilder.DropTable(
                name: "requirement_claim_links",
                schema: "accreditation");

            migrationBuilder.DropTable(
                name: "requirement_evidence_links",
                schema: "accreditation");

            migrationBuilder.DropTable(
                name: "evidences",
                schema: "accreditation");

            migrationBuilder.DropTable(
                name: "sar_claims",
                schema: "accreditation");

            migrationBuilder.DropTable(
                name: "sar_sections",
                schema: "accreditation");

            migrationBuilder.DropTable(
                name: "sar_documents",
                schema: "accreditation");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ObeAunQa.Modules.Accreditation.infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SarOutline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "sar_documents_status_ck",
                schema: "accreditation",
                table: "sar_documents");

            // Claims now come per requirement on request, so a SAR whose claims were all extracted is simply cut ("sectioned").
            migrationBuilder.Sql("UPDATE accreditation.sar_documents SET status = 'sectioned' WHERE status = 'extracted';");

            migrationBuilder.AddColumn<string>(
                name: "claims_error",
                schema: "accreditation",
                table: "sar_sections",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "claims_status",
                schema: "accreditation",
                table: "sar_sections",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "table_count",
                schema: "accreditation",
                table: "sar_sections",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "outline_source",
                schema: "accreditation",
                table: "sar_documents",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "sar_blocks",
                schema: "accreditation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    section_id = table.Column<long>(type: "bigint", nullable: false),
                    ordinal = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    text = table.Column<string>(type: "text", nullable: true),
                    rows = table.Column<string>(type: "jsonb", nullable: true),
                    image = table.Column<byte[]>(type: "bytea", nullable: true),
                    content_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    label = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    locator = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("sar_blocks_pkey", x => x.id);
                    table.CheckConstraint("sar_blocks_kind_ck", "(kind = 'text' AND text IS NOT NULL AND rows IS NULL AND image IS NULL) OR (kind = 'table' AND rows IS NOT NULL AND label IS NOT NULL AND (image IS NULL) = (content_type IS NULL)) OR (kind = 'image' AND image IS NOT NULL AND content_type IS NOT NULL AND rows IS NULL AND label IS NOT NULL)");
                    table.CheckConstraint("sar_blocks_ordinal_ck", "ordinal > 0");
                    table.ForeignKey(
                        name: "sar_blocks_section_id_fkey",
                        column: x => x.section_id,
                        principalSchema: "accreditation",
                        principalTable: "sar_sections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "sar_outline_nodes",
                schema: "accreditation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    sar_id = table.Column<long>(type: "bigint", nullable: false),
                    ordinal = table.Column<int>(type: "integer", nullable: false),
                    level = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    locator = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    page = table.Column<int>(type: "integer", nullable: false),
                    top = table.Column<double>(type: "double precision", nullable: true),
                    suggested_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    suggested_criterion_id = table.Column<long>(type: "bigint", nullable: true),
                    suggested_requirement_id = table.Column<long>(type: "bigint", nullable: true),
                    confidence = table.Column<double>(type: "double precision", nullable: false),
                    suggestion_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    criterion_id = table.Column<long>(type: "bigint", nullable: true),
                    requirement_id = table.Column<long>(type: "bigint", nullable: true),
                    reviewed_by = table.Column<long>(type: "bigint", nullable: true),
                    reviewed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("sar_outline_nodes_pkey", x => x.id);
                    table.CheckConstraint("sar_outline_nodes_confidence_ck", "confidence BETWEEN 0 AND 1");
                    table.CheckConstraint("sar_outline_nodes_kind_ck", "kind IS NULL OR kind IN ('requirement', 'criterion', 'merge', 'none')");
                    table.CheckConstraint("sar_outline_nodes_place_ck", "(kind IS NULL AND criterion_id IS NULL AND requirement_id IS NULL) OR (kind = 'requirement' AND criterion_id IS NOT NULL AND requirement_id IS NOT NULL) OR (kind = 'criterion' AND criterion_id IS NOT NULL AND requirement_id IS NULL) OR (kind IN ('merge', 'none') AND criterion_id IS NULL AND requirement_id IS NULL)");
                    table.CheckConstraint("sar_outline_nodes_position_ck", "ordinal > 0 AND level BETWEEN 1 AND 9 AND page >= 0 AND (top IS NULL OR top >= 0)");
                    table.CheckConstraint("sar_outline_nodes_review_ck", "(kind IS NULL) = (reviewed_at IS NULL)");
                    table.CheckConstraint("sar_outline_nodes_suggested_kind_ck", "suggested_kind IN ('requirement', 'criterion', 'merge', 'none')");
                    table.CheckConstraint("sar_outline_nodes_suggested_place_ck", "(suggested_kind IS NULL AND suggested_criterion_id IS NULL AND suggested_requirement_id IS NULL) OR (suggested_kind = 'requirement' AND suggested_criterion_id IS NOT NULL AND suggested_requirement_id IS NOT NULL) OR (suggested_kind = 'criterion' AND suggested_criterion_id IS NOT NULL AND suggested_requirement_id IS NULL) OR (suggested_kind IN ('merge', 'none') AND suggested_criterion_id IS NULL AND suggested_requirement_id IS NULL)");
                    table.ForeignKey(
                        name: "sar_outline_nodes_criterion_id_fkey",
                        column: x => x.criterion_id,
                        principalSchema: "accreditation",
                        principalTable: "aun_criteria",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "sar_outline_nodes_requirement_id_fkey",
                        column: x => x.requirement_id,
                        principalSchema: "accreditation",
                        principalTable: "aun_requirements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "sar_outline_nodes_sar_id_fkey",
                        column: x => x.sar_id,
                        principalSchema: "accreditation",
                        principalTable: "sar_documents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "sar_outline_nodes_suggested_criterion_id_fkey",
                        column: x => x.suggested_criterion_id,
                        principalSchema: "accreditation",
                        principalTable: "aun_criteria",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "sar_outline_nodes_suggested_requirement_id_fkey",
                        column: x => x.suggested_requirement_id,
                        principalSchema: "accreditation",
                        principalTable: "aun_requirements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "sar_sections_claims_status_ck",
                schema: "accreditation",
                table: "sar_sections",
                sql: "claims_status IS NULL OR claims_status IN ('queued', 'running', 'done', 'failed')");

            migrationBuilder.AddCheckConstraint(
                name: "sar_sections_table_count_ck",
                schema: "accreditation",
                table: "sar_sections",
                sql: "table_count >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "sar_documents_outline_source_ck",
                schema: "accreditation",
                table: "sar_documents",
                sql: "outline_source IS NULL OR outline_source IN ('bookmark', 'heading', 'detected')");

            migrationBuilder.AddCheckConstraint(
                name: "sar_documents_status_ck",
                schema: "accreditation",
                table: "sar_documents",
                sql: "status IN ('uploaded', 'outlined', 'cutting', 'sectioned', 'extracting', 'failed')");

            migrationBuilder.CreateIndex(
                name: "IX_sar_blocks_school_id",
                schema: "accreditation",
                table: "sar_blocks",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "sar_blocks_ordinal_uq",
                schema: "accreditation",
                table: "sar_blocks",
                columns: new[] { "section_id", "ordinal" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_sar_outline_nodes_criterion_id",
                schema: "accreditation",
                table: "sar_outline_nodes",
                column: "criterion_id");

            migrationBuilder.CreateIndex(
                name: "IX_sar_outline_nodes_requirement_id",
                schema: "accreditation",
                table: "sar_outline_nodes",
                column: "requirement_id");

            migrationBuilder.CreateIndex(
                name: "IX_sar_outline_nodes_school_id",
                schema: "accreditation",
                table: "sar_outline_nodes",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "IX_sar_outline_nodes_suggested_criterion_id",
                schema: "accreditation",
                table: "sar_outline_nodes",
                column: "suggested_criterion_id");

            migrationBuilder.CreateIndex(
                name: "IX_sar_outline_nodes_suggested_requirement_id",
                schema: "accreditation",
                table: "sar_outline_nodes",
                column: "suggested_requirement_id");

            migrationBuilder.CreateIndex(
                name: "sar_outline_nodes_ordinal_uq",
                schema: "accreditation",
                table: "sar_outline_nodes",
                columns: new[] { "sar_id", "ordinal" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sar_blocks",
                schema: "accreditation");

            migrationBuilder.DropTable(
                name: "sar_outline_nodes",
                schema: "accreditation");

            migrationBuilder.DropCheckConstraint(
                name: "sar_sections_claims_status_ck",
                schema: "accreditation",
                table: "sar_sections");

            migrationBuilder.DropCheckConstraint(
                name: "sar_sections_table_count_ck",
                schema: "accreditation",
                table: "sar_sections");

            migrationBuilder.DropCheckConstraint(
                name: "sar_documents_outline_source_ck",
                schema: "accreditation",
                table: "sar_documents");

            migrationBuilder.DropCheckConstraint(
                name: "sar_documents_status_ck",
                schema: "accreditation",
                table: "sar_documents");

            migrationBuilder.DropColumn(
                name: "claims_error",
                schema: "accreditation",
                table: "sar_sections");

            migrationBuilder.DropColumn(
                name: "claims_status",
                schema: "accreditation",
                table: "sar_sections");

            migrationBuilder.DropColumn(
                name: "table_count",
                schema: "accreditation",
                table: "sar_sections");

            migrationBuilder.DropColumn(
                name: "outline_source",
                schema: "accreditation",
                table: "sar_documents");

            // The older pipeline has no mapping step: a SAR in the middle of it has to be uploaded again.
            migrationBuilder.Sql("UPDATE accreditation.sar_documents SET status = 'failed', lease = NULL, lease_until = NULL, "
                + "error = 'Phiên bản cũ không hỗ trợ bước ghép mục lục. Hãy tải SAR lên lại.' WHERE status IN ('outlined', 'cutting');");

            migrationBuilder.AddCheckConstraint(
                name: "sar_documents_status_ck",
                schema: "accreditation",
                table: "sar_documents",
                sql: "status IN ('uploaded', 'sectioned', 'extracting', 'extracted', 'failed')");
        }
    }
}

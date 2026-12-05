using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ObeAunQa.Modules.Accreditation.infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SharedAunFramework : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // AUN-QA becomes one system-wide catalogue. Refuse to merge per-school copies silently.
            migrationBuilder.Sql("""
DO $shared$
DECLARE duplicates text;
BEGIN
  SELECT string_agg(code || ' ' || version || ' (' || copies || ' bản)', ', ') INTO duplicates
  FROM (SELECT code, version, count(*) copies FROM accreditation.aun_frameworks GROUP BY code, version HAVING count(*) > 1) d;
  IF duplicates IS NOT NULL THEN
    RAISE EXCEPTION 'SharedAunFramework: các trường có bộ AUN-QA trùng mã/phiên bản: %. Hãy gộp hoặc đổi phiên bản thủ công trước khi nâng cấp.', duplicates;
  END IF;
END $shared$;
""");

            migrationBuilder.DropIndex(
                name: "IX_aun_requirements_school_id",
                schema: "accreditation",
                table: "aun_requirements");

            migrationBuilder.DropIndex(
                name: "IX_aun_requirement_translations_school_id",
                schema: "accreditation",
                table: "aun_requirement_translations");

            migrationBuilder.DropIndex(
                name: "aun_frameworks_code_version_uq",
                schema: "accreditation",
                table: "aun_frameworks");

            migrationBuilder.DropIndex(
                name: "IX_aun_frameworks_school_id",
                schema: "accreditation",
                table: "aun_frameworks");

            migrationBuilder.DropIndex(
                name: "IX_aun_criterion_translations_school_id",
                schema: "accreditation",
                table: "aun_criterion_translations");

            migrationBuilder.DropIndex(
                name: "IX_aun_criteria_school_id",
                schema: "accreditation",
                table: "aun_criteria");

            migrationBuilder.DropColumn(
                name: "school_id",
                schema: "accreditation",
                table: "aun_requirements");

            migrationBuilder.DropColumn(
                name: "school_id",
                schema: "accreditation",
                table: "aun_requirement_translations");

            migrationBuilder.DropColumn(
                name: "school_id",
                schema: "accreditation",
                table: "aun_frameworks");

            migrationBuilder.DropColumn(
                name: "school_id",
                schema: "accreditation",
                table: "aun_criterion_translations");

            migrationBuilder.DropColumn(
                name: "school_id",
                schema: "accreditation",
                table: "aun_criteria");

            migrationBuilder.CreateIndex(
                name: "aun_frameworks_code_version_uq",
                schema: "accreditation",
                table: "aun_frameworks",
                columns: new[] { "code", "version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "aun_frameworks_code_version_uq",
                schema: "accreditation",
                table: "aun_frameworks");

            migrationBuilder.AddColumn<long>(
                name: "school_id",
                schema: "accreditation",
                table: "aun_requirements",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "school_id",
                schema: "accreditation",
                table: "aun_requirement_translations",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "school_id",
                schema: "accreditation",
                table: "aun_frameworks",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "school_id",
                schema: "accreditation",
                table: "aun_criterion_translations",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "school_id",
                schema: "accreditation",
                table: "aun_criteria",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_aun_requirements_school_id",
                schema: "accreditation",
                table: "aun_requirements",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "IX_aun_requirement_translations_school_id",
                schema: "accreditation",
                table: "aun_requirement_translations",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "aun_frameworks_code_version_uq",
                schema: "accreditation",
                table: "aun_frameworks",
                columns: new[] { "school_id", "code", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_aun_frameworks_school_id",
                schema: "accreditation",
                table: "aun_frameworks",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "IX_aun_criterion_translations_school_id",
                schema: "accreditation",
                table: "aun_criterion_translations",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "IX_aun_criteria_school_id",
                schema: "accreditation",
                table: "aun_criteria",
                column: "school_id");
        }
    }
}

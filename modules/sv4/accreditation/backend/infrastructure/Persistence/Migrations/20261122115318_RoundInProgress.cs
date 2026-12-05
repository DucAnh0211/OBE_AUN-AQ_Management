using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ObeAunQa.Modules.Accreditation.infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RoundInProgress : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "program_accreditations_status_check",
                schema: "accreditation",
                table: "program_accreditations");

            migrationBuilder.AddCheckConstraint(
                name: "program_accreditations_in_progress_check",
                schema: "accreditation",
                table: "program_accreditations",
                sql: "status <> 'in_progress' OR (valid_until IS NULL AND verdict_rating IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "program_accreditations_status_check",
                schema: "accreditation",
                table: "program_accreditations",
                sql: "status IN ('in_progress', 'self_assessed', 'accredited', 'not_met')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "program_accreditations_in_progress_check",
                schema: "accreditation",
                table: "program_accreditations");

            migrationBuilder.DropCheckConstraint(
                name: "program_accreditations_status_check",
                schema: "accreditation",
                table: "program_accreditations");

            // The older schema has no "in progress" round; the nearest value it accepts is a self-assessment.
            migrationBuilder.Sql("UPDATE accreditation.program_accreditations SET status = 'self_assessed' WHERE status = 'in_progress';");

            migrationBuilder.AddCheckConstraint(
                name: "program_accreditations_status_check",
                schema: "accreditation",
                table: "program_accreditations",
                sql: "status IN ('self_assessed', 'accredited', 'not_met')");
        }
    }
}

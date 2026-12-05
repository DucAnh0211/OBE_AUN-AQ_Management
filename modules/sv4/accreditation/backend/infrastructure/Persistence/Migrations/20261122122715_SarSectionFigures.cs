using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ObeAunQa.Modules.Accreditation.infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SarSectionFigures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "figure_count",
                schema: "accreditation",
                table: "sar_sections",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "sar_sections_figure_count_ck",
                schema: "accreditation",
                table: "sar_sections",
                sql: "figure_count >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "sar_sections_figure_count_ck",
                schema: "accreditation",
                table: "sar_sections");

            migrationBuilder.DropColumn(
                name: "figure_count",
                schema: "accreditation",
                table: "sar_sections");
        }
    }
}

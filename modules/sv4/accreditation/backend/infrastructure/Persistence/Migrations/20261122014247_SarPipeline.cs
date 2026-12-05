using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ObeAunQa.Modules.Accreditation.infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SarPipeline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "warning",
                schema: "accreditation",
                table: "sar_documents",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "quote",
                schema: "accreditation",
                table: "sar_claims",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "warning",
                schema: "accreditation",
                table: "sar_documents");

            migrationBuilder.DropColumn(
                name: "quote",
                schema: "accreditation",
                table: "sar_claims");
        }
    }
}

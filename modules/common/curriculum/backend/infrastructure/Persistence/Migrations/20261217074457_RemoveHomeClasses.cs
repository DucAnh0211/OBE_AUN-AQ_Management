using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ObeAunQa.Modules.Curriculum.infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveHomeClasses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_academic_students_home_classes_HomeClassId",
                schema: "curriculum",
                table: "academic_students");

            migrationBuilder.DropForeignKey(
                name: "FK_course_offerings_home_classes_TargetHomeClassId",
                schema: "curriculum",
                table: "course_offerings");

            migrationBuilder.DropTable(
                name: "home_classes",
                schema: "curriculum");

            migrationBuilder.DropIndex(
                name: "IX_course_offerings_TargetHomeClassId",
                schema: "curriculum",
                table: "course_offerings");

            migrationBuilder.DropIndex(
                name: "IX_academic_students_HomeClassId",
                schema: "curriculum",
                table: "academic_students");

            migrationBuilder.DropColumn(
                name: "TargetHomeClassId",
                schema: "curriculum",
                table: "course_offerings");

            migrationBuilder.DropColumn(
                name: "HomeClassId",
                schema: "curriculum",
                table: "academic_students");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "TargetHomeClassId",
                schema: "curriculum",
                table: "course_offerings",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "HomeClassId",
                schema: "curriculum",
                table: "academic_students",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "home_classes",
                schema: "curriculum",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AdvisorUserId = table.Column<long>(type: "bigint", nullable: true),
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    CohortCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ProgramVersionId = table.Column<long>(type: "bigint", nullable: false),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_home_classes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_home_classes_program_versions_ProgramVersionId",
                        column: x => x.ProgramVersionId,
                        principalSchema: "curriculum",
                        principalTable: "program_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_course_offerings_TargetHomeClassId",
                schema: "curriculum",
                table: "course_offerings",
                column: "TargetHomeClassId");

            migrationBuilder.CreateIndex(
                name: "IX_academic_students_HomeClassId",
                schema: "curriculum",
                table: "academic_students",
                column: "HomeClassId");

            migrationBuilder.CreateIndex(
                name: "IX_home_classes_AdvisorUserId",
                schema: "curriculum",
                table: "home_classes",
                column: "AdvisorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_home_classes_ProgramVersionId_Code",
                schema: "curriculum",
                table: "home_classes",
                columns: new[] { "ProgramVersionId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_home_classes_school_id",
                schema: "curriculum",
                table: "home_classes",
                column: "school_id");

            migrationBuilder.AddForeignKey(
                name: "FK_academic_students_home_classes_HomeClassId",
                schema: "curriculum",
                table: "academic_students",
                column: "HomeClassId",
                principalSchema: "curriculum",
                principalTable: "home_classes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_course_offerings_home_classes_TargetHomeClassId",
                schema: "curriculum",
                table: "course_offerings",
                column: "TargetHomeClassId",
                principalSchema: "curriculum",
                principalTable: "home_classes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}

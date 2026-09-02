using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TimetableGenerator.Data.Migrations;

public partial class AddProgramSemesterSubjects : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ProgramSemesterSubjects",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                BranchId = table.Column<Guid>(type: "TEXT", nullable: false),
                SemesterId = table.Column<Guid>(type: "TEXT", nullable: false),
                SubjectId = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ProgramSemesterSubjects", x => x.Id);
                table.ForeignKey("FK_ProgramSemesterSubjects_Branches_BranchId", x => x.BranchId, "Branches", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_ProgramSemesterSubjects_Semesters_SemesterId", x => x.SemesterId, "Semesters", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_ProgramSemesterSubjects_Subjects_SubjectId", x => x.SubjectId, "Subjects", "Id", onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex(name: "IX_ProgramSemesterSubjects_BranchId_SemesterId_SubjectId", table: "ProgramSemesterSubjects", columns: ["BranchId", "SemesterId", "SubjectId"], unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(name: "ProgramSemesterSubjects");
}

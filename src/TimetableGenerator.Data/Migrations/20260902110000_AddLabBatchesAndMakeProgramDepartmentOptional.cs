using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TimetableGenerator.Data.Migrations;

/// <summary>Introduces practical batches without changing the existing Branch table name.</summary>
public partial class AddLabBatchesAndMakeProgramDepartmentOptional : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<Guid>(
            name: "DepartmentId",
            table: "Branches",
            type: "TEXT",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "TEXT");

        migrationBuilder.CreateTable(
            name: "LabBatch",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                SectionId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                Capacity = table.Column<int>(type: "INTEGER", nullable: false),
                IsActive = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LabBatch", x => x.Id);
                table.CheckConstraint("CK_LabBatch_Capacity", "Capacity > 0");
                table.ForeignKey(
                    name: "FK_LabBatch_Section_SectionId",
                    column: x => x.SectionId,
                    principalTable: "Sections",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_LabBatch_SectionId_Name",
            table: "LabBatch",
            columns: ["SectionId", "Name"],
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "LabBatch");
        migrationBuilder.AlterColumn<Guid>(
            name: "DepartmentId",
            table: "Branches",
            type: "TEXT",
            nullable: false,
            oldClrType: typeof(Guid),
            oldType: "TEXT",
            oldNullable: true);
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TimetableGenerator.Data.Migrations;

public partial class AddSubjectActiveStatus : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsActive",
            table: "Subject",
            type: "INTEGER",
            nullable: false,
            defaultValue: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "IsActive", table: "Subject");
}

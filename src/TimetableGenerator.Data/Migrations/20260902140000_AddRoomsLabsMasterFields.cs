using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TimetableGenerator.Data.Migrations;

public partial class AddRoomsLabsMasterFields : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "SpaceType",
            table: "Room",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<Guid>(
            name: "PreferredDepartmentId",
            table: "Room",
            type: "TEXT",
            nullable: true);

        migrationBuilder.Sql("UPDATE \"Room\" SET \"SpaceType\" = CASE WHEN \"IsLab\" = 1 THEN 1 ELSE 0 END;");
        migrationBuilder.CreateIndex(name: "IX_Room_PreferredDepartmentId", table: "Room", column: "PreferredDepartmentId");
        migrationBuilder.AddForeignKey(
            name: "FK_Room_Department_PreferredDepartmentId",
            table: "Room",
            column: "PreferredDepartmentId",
            principalTable: "Departments",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(name: "FK_Room_Department_PreferredDepartmentId", table: "Room");
        migrationBuilder.DropIndex(name: "IX_Room_PreferredDepartmentId", table: "Room");
        migrationBuilder.DropColumn(name: "PreferredDepartmentId", table: "Room");
        migrationBuilder.DropColumn(name: "SpaceType", table: "Room");
    }
}

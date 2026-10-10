using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TimetableGenerator.Data.Migrations;

public partial class AllowRoomNumbersAcrossSpaceTypes : Migration
{
    private static readonly string[] RoomIdentityColumns = ["Name", "SpaceType"];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "IX_Room_Name", table: "Room");
        migrationBuilder.CreateIndex(
            name: "IX_Room_Name_SpaceType",
            table: "Room",
            columns: RoomIdentityColumns,
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "IX_Room_Name_SpaceType", table: "Room");
        migrationBuilder.CreateIndex(name: "IX_Room_Name", table: "Room", column: "Name", unique: true);
    }
}

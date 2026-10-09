using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TimetableGenerator.Data.Migrations;

public partial class AddRoomAllocationPreferences : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DepartmentLabZonePreference",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                DepartmentId = table.Column<Guid>(type: "TEXT", nullable: false),
                ZonePrefix = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DepartmentLabZonePreference", x => x.Id);
                table.ForeignKey(
                    name: "FK_DepartmentLabZonePreference_Department_DepartmentId",
                    column: x => x.DepartmentId,
                    principalTable: "Departments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "SectionLectureRoomPreference",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                DepartmentId = table.Column<Guid>(type: "TEXT", nullable: false),
                SemesterId = table.Column<Guid>(type: "TEXT", nullable: false),
                SectionId = table.Column<Guid>(type: "TEXT", nullable: false),
                RoomId = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SectionLectureRoomPreference", x => x.Id);
                table.ForeignKey(
                    name: "FK_SectionLectureRoomPreference_Department_DepartmentId",
                    column: x => x.DepartmentId,
                    principalTable: "Departments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_SectionLectureRoomPreference_Room_RoomId",
                    column: x => x.RoomId,
                    principalTable: "Room",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_SectionLectureRoomPreference_Section_SectionId",
                    column: x => x.SectionId,
                    principalTable: "Sections",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_SectionLectureRoomPreference_Semester_SemesterId",
                    column: x => x.SemesterId,
                    principalTable: "Semesters",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(name: "IX_DepartmentLabZonePreference_DepartmentId", table: "DepartmentLabZonePreference", column: "DepartmentId", unique: true);
        migrationBuilder.CreateIndex(name: "IX_SectionLectureRoomPreference_DepartmentId_SemesterId_SectionId", table: "SectionLectureRoomPreference", columns: ["DepartmentId", "SemesterId", "SectionId"], unique: true);
        migrationBuilder.CreateIndex(name: "IX_SectionLectureRoomPreference_RoomId", table: "SectionLectureRoomPreference", column: "RoomId");
        migrationBuilder.CreateIndex(name: "IX_SectionLectureRoomPreference_SectionId", table: "SectionLectureRoomPreference", column: "SectionId");
        migrationBuilder.CreateIndex(name: "IX_SectionLectureRoomPreference_SemesterId", table: "SectionLectureRoomPreference", column: "SemesterId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "DepartmentLabZonePreference");
        migrationBuilder.DropTable(name: "SectionLectureRoomPreference");
    }
}

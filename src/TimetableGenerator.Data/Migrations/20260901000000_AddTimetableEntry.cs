using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TimetableGenerator.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTimetableEntry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TimetableEntry",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CourseOfferingId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RoomId = table.Column<Guid>(type: "TEXT", nullable: false),
                    StartTimePeriodId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Duration = table.Column<int>(type: "INTEGER", nullable: false),
                    SessionType = table.Column<int>(type: "INTEGER", nullable: false),
                    IsLocked = table.Column<bool>(type: "INTEGER", nullable: false),
                    Source = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TimetableEntry", x => x.Id);
                    table.CheckConstraint("CK_TimetableEntry_Duration", "Duration > 0");
                    table.ForeignKey(
                        name: "FK_TimetableEntry_CourseOffering_CourseOfferingId",
                        column: x => x.CourseOfferingId,
                        principalTable: "CourseOffering",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TimetableEntry_Room_RoomId",
                        column: x => x.RoomId,
                        principalTable: "Room",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TimetableEntry_TimePeriod_StartTimePeriodId",
                        column: x => x.StartTimePeriodId,
                        principalTable: "TimePeriod",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TimetableEntry_CourseOfferingId_SessionType_StartTimePeriodId",
                table: "TimetableEntry",
                columns: ["CourseOfferingId", "SessionType", "StartTimePeriodId"]);

            migrationBuilder.CreateIndex(
                name: "IX_TimetableEntry_RoomId",
                table: "TimetableEntry",
                column: "RoomId");

            migrationBuilder.CreateIndex(
                name: "IX_TimetableEntry_StartTimePeriodId",
                table: "TimetableEntry",
                column: "StartTimePeriodId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TimetableEntry");
        }
    }
}

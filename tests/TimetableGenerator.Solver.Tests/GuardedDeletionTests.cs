using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.App;
using TimetableGenerator.Data;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class GuardedDeletionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReferencedFacultyAndRoomsOrDatabaseErrorsProduceMessages(bool simulateDatabaseFailure)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"guarded-deletion-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "test.db");
        try
        {
            await ProjectDatabase.InitializeAsync(path);
            await using var db = new AppDbContext(ProjectDatabase.CreateOptions(path));
            var department = new DepartmentEntity { Name = "Computing", Code = "CE" };
            var semester = new SemesterEntity
            {
                Name = "Semester 1", Number = 1, AcademicYear = new AcademicYearEntity { Name = "2026-27", IsActive = true },
                Branch = new BranchEntity { Name = "Computing", Code = "CE", Department = department }
            };
            var section = new SectionEntity { Name = "Division A", Semester = semester };
            var alternate = new FacultyEntity { EmployeeCode = "F2", Name = "Alternate Teacher" };
            var room = new RoomEntity { Name = "101", Building = new BuildingEntity { Name = "Main", Code = "MAIN" } };
            var offering = new CourseOfferingEntity
            {
                AcademicYear = semester.AcademicYear, Section = section, Subject = new SubjectEntity { Code = "S1", Name = "Subject" },
                Faculty = new FacultyEntity { EmployeeCode = "F1", Name = "Primary Teacher" }, SecondFaculty = alternate
            };
            var preference = new SectionLectureRoomPreferenceEntity
            {
                Department = department, Semester = semester, Section = section, Room = room
            };
            db.AddRange(offering, preference);
            await db.SaveChangesAsync();
            var facultyView = new MainWindowViewModel(path);
            var roomsView = new RoomLabsViewModel(path);
            if (simulateDatabaseFailure)
            {
                db.CourseOfferings.Remove(offering);
                db.SectionLectureRoomPreferences.Remove(preference);
                await db.SaveChangesAsync();
                await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER RejectFacultyDelete BEFORE DELETE ON Faculty BEGIN SELECT RAISE(ABORT, 'simulated failure'); END;");
                await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER RejectRoomDelete BEFORE DELETE ON Room BEGIN SELECT RAISE(ABORT, 'simulated failure'); END;");
            }
            facultyView.SelectedFaculty = Assert.Single(facultyView.Faculty, member => member.Id == alternate.Id);
            facultyView.DeleteFacultyCommand.Execute(null);
            roomsView.SelectRoom(room.Id);
            roomsView.DeleteCommand.Execute(null);
            Assert.Contains(simulateDatabaseFailure ? "Could not delete" : "Cannot delete", facultyView.FacultyMessage);
            Assert.Contains(simulateDatabaseFailure ? "Could not delete" : "lecture room preference", roomsView.Message);
            Assert.True(await db.Faculty.AnyAsync(member => member.Id == alternate.Id));
            Assert.True(await db.Rooms.AnyAsync(item => item.Id == room.Id));

            if (simulateDatabaseFailure)
            {
                await db.Database.ExecuteSqlRawAsync("DROP TRIGGER RejectFacultyDelete;");
                await db.Database.ExecuteSqlRawAsync("DROP TRIGGER RejectRoomDelete;");
            }
            else
            {
                db.CourseOfferings.Remove(offering);
                db.SectionLectureRoomPreferences.Remove(preference);
                await db.SaveChangesAsync();
            }
            facultyView.DeleteFacultyCommand.Execute(null);
            roomsView.DeleteCommand.Execute(null);
            Assert.False(await db.Faculty.AnyAsync(member => member.Id == alternate.Id));
            Assert.False(await db.Rooms.AnyAsync(item => item.Id == room.Id));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}

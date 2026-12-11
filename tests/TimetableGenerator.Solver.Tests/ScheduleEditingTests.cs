using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.App;
using TimetableGenerator.Core;
using TimetableGenerator.Data;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class ScheduleEditingTests
{
    [Theory]
    [InlineData(SessionType.Lecture, null, SessionType.Lecture, null, false)]
    [InlineData(SessionType.Lab, "A1", SessionType.Lab, "a1", false)]
    [InlineData(SessionType.Lab, "A1", SessionType.Lab, "A2", true)]
    [InlineData(SessionType.Lab, null, SessionType.Lab, "A2", false)]
    [InlineData(SessionType.Lab, "A1", SessionType.Lecture, null, false)]
    [InlineData(SessionType.Lecture, null, SessionType.Lab, "A2", false)]
    public async Task SaveRejectsOverlappingClassesButAllowsDisjointLabBatches(
        SessionType editedType, string? editedBatch, SessionType otherType, string? otherBatch, bool allowed)
    {
        await VerifyEdit(editedType, editedBatch, otherType, otherBatch, allowed, otherYear: false);
    }

    [Fact]
    public async Task ClassesInAnotherYearDoNotBlockTheEdit()
    {
        await VerifyEdit(SessionType.Lecture, null, SessionType.Lecture, null, allowed: true, otherYear: true);
    }

    private static async Task VerifyEdit(SessionType editedType, string? editedBatch,
        SessionType otherType, string? otherBatch, bool allowed, bool otherYear)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"schedule-edit-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "test.db");
        try
        {
            await ProjectDatabase.InitializeAsync(path);
            await using var db = new AppDbContext(ProjectDatabase.CreateOptions(path));
            var year = new AcademicYearEntity { Name = "2026-27", IsActive = true };
            var earlierYear = otherYear ? new AcademicYearEntity { Name = "2025-26", IsActive = false } : year;
            var section = new SectionEntity
            {
                Name = "Division A", Semester = new SemesterEntity
                {
                    Name = "Semester 1", Number = 1, AcademicYear = year,
                    Branch = new BranchEntity { Name = "Computing", Code = "CE" }
                }
            };
            var firstFaculty = new FacultyEntity { EmployeeCode = "F1", Name = "First Teacher" };
            var secondFaculty = new FacultyEntity { EmployeeCode = "F2", Name = "Second Teacher" };
            var editedOffering = new CourseOfferingEntity
            {
                AcademicYear = year, Section = section, Subject = new SubjectEntity { Code = "EDIT", Name = "Edited Subject" }, Faculty = firstFaculty
            };
            var otherOffering = new CourseOfferingEntity
            {
                AcademicYear = earlierYear, Section = section, Subject = new SubjectEntity { Code = "OTHER", Name = "Other Subject" }, Faculty = secondFaculty
            };
            var building = new BuildingEntity { Name = "Main", Code = "MAIN" };
            var originalRoom = new RoomEntity { Name = "Original", Building = building, IsLab = editedType == SessionType.Lab };
            var destinationRoom = new RoomEntity { Name = "Destination", Building = building, IsLab = editedType == SessionType.Lab };
            var otherRoom = new RoomEntity { Name = "Other Room", Building = building, IsLab = otherType == SessionType.Lab };
            var periods = Enumerable.Range(1, 5).Select(number => new TimePeriodEntity
            {
                Day = "Monday", PeriodNumber = number, StartTime = new TimeOnly(8 + number, 0), EndTime = new TimeOnly(9 + number, 0)
            }).ToArray();
            var edited = new TimetableEntryEntity
            {
                CourseOffering = editedOffering, Room = originalRoom, StartTimePeriod = periods[3],
                SessionType = editedType, Duration = editedType == SessionType.Lab ? 2 : 1,
                BatchNamesJson = editedBatch is null ? null : JsonSerializer.Serialize(new[] { editedBatch }), Source = "Generated"
            };
            var other = new TimetableEntryEntity
            {
                CourseOffering = otherOffering, Room = otherRoom, StartTimePeriod = periods[0], FacultyOverride = secondFaculty,
                SessionType = otherType, Duration = 2,
                BatchNamesJson = otherBatch is null ? null : JsonSerializer.Serialize(new[] { otherBatch }), Source = "Generated"
            };
            db.AddRange(edited, other, destinationRoom);
            db.TimePeriods.AddRange(periods);
            await db.SaveChangesAsync();
            var viewModel = new MainWindowViewModel(path);
            var options = viewModel.GetScheduleEditOptions(edited.Id);
            var destination = Assert.Single(options.TimeOptions, option => option.PeriodId == periods[1].Id);
            Assert.Equal(!allowed, destination.ConflictingSubjects.Count > 0);

            // An edit made after opening the picker must be checked again at save time.
            if (!allowed)
            {
                await db.TimetableEntries.Where(entry => entry.Id == other.Id)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.StartTimePeriodId, periods[3].Id));
                Assert.Empty(Assert.Single(viewModel.GetScheduleEditOptions(edited.Id).TimeOptions,
                    option => option.PeriodId == periods[1].Id).ConflictingSubjects);
                await db.TimetableEntries.Where(entry => entry.Id == other.Id)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.StartTimePeriodId, periods[0].Id));
            }
            var saved = viewModel.SaveTimetableSchedule(edited.Id, periods[1].Id, destinationRoom.Id, out var message);
            Assert.Equal(allowed, saved);
            if (!allowed) Assert.Contains("overlaps", message);
            var persisted = await db.TimetableEntries.AsNoTracking().SingleAsync(entry => entry.Id == edited.Id);
            Assert.Equal(allowed ? periods[1].Id : periods[3].Id, persisted.StartTimePeriodId);
            Assert.Equal(allowed ? destinationRoom.Id : originalRoom.Id, persisted.RoomId);
            Assert.Equal(2, await db.TimetableEntries.CountAsync());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}

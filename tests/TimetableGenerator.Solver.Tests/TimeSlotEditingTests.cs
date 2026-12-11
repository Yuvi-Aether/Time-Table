using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.App;
using TimetableGenerator.Core;
using TimetableGenerator.Data;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class TimeSlotEditingTests : IAsyncLifetime
{
    private static readonly int[] RemainingPeriodNumbers = [1, 2, 3];
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"time-slot-edit-{Guid.NewGuid():N}");
    private string DatabasePath => Path.Combine(_directory, "test.db");
    private Guid _entryId;
    private Guid _sectionId;
    private Guid _subjectId;

    public async Task InitializeAsync()
    {
        await ProjectDatabase.InitializeAsync(DatabasePath);
        await using var db = new AppDbContext(ProjectDatabase.CreateOptions(DatabasePath));
        var year = new AcademicYearEntity { Name = "2026-27", IsActive = false };
        var semester = new SemesterEntity
        {
            Name = "Semester 1", Number = 1, AcademicYear = year,
            Branch = new BranchEntity { Name = "Computing", Code = "CE" }
        };
        var section = new SectionEntity { Name = "Division A", Semester = semester };
        var subject = new SubjectEntity { Name = "Computing Lab", Code = "CS101" };
        var offering = new CourseOfferingEntity
        {
            AcademicYear = year, Section = section, Subject = subject, LabHours = 2,
            Faculty = new FacultyEntity { EmployeeCode = "F1", Name = "Teacher", MaximumWeeklyHours = 20 }
        };
        var periods = Enumerable.Range(1, 4).Select(number => new TimePeriodEntity
        {
            Day = "Monday", PeriodNumber = number, StartTime = new TimeOnly(8 + number, 0),
            EndTime = new TimeOnly(9 + number, 0)
        }).ToArray();
        var entry = new TimetableEntryEntity
        {
            CourseOffering = offering, StartTimePeriod = periods[1], Duration = 2, IsLocked = true,
            SessionType = SessionType.Lab, Source = "Generated",
            Room = new RoomEntity
            {
                Name = "101", IsLab = true, SpaceType = PhysicalSpaceType.Lab, Type = RoomType.ComputerLab,
                Building = new BuildingEntity { Name = "Main", Code = "MAIN" }
            }
        };
        db.TimePeriods.AddRange(periods);
        db.Add(entry);
        await db.SaveChangesAsync();
        _entryId = entry.Id;
        _sectionId = section.Id;
        _subjectId = subject.Id;
    }

    public Task DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task RemovingAnUnusedEarlierPeriodPreservesLockedClassesAndSurvivesReload()
    {
        var viewModel = new MainWindowViewModel(DatabasePath);
        await using var db = new AppDbContext(ProjectDatabase.CreateOptions(DatabasePath));
        var original = await db.TimetableEntries.AsNoTracking().Include(x => x.StartTimePeriod).SingleAsync();
        viewModel.SelectedTimeSlot = viewModel.TimeSlots.Single(x => x.Number == 1);
        viewModel.RemoveTimeSlotCommand.Execute(null);
        viewModel.SaveTimeSlotsCommand.Execute(null);
        Assert.Equal("Time slot configuration saved.", viewModel.TimeSlotMessage);

        var saved = await db.TimetableEntries.AsNoTracking().Include(x => x.StartTimePeriod).SingleAsync();
        Assert.Equal(_entryId, saved.Id);
        Assert.Equal(original.StartTimePeriodId, saved.StartTimePeriodId);
        Assert.Equal(original.StartTimePeriod.StartTime, saved.StartTimePeriod.StartTime);
        Assert.True(saved.IsLocked);
        Assert.False(await db.TimePeriods.AnyAsync(x => x.StartTime == new TimeOnly(9, 0)));
        var reopened = new MainWindowViewModel(DatabasePath);
        Assert.Equal(RemainingPeriodNumbers, reopened.TimeSlots.Select(x => x.Number));
        var session = Assert.Single(reopened.MasterTimetableRows.SelectMany(x => x.Cells)
            .SelectMany(x => x.Sessions), x => !x.IsContinuation);
        Assert.Equal(new TimeOnly(10, 0), session.StartTime);
        Assert.Equal(new TimeOnly(12, 0), session.EndTime);
    }

    [Theory]
    [InlineData("start", "remove")]
    [InlineData("start", "replace")]
    [InlineData("continuation", "remove")]
    [InlineData("continuation", "disable")]
    [InlineData("continuation", "break")]
    [InlineData("availability", "remove")]
    [InlineData("rule", "remove")]
    public async Task ReferencedPeriodsAreProtectedAndFailedSavesAreAtomic(string reference, string edit)
    {
        await using var db = new AppDbContext(ProjectDatabase.CreateOptions(DatabasePath));
        var protectedNumber = reference switch { "start" => 2, "continuation" => 3, _ => 1 };
        var protectedPeriod = await db.TimePeriods.SingleAsync(x => x.PeriodNumber == protectedNumber);
        if (reference == "availability")
            db.Availability.Add(new AvailabilityEntity { ResourceId = _sectionId, TimePeriodId = protectedPeriod.Id, Type = AvailabilityType.Unavailable });
        if (reference == "rule")
            db.TimeSlotRules.Add(new TimeSlotRuleEntity { SectionId = _sectionId, SubjectId = _subjectId, TimePeriodId = protectedPeriod.Id, IsLocked = true });
        await db.SaveChangesAsync();
        var viewModel = new MainWindowViewModel(DatabasePath);
        var protectedRow = viewModel.TimeSlots.Single(x => x.Number == protectedNumber);
        var otherRow = viewModel.TimeSlots.Single(x => x.Number == 4);
        if (edit is "remove" or "replace")
        {
            viewModel.SelectedTimeSlot = protectedRow;
            viewModel.RemoveTimeSlotCommand.Execute(null);
            if (edit == "replace") viewModel.AddTimeSlotCommand.Execute(null);
        }
        else if (edit == "disable") protectedRow.Monday = false;
        else protectedRow.IsBreak = true;
        otherRow.StartTime = new TimeOnly(13, 0);
        otherRow.EndTime = new TimeOnly(14, 0);
        viewModel.SaveTimeSlotsCommand.Execute(null);

        Assert.Contains("Cannot remove", viewModel.TimeSlotMessage);
        var retained = await db.TimePeriods.AsNoTracking().SingleAsync(x => x.Id == protectedPeriod.Id);
        Assert.False(retained.IsBreak);
        Assert.Equal(new TimeOnly(12, 0), (await db.TimePeriods.AsNoTracking().SingleAsync(x => x.PeriodNumber == 4)).StartTime);
        Assert.Equal(_entryId, (await db.TimetableEntries.AsNoTracking().SingleAsync()).Id);
    }

    [Fact]
    public async Task RemovingAndAddingBeforeSavingCreatesANewPeriodWithConsecutiveNumbers()
    {
        var viewModel = new MainWindowViewModel(DatabasePath);
        await using var db = new AppDbContext(ProjectDatabase.CreateOptions(DatabasePath));
        var removed = await db.TimePeriods.AsNoTracking().SingleAsync(x => x.PeriodNumber == 4);
        viewModel.SelectedTimeSlot = viewModel.TimeSlots.Single(x => x.Number == 4);
        viewModel.RemoveTimeSlotCommand.Execute(null);
        viewModel.AddTimeSlotCommand.Execute(null);
        Assert.Equal(4, viewModel.SelectedTimeSlot?.Number);
        viewModel.SaveTimeSlotsCommand.Execute(null);
        Assert.Equal("Time slot configuration saved.", viewModel.TimeSlotMessage);
        Assert.False(await db.TimePeriods.AnyAsync(x => x.Id == removed.Id));
        Assert.NotEqual(removed.Id, (await db.TimePeriods.AsNoTracking().SingleAsync(x => x.PeriodNumber == 4)).Id);
    }

    [Fact]
    public async Task SavingAnotherEditPreservesWeekdaySpecificTimes()
    {
        await using var db = new AppDbContext(ProjectDatabase.CreateOptions(DatabasePath));
        var savedEntry = await db.TimetableEntries.AsNoTracking().SingleAsync();
        var tuesdayPeriods = new[]
        {
            new TimePeriodEntity { Day = "Tuesday", PeriodNumber = 2, StartTime = new TimeOnly(10, 30), EndTime = new TimeOnly(11, 30) },
            new TimePeriodEntity { Day = "Tuesday", PeriodNumber = 3, StartTime = new TimeOnly(11, 30), EndTime = new TimeOnly(12, 30) }
        };
        db.AddRange(tuesdayPeriods);
        db.Add(new TimetableEntryEntity
        {
            CourseOfferingId = savedEntry.CourseOfferingId, RoomId = savedEntry.RoomId,
            StartTimePeriod = tuesdayPeriods[0], Duration = 2, SessionType = SessionType.Lab, IsLocked = true, Source = "Generated"
        });
        await db.SaveChangesAsync();

        var viewModel = new MainWindowViewModel(DatabasePath);
        viewModel.SelectedTimeSlot = viewModel.TimeSlots.Single(x => x.Number == 1);
        viewModel.RemoveTimeSlotCommand.Execute(null);
        viewModel.SaveTimeSlotsCommand.Execute(null);

        Assert.Equal("Time slot configuration saved.", viewModel.TimeSlotMessage);
        var savedTuesday = await db.TimePeriods.AsNoTracking().Where(x => x.Day == "Tuesday").OrderBy(x => x.PeriodNumber).ToListAsync();
        Assert.Equal(tuesdayPeriods.Select(x => x.Id), savedTuesday.Select(x => x.Id));
        Assert.Equal(tuesdayPeriods.Select(x => x.StartTime), savedTuesday.Select(x => x.StartTime));
        Assert.Equal(tuesdayPeriods.Select(x => x.EndTime), savedTuesday.Select(x => x.EndTime));
    }
}

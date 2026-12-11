using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.App;
using TimetableGenerator.Core;
using TimetableGenerator.Data;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class FacultyTimetableWorkbookTests
{
    private static readonly string[] Weekdays = ["Monday", "Tuesday"];
    [Fact]
    public async Task ADisabledEarlierPeriodDoesNotChangeTheExportedClassTime()
    {
        using var stream = new MemoryStream(await CreateWorkbook(differentDailyTimes: false));
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheet(1);
        Assert.Equal("13:20 to 14:20", sheet.Cell("G14").GetString());
        Assert.Contains("CS101", sheet.Cell("I14").GetString());
        Assert.Empty(sheet.Cell("I13").GetString());
        Assert.Equal("subject", sheet.Cell("G19").GetString());
        Assert.Equal(1, sheet.Cell("K24").GetValue<int>());
    }

    [Fact]
    public async Task DifferentWeekdayTimesExpandTheGridAndKeepWorkloadAndPrintAreaComplete()
    {
        using var stream = new MemoryStream(await CreateWorkbook(differentDailyTimes: true));
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheet(1);
        Assert.Equal("14:30 to 15:30", sheet.Cell("G23").GetString());
        Assert.Contains("CS101", sheet.Cell("I23").GetString());
        Assert.Contains("CS101", sheet.Cell("H12").GetString());
        Assert.Contains("CS101", sheet.Cell("H14").GetString());
        Assert.Empty(sheet.Cell("H13").GetString());
        Assert.DoesNotContain(sheet.MergedRanges, range => range.RangeAddress.FirstAddress.ColumnNumber == 8 &&
            range.RangeAddress.FirstAddress.RowNumber == 12 && range.RangeAddress.LastAddress.RowNumber >= 13);
        Assert.Equal("subject", sheet.Cell("G25").GetString());
        Assert.Equal(3, sheet.Cell("K30").GetValue<int>());
        Assert.Contains(sheet.PageSetup.PrintAreas, area => area.RangeAddress.LastAddress.RowNumber == 30);
    }

    private static async Task<byte[]> CreateWorkbook(bool differentDailyTimes)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"faculty-clock-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "test.db");
        try
        {
            await ProjectDatabase.InitializeAsync(path);
            await using var db = new AppDbContext(ProjectDatabase.CreateOptions(path));
            var year = new AcademicYearEntity { Name = "2026-27", IsActive = true };
            var section = new SectionEntity
            {
                Name = "Division A", Semester = new SemesterEntity
                {
                    Name = "Semester 1", Number = 1, AcademicYear = year,
                    Branch = new BranchEntity { Name = "Computing", Code = "CE" }
                }
            };
            var faculty = new FacultyEntity { EmployeeCode = "F1", Name = "Teacher", MaximumWeeklyHours = 20 };
            var subject = new SubjectEntity { Code = "CS101", Name = "Computing" };
            var offering = new CourseOfferingEntity { AcademicYear = year, Section = section, Subject = subject, Faculty = faculty, LectureHours = 1 };
            var building = new BuildingEntity { Name = "Main", Code = "MAIN" };
            var room = new RoomEntity { Name = "101", Building = building };
            TimePeriodEntity[] periods;
            if (differentDailyTimes)
            {
                periods = Weekdays.SelectMany(day => Enumerable.Range(1, 6).Select(number =>
                {
                    var start = new TimeOnly(8 + number, day == "Tuesday" ? 30 : 0);
                    return new TimePeriodEntity { Day = day, PeriodNumber = number, StartTime = start, EndTime = start.AddHours(1) };
                })).ToArray();
            }
            else
            {
                periods =
                [
                    new() { Day = "Monday", PeriodNumber = 1, StartTime = new(10, 55), EndTime = new(11, 55) },
                    new() { Day = "Monday", PeriodNumber = 2, StartTime = new(11, 55), EndTime = new(12, 55) },
                    new() { Day = "Monday", PeriodNumber = 3, StartTime = new(12, 55), EndTime = new(13, 20), IsBreak = true },
                    new() { Day = "Monday", PeriodNumber = 4, StartTime = new(13, 20), EndTime = new(14, 20) },
                    new() { Day = "Tuesday", PeriodNumber = 1, StartTime = new(10, 55), EndTime = new(11, 55) },
                    new() { Day = "Tuesday", PeriodNumber = 4, StartTime = new(13, 20), EndTime = new(14, 20) }
                ];
            }
            db.TimePeriods.AddRange(periods);
            db.Add(new TimetableEntryEntity
            {
                CourseOffering = offering, FacultyOverride = faculty, Room = room, Duration = 1,
                StartTimePeriod = periods.Last(period => period.Day == "Tuesday"), Source = "Generated"
            });
            if (differentDailyTimes)
                db.Add(new TimetableEntryEntity
                {
                    CourseOffering = offering, FacultyOverride = faculty, Duration = 2, SessionType = SessionType.Lab,
                    StartTimePeriod = periods[0], BatchNamesJson = "[\"A1\"]", Source = "Generated",
                    Room = new RoomEntity { Name = "Lab 1", Building = building, IsLab = true, SpaceType = PhysicalSpaceType.Lab, Type = RoomType.ComputerLab }
                });
            await db.SaveChangesAsync();
            var viewModel = new MainWindowViewModel(path);
            return viewModel.CreateFacultyTimetableWorkbook("Test institute");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}

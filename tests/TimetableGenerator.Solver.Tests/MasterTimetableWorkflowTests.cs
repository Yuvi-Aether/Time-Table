using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.App;
using TimetableGenerator.Data;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class MasterTimetableWorkflowTests
{
    private static readonly string[] ExpectedDivisions = ["CE1A", "CE1B"];

    [Fact]
    public async Task InitializationAddsBatchNamesToExistingTimetableSchema()
    {
        var path = DatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(path);
            await using (var connection = new SqliteConnection($"Data Source={path}"))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = "ALTER TABLE TimetableEntries DROP COLUMN BatchNamesJson;";
                await command.ExecuteNonQueryAsync();
            }

            await ProjectDatabase.InitializeAsync(path);

            await using var verify = new SqliteConnection($"Data Source={path}");
            await verify.OpenAsync();
            await using var verifyCommand = verify.CreateCommand();
            verifyCommand.CommandText = "SELECT COUNT(*) FROM pragma_table_info('TimetableEntries') WHERE name = 'BatchNamesJson';";
            Assert.Equal(1L, (long)(await verifyCommand.ExecuteScalarAsync())!);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            var directory = Path.GetDirectoryName(path)!;
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task GenerateAssignConflictChangeExportAndRerunWorkflow()
    {
        var path = DatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(path);
            await SeedTwoDivisionsAsync(path);
            var viewModel = new MainWindowViewModel(path);

            await Generate(viewModel);
            Assert.Equal(ExpectedDivisions, viewModel.DivisionHeaders);
            var allSessions = viewModel.MasterTimetableRows.SelectMany(x => x.Cells).SelectMany(x => x.Sessions).ToList();
            var dbms = Assert.Single(allSessions, x => x.Division == "CE1A" && x.SubjectCode == "DBMS");
            var dbmsInOtherDivision = Assert.Single(allSessions, x => x.Division == "CE1B" && x.SubjectCode == "DBMS");
            var os = Assert.Single(allSessions, x => x.Division == "CE1A" && x.SubjectCode == "OS");
            Assert.Equal("DBMS", dbms.SubjectCode);
            Assert.Equal("Database Systems", dbms.SubjectName);
            Assert.Equal("OS", os.SubjectCode);
            Assert.Equal("Operating Systems", os.SubjectName);
            Assert.NotNull(dbms.FacultyId);
            Assert.NotNull(os.FacultyId);

            var eligible = viewModel.GetEligibleFaculty(dbms.EntryId);
            Assert.Equal("Prof. Patel", eligible[0].Name);
            Assert.Contains(eligible, x => x.Name == "Prof. Shah");
            Assert.DoesNotContain(eligible, x => x.Name == "Prof. Elsewhere");
            Assert.True(viewModel.SaveFacultyAssignment(dbms.EntryId, eligible.First(x => x.Name == "Prof. Patel").FacultyId, out var assignmentMessage), assignmentMessage);
            var savedDbms = viewModel.MasterTimetableRows.SelectMany(x => x.Cells).SelectMany(x => x.Sessions).Single(x => x.EntryId == dbms.EntryId);
            Assert.Equal("Prof. Patel", savedDbms.FacultyName);
            Assert.Equal("Faculty: Prof. Patel", savedDbms.FacultyDisplay);
            Assert.True(viewModel.SaveFacultyAssignment(dbmsInOtherDivision.EntryId, eligible.First(x => x.Name == "Prof. Patel").FacultyId, out assignmentMessage), assignmentMessage);

            var conflictCells = viewModel.MasterTimetableRows.Single(row => row.Cells.SelectMany(x => x.Sessions).Any(x => x.EntryId == dbms.EntryId)).Cells;
            Assert.True(conflictCells.Single(x => x.Division == "CE1A").HasConflict);
            Assert.True(conflictCells.Single(x => x.Division == "CE1B").HasConflict);

            var dbmsChoices = viewModel.GetEligibleFaculty(dbmsInOtherDivision.EntryId);
            Assert.True(viewModel.SaveFacultyAssignment(dbmsInOtherDivision.EntryId, dbmsChoices.Single(x => x.Name == "Prof. Shah").FacultyId, out assignmentMessage), assignmentMessage);
            Assert.All(viewModel.MasterTimetableRows.SelectMany(row => row.Cells), cell => Assert.False(cell.HasConflict));

            using (var stream = new MemoryStream(viewModel.CreateMasterTimetableWorkbook()))
            using (var workbook = new XLWorkbook(stream))
            {
                var sheet = workbook.Worksheet("Master");
                Assert.Equal("DAY", sheet.Cell(4, 1).GetString());
                Assert.Equal("TIME", sheet.Cell(4, 2).GetString());
                Assert.Equal("CE1A", sheet.Cell(4, 3).GetString());
                Assert.Contains("DBMS", sheet.Cell(5, 3).GetString());
                Assert.Contains("Room", sheet.Cell(5, 3).GetString());
                var exportedText = string.Join(" ", sheet.CellsUsed().Select(x => x.GetString()));
                Assert.Contains("Faculty: Prof. Patel", exportedText);
                Assert.Contains("Faculty: Prof. Shah", exportedText);
            }

            // Existing saved rows can render lab batches without coupling the UI to a solver rerun.
            await using (var db = new AppDbContext(ProjectDatabase.CreateOptions(path)))
            {
                var savedEntry = await db.TimetableEntries.SingleAsync(x => x.Id == dbms.EntryId);
                savedEntry.SessionType = TimetableGenerator.Core.SessionType.Lab;
                savedEntry.BatchNamesJson = "[\"A1\"]";
                await db.SaveChangesAsync();
            }
            viewModel.RefreshMasterTimetable();
            var labDisplay = viewModel.MasterTimetableRows.SelectMany(x => x.Cells).SelectMany(x => x.Sessions).Single(x => x.EntryId == dbms.EntryId);
            Assert.Equal("Database Systems", labDisplay.SubjectName);
            Assert.Equal("Batch: A1", labDisplay.BatchLabel);
            Assert.Equal("A1 - Database Systems (DBMS) - P - Room 201", labDisplay.LabDisplay);

            viewModel.GenerateCommand.Execute(null);
            await WaitForGeneration(viewModel);
            Assert.All(viewModel.MasterTimetableRows.SelectMany(x => x.Cells).SelectMany(x => x.Sessions), session => Assert.NotNull(session.FacultyId));
            Assert.Contains("assigned faculty where possible", viewModel.Summary, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            var directory = Path.GetDirectoryName(path)!;
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    private static async Task Generate(MainWindowViewModel viewModel)
    {
        viewModel.GenerateCommand.Execute(null);
        await WaitForGeneration(viewModel);
        Assert.Equal("MASTER TIMETABLE GENERATED", viewModel.Status);
    }

    private static async Task WaitForGeneration(MainWindowViewModel viewModel)
    {
        for (var i = 0; i < 1200; i++)
        {
            if (viewModel.Status is "MASTER TIMETABLE GENERATED" or "TIMETABLE SAVE FAILED" or "SETUP REQUIRED" or "INFEASIBLE" or "TIMEDOUT" or "SOLVE TIME LIMIT REACHED" or "INVALID") return;
            await Task.Delay(25);
        }
        Assert.Fail("Timetable generation did not finish within 30 seconds.");
    }

    private static async Task SeedTwoDivisionsAsync(string path)
    {
        await using var db = new AppDbContext(ProjectDatabase.CreateOptions(path));
        var year = new AcademicYearEntity { Name = "2026-27", IsActive = true };
        var branch = new BranchEntity { Name = "Computer Engineering", Code = "CE" };
        var semester = new SemesterEntity { Name = "Semester 1", Number = 1, Branch = branch, AcademicYear = year };
        var sectionA = new SectionEntity { Name = "Division A", Capacity = 30, Semester = semester };
        var sectionB = new SectionEntity { Name = "Division B", Capacity = 30, Semester = semester };
        var dbms = new SubjectEntity { Code = "DBMS", Name = "Database Systems" };
        var os = new SubjectEntity { Code = "OS", Name = "Operating Systems" };
        var otherSubject = new SubjectEntity { Code = "NET", Name = "Networks" };
        var patel = new FacultyEntity { EmployeeCode = "F-P", Name = "Prof. Patel", MaximumWeeklyHours = 40 };
        var shah = new FacultyEntity { EmployeeCode = "F-S", Name = "Prof. Shah", MaximumWeeklyHours = 40 };
        var irrelevant = new FacultyEntity { EmployeeCode = "F-X", Name = "Prof. Elsewhere", MaximumWeeklyHours = 40 };
        var building = new BuildingEntity { Name = "Main", Code = "MAIN" };
        var roomA = new RoomEntity { Name = "Room 201", Type = TimetableGenerator.Core.RoomType.Classroom, Capacity = 40, Building = building };
        var roomB = new RoomEntity { Name = "Room 202", Type = TimetableGenerator.Core.RoomType.Classroom, Capacity = 40, Building = building };
        var period = new TimePeriodEntity { Day = "Monday", PeriodNumber = 1, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(10, 0) };
        var period3 = new TimePeriodEntity { Day = "Monday", PeriodNumber = 3, StartTime = new TimeOnly(11, 0), EndTime = new TimeOnly(12, 0) };
        db.AddRange(year, branch, semester, sectionA, sectionB, dbms, os, otherSubject, patel, shah, irrelevant, building, roomA, roomB, period, period3);
        await db.SaveChangesAsync();

        var offeringADbms = new CourseOfferingEntity { AcademicYearId = year.Id, SubjectId = dbms.Id, SectionId = sectionA.Id, FacultyId = patel.Id, LectureHours = 1 };
        var offeringAOs = new CourseOfferingEntity { AcademicYearId = year.Id, SubjectId = os.Id, SectionId = sectionA.Id, FacultyId = patel.Id, LectureHours = 1 };
        var offeringBDbms = new CourseOfferingEntity { AcademicYearId = year.Id, SubjectId = dbms.Id, SectionId = sectionB.Id, FacultyId = patel.Id, LectureHours = 1 };
        var offeringBOs = new CourseOfferingEntity { AcademicYearId = year.Id, SubjectId = os.Id, SectionId = sectionB.Id, FacultyId = patel.Id, LectureHours = 1 };
        db.CourseOfferings.AddRange(offeringADbms, offeringAOs, offeringBDbms, offeringBOs);
        db.FacultySubjects.AddRange(
            new FacultySubjectEntity { FacultyId = patel.Id, SubjectId = dbms.Id },
            new FacultySubjectEntity { FacultyId = patel.Id, SubjectId = os.Id },
            new FacultySubjectEntity { FacultyId = shah.Id, SubjectId = dbms.Id },
            new FacultySubjectEntity { FacultyId = shah.Id, SubjectId = os.Id },
            new FacultySubjectEntity { FacultyId = irrelevant.Id, SubjectId = otherSubject.Id });
        db.FacultyPreferences.AddRange(
            new FacultyPreferenceEntity { FacultyId = patel.Id, Preference1SubjectId = dbms.Id, Preference2SubjectId = os.Id },
            new FacultyPreferenceEntity { FacultyId = shah.Id, Preference1SubjectId = os.Id });
        db.ProgramSemesterSubjects.AddRange(
            new ProgramSemesterSubjectEntity { BranchId = branch.Id, SemesterId = semester.Id, SubjectId = dbms.Id },
            new ProgramSemesterSubjectEntity { BranchId = branch.Id, SemesterId = semester.Id, SubjectId = os.Id });
        db.TimeSlotRules.AddRange(
            new TimeSlotRuleEntity { TimePeriodId = period.Id, BranchId = branch.Id, SemesterId = semester.Id, SectionId = sectionA.Id, SubjectId = dbms.Id, IsLocked = true },
            new TimeSlotRuleEntity { TimePeriodId = period.Id, BranchId = branch.Id, SemesterId = semester.Id, SectionId = sectionB.Id, SubjectId = dbms.Id, IsLocked = true });
        db.TimePeriods.Add(new TimePeriodEntity { Day = "Monday", PeriodNumber = 2, StartTime = new TimeOnly(10, 0), EndTime = new TimeOnly(11, 0), IsBreak = true });
        await db.SaveChangesAsync();
    }

    private static string DatabasePath()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"master-timetable-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, "test.db");
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using TimetableGenerator.App;
using TimetableGenerator.Core;
using TimetableGenerator.Data;
using TimetableGenerator.Solver;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class TimeSlotRulesWorkflowTests
{
    [Fact]
    public async Task SelectingBranchSemesterShowsCurriculumSubjects()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"time-slot-rules-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "test.db");
        try
        {
            await ProjectDatabase.InitializeAsync(databasePath);
            Guid branchId;
            Guid semesterId;
            Guid subjectId;
            await using (var setup = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
            {
                var year = new AcademicYearEntity { Name = "2026-27", IsActive = true };
                var branch = new BranchEntity { Name = "Computer Engineering", Code = "CE" };
                var semester = new SemesterEntity { Name = "SEM 5", Number = 5, AcademicYear = year, Branch = branch, IsActive = true };
                var subject = new SubjectEntity { Code = "CE301", Name = "Data Structures", IsActive = true };
                setup.AddRange(year, branch, semester, subject);
                await setup.SaveChangesAsync();
                setup.ProgramSemesterSubjects.Add(new ProgramSemesterSubjectEntity
                {
                    BranchId = branch.Id,
                    SemesterId = semester.Id,
                    SubjectId = subject.Id
                });
                await setup.SaveChangesAsync();
                branchId = branch.Id;
                semesterId = semester.Id;
                subjectId = subject.Id;
            }

            var viewModel = new MainWindowViewModel(databasePath);
            viewModel.SelectedRuleAudience = Assert.Single(viewModel.RuleAudiences, x => x.BranchId == branchId);
            viewModel.SelectedRuleSemester = Assert.Single(viewModel.RuleSemesters, x => x.Id == semesterId);

            Assert.True(viewModel.ShowRuleSubject);
            Assert.Contains(viewModel.RuleSubjects, x => x.SubjectId == subjectId && x.Code == "CE301");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("Lock")]
    [InlineData("Soft")]
    public async Task SavedSubjectRuleGuidesGenerationAndSoftRulesCanBeRelaxed(string ruleKind)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"time-slot-lock-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "test.db");
        try
        {
            var context = await SeedSingleClassAsync(databasePath);
            var viewModel = new MainWindowViewModel(databasePath);
            viewModel.SelectedRuleAudience = Assert.Single(viewModel.RuleAudiences, x => x.BranchId == context.BranchId);
            viewModel.SelectedRuleSemester = Assert.Single(viewModel.RuleSemesters, x => x.Id == context.SemesterId);
            viewModel.SelectedRuleSubject = Assert.Single(viewModel.RuleSubjects, x => x.SubjectId == context.SubjectId);
            viewModel.SelectedRuleKind = ruleKind;
            viewModel.SelectTimeSlotCell(Assert.Single(viewModel.TimeSlots, x => x.Number == context.LockedPeriodNumber), "Monday");

            viewModel.SaveSlotRuleCommand.Execute(null);

            Assert.Contains($"{ruleKind} location rule saved", viewModel.TimeSlotMessage);
            await using var db = new AppDbContext(ProjectDatabase.CreateOptions(databasePath));
            var savedRule = await db.TimeSlotRules.SingleAsync();
            Assert.Null(savedRule.FacultyId);
            Assert.Equal(context.LockedPeriodId, savedRule.TimePeriodId);

            var offering = await db.CourseOfferings.SingleAsync();
            var alternate = new FacultyEntity { EmployeeCode = "F-02", Name = "Prof. Shah", MaximumWeeklyHours = 40 };
            db.Faculty.Add(alternate);
            offering.SecondFacultyId = alternate.Id;
            await db.SaveChangesAsync();
            var problem = new PersistedTimetableProblemFactory(db).Create(offering.AcademicYearId);
            var result = TimetableSolver.Solve(problem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));
            Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible, string.Join(Environment.NewLine, result.Diagnostics));
            Assert.Equal(context.LockedPeriodId, Assert.Single(result.Entries).StartPeriod.Id);
            if (ruleKind == "Soft")
            {
                db.Availability.Add(new AvailabilityEntity { ResourceId = context.SectionId, TimePeriodId = context.LockedPeriodId, Type = AvailabilityType.Unavailable });
                await db.SaveChangesAsync();
                var alternative = TimetableSolver.Solve(new PersistedTimetableProblemFactory(db).Create(offering.AcademicYearId),
                    new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));
                Assert.True(alternative.Status is GenerationStatus.Optimal or GenerationStatus.Feasible);
                Assert.NotEqual(context.LockedPeriodId, Assert.Single(alternative.Entries).StartPeriod.Id);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task SavedSoftNoTeachingRuleAvoidsThePeriodWhenPossible()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"soft-no-teaching-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "test.db");
        try
        {
            var context = await SeedSingleClassAsync(path);
            await using var db = new AppDbContext(ProjectDatabase.CreateOptions(path));
            var offering = await db.CourseOfferings.Include(x => x.Faculty).SingleAsync();
            var alternate = new FacultyEntity { EmployeeCode = "F-02", Name = "Prof. Shah", MaximumWeeklyHours = 40 };
            db.Faculty.Add(alternate);
            offering.SecondFacultyId = alternate.Id;
            await db.SaveChangesAsync();
            var viewModel = new MainWindowViewModel(path);
            viewModel.SelectedRuleAudience = Assert.Single(viewModel.RuleAudiences, option => option.BranchId == context.BranchId);
            viewModel.SelectedRuleSemester = Assert.Single(viewModel.RuleSemesters, semester => semester.Id == context.SemesterId);
            viewModel.SelectedRuleSubject = Assert.Single(viewModel.RuleSubjects, subject => subject.IsNoTeaching);
            viewModel.SelectedRuleTeacher = offering.Faculty;
            viewModel.SelectedRuleKind = "Soft";
            viewModel.SelectTimeSlotCell(Assert.Single(viewModel.TimeSlots, period => period.Number == context.LockedPeriodNumber), "Monday");
            viewModel.SaveSlotRuleCommand.Execute(null);
            Assert.Contains("Soft no-teaching rule saved", viewModel.TimeSlotMessage);

            var result = TimetableSolver.Solve(new PersistedTimetableProblemFactory(db).Create(offering.AcademicYearId),
                new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));
            Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible);
            var session = Assert.Single(result.Entries);
            Assert.Equal(offering.FacultyId, session.Faculty?.Id);
            Assert.NotEqual(context.LockedPeriodId, session.StartPeriod.Id);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task SlotFacultySaveAndRemoveUpdateTheScheduledEntryImmediately()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"time-slot-faculty-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "test.db");
        try
        {
            var context = await SeedSingleClassAsync(databasePath);
            Guid entryId;
            await using (var db = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
            {
                var offering = await db.CourseOfferings.SingleAsync();
                var room = await db.Rooms.SingleAsync();
                var period = await db.TimePeriods.SingleAsync(x => x.PeriodNumber == context.LockedPeriodNumber);
                var entry = new TimetableEntryEntity
                {
                    CourseOfferingId = offering.Id,
                    RoomId = room.Id,
                    StartTimePeriodId = period.Id,
                    Duration = 1,
                    SessionType = SessionType.Lecture,
                    Source = "Generated"
                };
                db.TimetableEntries.Add(entry);
                await db.SaveChangesAsync();
                entryId = entry.Id;
            }

            var viewModel = new MainWindowViewModel(databasePath);
            viewModel.SelectedRuleAudience = Assert.Single(viewModel.RuleAudiences, x => x.BranchId == context.BranchId);
            viewModel.SelectedRuleSemester = Assert.Single(viewModel.RuleSemesters, x => x.Id == context.SemesterId);
            viewModel.SelectTimeSlotCell(Assert.Single(viewModel.TimeSlots, x => x.Number == context.LockedPeriodNumber), "Monday");
            var faculty = Assert.Single(viewModel.SlotAssignmentFacultyOptions);
            Assert.Equal(entryId, viewModel.SelectedSlotAssignmentEntry?.EntryId);
            Assert.Contains("Unassigned", viewModel.SelectedSlotAssignmentEntry!.Label);
            viewModel.SelectedSlotAssignmentFaculty = faculty;
            Assert.True(viewModel.CanSaveSlotFacultyAssignment);

            viewModel.SaveSlotFacultyAssignmentCommand.Execute(null);

            await using (var db = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
                Assert.Equal(faculty.FacultyId, await db.TimetableEntries.Where(x => x.Id == entryId).Select(x => x.FacultyOverrideId).SingleAsync());
            Assert.True(viewModel.CanRemoveSlotFacultyAssignment);

            viewModel.RemoveSlotFacultyAssignmentCommand.Execute(null);

            await using (var db = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
                Assert.Null(await db.TimetableEntries.Where(x => x.Id == entryId).Select(x => x.FacultyOverrideId).SingleAsync());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task InitializeUpgradesLegacySlotRulesToAllowFacultyIndependentLocks()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"time-slot-schema-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "test.db");
        try
        {
            var context = await SeedSingleClassAsync(databasePath);
            await using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, ForeignKeys = false }.ToString()))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = "DROP TABLE \"TimeSlotRules\"; CREATE TABLE \"TimeSlotRules\" (\"Id\" TEXT NOT NULL PRIMARY KEY, \"TimePeriodId\" TEXT NOT NULL, \"FacultyId\" TEXT NOT NULL, \"BranchId\" TEXT NULL, \"SemesterId\" TEXT NULL, \"SectionId\" TEXT NULL, \"SubjectId\" TEXT NULL, \"IsNoTeaching\" INTEGER NOT NULL, \"IsLocked\" INTEGER NOT NULL, \"PreviousAvailabilityType\" INTEGER NULL);";
                await command.ExecuteNonQueryAsync();
            }

            await ProjectDatabase.InitializeAsync(databasePath);

            await using var db = new AppDbContext(ProjectDatabase.CreateOptions(databasePath));
            db.TimeSlotRules.Add(new TimeSlotRuleEntity
            {
                TimePeriodId = context.LockedPeriodId,
                FacultyId = null,
                BranchId = context.BranchId,
                SemesterId = context.SemesterId,
                SectionId = context.SectionId,
                SubjectId = context.SubjectId,
                IsNoTeaching = false,
                IsLocked = true
            });
            await db.SaveChangesAsync();
            Assert.Null((await db.TimeSlotRules.SingleAsync()).FacultyId);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task<SingleClassContext> SeedSingleClassAsync(string databasePath)
    {
        await ProjectDatabase.InitializeAsync(databasePath);
        await using var db = new AppDbContext(ProjectDatabase.CreateOptions(databasePath));
        var year = new AcademicYearEntity { Name = "2026-27", IsActive = true };
        var branch = new BranchEntity { Name = "Computer Engineering", Code = "CE" };
        var semester = new SemesterEntity { Name = "Semester 3", Number = 3, Branch = branch, AcademicYear = year, IsActive = true };
        var section = new SectionEntity { Name = "CE3A", Semester = semester, IsActive = true };
        var subject = new SubjectEntity { Code = "CE301", Name = "Database Systems", IsActive = true };
        var faculty = new FacultyEntity { EmployeeCode = "F-01", Name = "Prof. Patel", MaximumWeeklyHours = 40, IsActive = true };
        var building = new BuildingEntity { Name = "Main", Code = "MAIN" };
        var room = new RoomEntity { Name = "Room 201", Type = RoomType.Classroom, Building = building };
        var periods = new[]
        {
            new TimePeriodEntity { Day = "Monday", PeriodNumber = 1, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(10, 0) },
            new TimePeriodEntity { Day = "Monday", PeriodNumber = 2, StartTime = new TimeOnly(10, 0), EndTime = new TimeOnly(11, 0) }
        };
        db.AddRange(year, branch, semester, section, subject, faculty, building, room);
        db.TimePeriods.AddRange(periods);
        await db.SaveChangesAsync();
        var offering = new CourseOfferingEntity
        {
            AcademicYearId = year.Id,
            SubjectId = subject.Id,
            SectionId = section.Id,
            FacultyId = faculty.Id,
            LectureHours = 1
        };
        db.CourseOfferings.Add(offering);
        db.FacultySubjects.Add(new FacultySubjectEntity { FacultyId = faculty.Id, SubjectId = subject.Id });
        db.ProgramSemesterSubjects.Add(new ProgramSemesterSubjectEntity { BranchId = branch.Id, SemesterId = semester.Id, SubjectId = subject.Id });
        await db.SaveChangesAsync();
        return new SingleClassContext(branch.Id, semester.Id, section.Id, subject.Id, periods[0].Id, periods[0].PeriodNumber);
    }

    private sealed record SingleClassContext(Guid BranchId, Guid SemesterId, Guid SectionId, Guid SubjectId, Guid LockedPeriodId, int LockedPeriodNumber);
}

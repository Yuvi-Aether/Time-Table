using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.App;
using TimetableGenerator.Data;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class MasterTimetableWorkflowTests
{
    private const string DivisionA = "CE · Sem 1 · A";
    private const string DivisionB = "CE · Sem 1 · B";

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
            Assert.Equal(new[] { DivisionA, DivisionB }, viewModel.DivisionHeaders);
            var allSessions = viewModel.MasterTimetableRows.SelectMany(x => x.Cells).SelectMany(x => x.Sessions).ToList();
            var dbms = Assert.Single(allSessions, x => x.Division == DivisionA && x.SubjectCode == "DBMS");
            var dbmsInOtherDivision = Assert.Single(allSessions, x => x.Division == DivisionB && x.SubjectCode == "DBMS");
            var os = Assert.Single(allSessions, x => x.Division == DivisionA && x.SubjectCode == "OS");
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
            Assert.True(conflictCells.Single(x => x.Division == DivisionA).HasConflict);
            Assert.True(conflictCells.Single(x => x.Division == DivisionB).HasConflict);

            var dbmsChoices = viewModel.GetEligibleFaculty(dbmsInOtherDivision.EntryId);
            Assert.True(viewModel.SaveFacultyAssignment(dbmsInOtherDivision.EntryId, dbmsChoices.Single(x => x.Name == "Prof. Shah").FacultyId, out assignmentMessage), assignmentMessage);
            Assert.All(viewModel.MasterTimetableRows.SelectMany(row => row.Cells), cell => Assert.False(cell.HasConflict));

            using (var stream = new MemoryStream(viewModel.CreateMasterTimetableWorkbook()))
            using (var workbook = new XLWorkbook(stream))
            {
                var sheet = workbook.Worksheet("Master");
                Assert.Equal("DAY", sheet.Cell(4, 1).GetString());
                Assert.Equal("TIME", sheet.Cell(4, 2).GetString());
                Assert.Equal(DivisionA, sheet.Cell(4, 3).GetString());
                Assert.Contains("DBMS", sheet.Cell(5, 3).GetString());
                Assert.Contains(" - P - Room", sheet.Cell(5, 3).GetString());
                Assert.Contains(" - S - Room", sheet.Cell(5, 4).GetString());
                var load = workbook.Worksheet("Faculty Load");
                Assert.Contains(load.RowsUsed(), row => row.Cell(2).GetString() == "Prof. Patel" && row.Cell(3).GetValue<int>() > 0);
                Assert.Contains(load.RowsUsed(), row => row.Cell(2).GetString() == "Prof. Shah" && row.Cell(3).GetValue<int>() > 0);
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
            Assert.Equal($"A1 - Database Systems (DBMS) - P - {savedDbms.RoomName}", labDisplay.LabDisplay);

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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GeneratingNewAcademicYearPreservesAndDisplaysTheEarlierTimetable(bool deactivatePreviousYear)
    {
        var path = DatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(path);
            var previousYear = new AcademicYearEntity { Name = "2026-27", IsActive = true };
            var currentYear = new AcademicYearEntity { Name = "2027-28", IsActive = true };
            var branch = new BranchEntity { Code = "CE", Name = "Computer Engineering" };
            var previousSemester = new SemesterEntity { Name = "Semester 1", Number = 1, AcademicYear = previousYear, Branch = branch };
            var currentSemester = new SemesterEntity { Name = "Semester 1", Number = 1, AcademicYear = currentYear, Branch = branch };
            var previousSection = new SectionEntity { Name = "Division A", Semester = previousSemester };
            var currentSection = new SectionEntity { Name = "Division B", Semester = currentSemester };
            var previousSubject = new SubjectEntity { Code = "OLD", Name = "Previous Subject" };
            var currentSubject = new SubjectEntity { Code = "NEW", Name = "Current Subject" };
            var primary = new FacultyEntity { EmployeeCode = "F1", Name = "First Teacher", MaximumWeeklyHours = 20 };
            var alternate = new FacultyEntity { EmployeeCode = "F2", Name = "Second Teacher", MaximumWeeklyHours = 20 };
            var room = new RoomEntity { Name = "Room 101", Building = new BuildingEntity { Name = "Main", Code = "MAIN" } };
            var period = new TimePeriodEntity { Day = "Monday", PeriodNumber = 1, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(10, 0) };
            var previousOffering = new CourseOfferingEntity
            {
                AcademicYear = previousYear, Section = previousSection, Subject = previousSubject, Faculty = primary,
                SecondFaculty = alternate, LectureHours = 1
            };
            var currentOffering = new CourseOfferingEntity
            {
                AcademicYear = currentYear, Section = currentSection, Subject = currentSubject, Faculty = primary,
                SecondFaculty = alternate, LectureHours = 1
            };
            var previousEntry = new TimetableEntryEntity
            {
                CourseOffering = previousOffering, Room = room, StartTimePeriod = period, FacultyOverride = primary,
                Duration = 1, IsLocked = true, Source = "Generated"
            };
            await using (var setup = new AppDbContext(ProjectDatabase.CreateOptions(path)))
            {
                setup.AddRange(previousEntry, currentOffering,
                    new ProgramSemesterSubjectEntity { Branch = branch, Semester = previousSemester, Subject = previousSubject },
                    new ProgramSemesterSubjectEntity { Branch = branch, Semester = currentSemester, Subject = currentSubject });
                await setup.SaveChangesAsync();
            }

            if (deactivatePreviousYear)
                new AcademicStructureViewModel(path).SetAcademicYearActive(previousYear, false);

            var viewModel = new MainWindowViewModel(path);
            Assert.Equal(currentYear.Id, viewModel.SelectedTimetableAcademicYear?.Id);
            await Generate(viewModel);

            var currentCell = Assert.Single(viewModel.MasterTimetableRows.SelectMany(row => row.Cells), cell => cell.Sessions.Count > 0);
            var currentSession = Assert.Single(currentCell.Sessions);
            Assert.Equal("NEW", currentSession.SubjectCode);
            Assert.False(currentCell.HasConflict);
            Assert.Equal(currentSection.Id, currentSession.SectionId);
            Assert.Single(viewModel.DivisionHeaders);

            viewModel.RefreshTimetableAcademicYears();
            var previousYearOption = Assert.Single(viewModel.TimetableAcademicYears, year => year.Id == previousYear.Id);
            Assert.Equal(!deactivatePreviousYear, previousYearOption.IsActive);
            viewModel.SelectedTimetableAcademicYear = previousYearOption;
            var previousCell = Assert.Single(viewModel.MasterTimetableRows.SelectMany(row => row.Cells), cell => cell.Sessions.Count > 0);
            var previousSession = Assert.Single(previousCell.Sessions);
            Assert.Equal(previousEntry.Id, previousSession.EntryId);
            Assert.Equal("OLD", previousSession.SubjectCode);
            Assert.True(previousSession.IsLocked);
            Assert.False(previousCell.HasConflict);
            Assert.Equal(previousSection.Id, previousSession.SectionId);
            Assert.Single(viewModel.DivisionHeaders);
            Assert.Equal(previousSection.Id, Assert.Single(viewModel.ClassTimetableOptions).Id);
            var classSession = Assert.Single(viewModel.ClassTimetableRows.SelectMany(row => row.Cells).SelectMany(cell => cell.Sessions));
            Assert.Equal(previousEntry.Id, classSession.EntryId);
            Assert.Equal("OLD", classSession.SubjectCode);
            if (deactivatePreviousYear)
            {
                viewModel.GenerateCommand.Execute(null);
                Assert.Equal("SETUP REQUIRED", viewModel.Status);
                Assert.Contains("active academic year", viewModel.Summary);
            }

            await using var verify = new AppDbContext(ProjectDatabase.CreateOptions(path));
            var entries = await verify.TimetableEntries.AsNoTracking().ToListAsync();
            var savedPrevious = Assert.Single(entries, entry => entry.CourseOfferingId == previousOffering.Id);
            Assert.Equal(previousEntry.Id, savedPrevious.Id);
            Assert.Equal(period.Id, savedPrevious.StartTimePeriodId);
            Assert.Equal(room.Id, savedPrevious.RoomId);
            Assert.Equal(primary.Id, savedPrevious.FacultyOverrideId);
            Assert.True(savedPrevious.IsLocked);
            Assert.Equal(currentSession.EntryId, Assert.Single(entries, entry => entry.CourseOfferingId == currentOffering.Id).Id);

            var service = new TimetableEntryService(verify);
            var archived = Assert.Single(await service.GetEntriesByAcademicYearAsync(previousYear.Id, includeInactive: true));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.ReplaceEntriesForAcademicYearAsync(currentYear.Id, [archived]));

            var current = Assert.Single(await service.GetEntriesByAcademicYearAsync(currentYear.Id));
            await Assert.ThrowsAsync<DbUpdateException>(() =>
                service.ReplaceEntriesForAcademicYearAsync(currentYear.Id, [current with { Id = previousEntry.Id }]));
            var retainedIds = await verify.TimetableEntries.AsNoTracking().Select(entry => entry.Id).ToListAsync();
            Assert.Equal(entries.Select(entry => entry.Id).Order(), retainedIds.Order());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            var directory = Path.GetDirectoryName(path)!;
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task GenerationRejectsReentryAndPreservesEditsMadeDuringTheSolve()
    {
        var path = DatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(path);
            await SeedTwoDivisionsAsync(path);
            var viewModel = new MainWindowViewModel(path);
            await Generate(viewModel);
            var changes = 0;
            viewModel.GenerateCommand.CanExecuteChanged += (_, _) => changes++;
            var editedId = Guid.Empty;
            void EditBeforeSave(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
            {
                if (args.PropertyName != nameof(viewModel.Status) || viewModel.Status != "SAVING TIMETABLE") return;
                Assert.True(viewModel.IsGenerating);
                Assert.False(viewModel.GenerateCommand.CanExecute(null));
                viewModel.GenerateCommand.Execute(null);
                using var editing = new AppDbContext(ProjectDatabase.CreateOptions(path));
                var entry = editing.TimetableEntries.First();
                entry.IsLocked = true;
                entry.Source = "Manual edit during generation";
                editedId = entry.Id;
                editing.SaveChanges();
            }
            viewModel.PropertyChanged += EditBeforeSave;
            viewModel.GenerateCommand.Execute(null);
            await WaitForGeneration(viewModel);
            viewModel.PropertyChanged -= EditBeforeSave;

            Assert.NotEqual(Guid.Empty, editedId);
            Assert.Equal("SETUP CHANGED", viewModel.Status);
            Assert.False(viewModel.IsGenerating);
            Assert.True(viewModel.GenerateCommand.CanExecute(null));
            Assert.Equal(2, changes);
            await using var verify = new AppDbContext(ProjectDatabase.CreateOptions(path));
            var preserved = await verify.TimetableEntries.AsNoTracking().SingleAsync(entry => entry.Id == editedId);
            Assert.True(preserved.IsLocked);
            Assert.Equal("Manual edit during generation", preserved.Source);
            await Generate(viewModel);
            Assert.True(viewModel.GenerateCommand.CanExecute(null));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            var directory = Path.GetDirectoryName(path)!;
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task AnOlderDatabaseConnectionCannotOverwriteANewerGeneration()
    {
        var path = DatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(path);
            await SeedTwoDivisionsAsync(path);
            var viewModel = new MainWindowViewModel(path);
            await Generate(viewModel);
            var yearId = viewModel.SelectedTimetableAcademicYear!.Id;
            await using var older = new AppDbContext(ProjectDatabase.CreateOptions(path));
            await using var newer = new AppDbContext(ProjectDatabase.CreateOptions(path));
            await older.Database.OpenConnectionAsync();
            await newer.Database.OpenConnectionAsync();
            var oldService = new TimetableEntryService(older);
            var newService = new TimetableEntryService(newer);
            var oldVersion = await oldService.ReadDataVersionAsync();
            var newVersion = await newService.ReadDataVersionAsync();
            var oldEntries = await oldService.GetEntriesByAcademicYearAsync(yearId);
            var newEntries = oldEntries.Select(entry => entry with { Id = Guid.NewGuid(), Source = "Newer generation" }).ToList();
            Assert.True(await newService.TryReplaceEntriesForAcademicYearAsync(yearId, newEntries, newVersion));
            Assert.False(await oldService.TryReplaceEntriesForAcademicYearAsync(yearId, oldEntries, oldVersion));
            var saved = await older.TimetableEntries.AsNoTracking().ToListAsync();
            Assert.Equal(newEntries.Select(entry => entry.Id).Order(), saved.Select(entry => entry.Id).Order());
            Assert.All(saved, entry => Assert.Equal("Newer generation", entry.Source));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            var directory = Path.GetDirectoryName(path)!;
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task FailedSavesReenableGenerationAndAllowRetry()
    {
        var path = DatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(path);
            await SeedTwoDivisionsAsync(path);
            var viewModel = new MainWindowViewModel(path);
            await using var db = new AppDbContext(ProjectDatabase.CreateOptions(path));
            await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER RejectTimetable BEFORE INSERT ON TimetableEntries BEGIN SELECT RAISE(ABORT, 'simulated save failure'); END;");
            viewModel.GenerateCommand.Execute(null);
            await WaitForGeneration(viewModel);
            Assert.Equal("TIMETABLE SAVE FAILED", viewModel.Status);
            Assert.False(viewModel.IsGenerating);
            Assert.True(viewModel.GenerateCommand.CanExecute(null));
            Assert.Empty(await db.TimetableEntries.ToListAsync());
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER RejectTimetable;");
            await Generate(viewModel);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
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
            if (!viewModel.IsGenerating) return;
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
        var sectionA = new SectionEntity { Name = "Division A", Semester = semester };
        var sectionB = new SectionEntity { Name = "Division B", Semester = semester };
        var dbms = new SubjectEntity { Code = "DBMS", Name = "Database Systems" };
        var os = new SubjectEntity { Code = "OS", Name = "Operating Systems" };
        var otherSubject = new SubjectEntity { Code = "NET", Name = "Networks" };
        var patel = new FacultyEntity { EmployeeCode = "F-P", Name = "Prof. Patel", MaximumWeeklyHours = 40 };
        var shah = new FacultyEntity { EmployeeCode = "F-S", Name = "Prof. Shah", MaximumWeeklyHours = 40 };
        var irrelevant = new FacultyEntity { EmployeeCode = "F-X", Name = "Prof. Elsewhere", MaximumWeeklyHours = 40 };
        var building = new BuildingEntity { Name = "Main", Code = "MAIN" };
        var roomA = new RoomEntity { Name = "Room 201", Type = TimetableGenerator.Core.RoomType.Classroom, Building = building };
        var roomB = new RoomEntity { Name = "Room 202", Type = TimetableGenerator.Core.RoomType.Classroom, Building = building };
        var period = new TimePeriodEntity { Day = "Monday", PeriodNumber = 1, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(10, 0) };
        var period3 = new TimePeriodEntity { Day = "Monday", PeriodNumber = 3, StartTime = new TimeOnly(11, 0), EndTime = new TimeOnly(12, 0) };
        db.AddRange(year, branch, semester, sectionA, sectionB, dbms, os, otherSubject, patel, shah, irrelevant, building, roomA, roomB, period, period3);
        await db.SaveChangesAsync();

        var offeringADbms = new CourseOfferingEntity { AcademicYearId = year.Id, SubjectId = dbms.Id, SectionId = sectionA.Id, FacultyId = patel.Id, SecondFacultyId = shah.Id, LectureHours = 1 };
        var offeringAOs = new CourseOfferingEntity { AcademicYearId = year.Id, SubjectId = os.Id, SectionId = sectionA.Id, FacultyId = patel.Id, SecondFacultyId = shah.Id, LectureHours = 1 };
        var offeringBDbms = new CourseOfferingEntity { AcademicYearId = year.Id, SubjectId = dbms.Id, SectionId = sectionB.Id, FacultyId = patel.Id, SecondFacultyId = shah.Id, LectureHours = 1 };
        var offeringBOs = new CourseOfferingEntity { AcademicYearId = year.Id, SubjectId = os.Id, SectionId = sectionB.Id, FacultyId = patel.Id, SecondFacultyId = shah.Id, LectureHours = 1 };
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

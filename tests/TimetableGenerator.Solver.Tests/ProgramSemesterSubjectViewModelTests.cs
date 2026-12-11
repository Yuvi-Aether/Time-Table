using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using TimetableGenerator.App;
using TimetableGenerator.Data;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class ProgramSemesterSubjectViewModelTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RemovingCurriculumRetiresOnlyItsOfferingsAndPreservesHistory(bool failRemoval)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"curriculum-retirement-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "test.db");
        try
        {
            await ProjectDatabase.InitializeAsync(path);
            await using var db = new AppDbContext(ProjectDatabase.CreateOptions(path));
            var previousYear = new AcademicYearEntity { Name = "2025-26", IsActive = false };
            var currentYear = new AcademicYearEntity { Name = "2026-27", IsActive = true };
            var department = new DepartmentEntity { Name = "Computing", Code = "CE" };
            var branch = new BranchEntity { Name = "Computing", Code = "CE", Department = department };
            var oldSemester = new SemesterEntity { Name = "Semester 1", Number = 1, Branch = branch, AcademicYear = previousYear };
            var semester = new SemesterEntity { Name = "Semester 1", Number = 1, Branch = branch, AcademicYear = currentYear };
            var section = new SectionEntity { Name = "Division A", Semester = semester };
            var oldSection = new SectionEntity { Name = "Division A", Semester = oldSemester };
            var subject = new SubjectEntity { Code = "REMOVE", Name = "Removed subject", OfficialSemesterNumber = 1, LectureHoursPerWeek = 1 };
            var retainedSubject = new SubjectEntity { Code = "KEEP", Name = "Retained subject", OfficialSemesterNumber = 1, LectureHoursPerWeek = 1 };
            var primary = new FacultyEntity { EmployeeCode = "F1", Name = "First Teacher", MaximumWeeklyHours = 20 };
            var alternate = new FacultyEntity { EmployeeCode = "F2", Name = "Second Teacher", MaximumWeeklyHours = 20 };
            var offering = new CourseOfferingEntity { AcademicYear = currentYear, Section = section, Subject = subject, Faculty = primary, SecondFaculty = alternate, LectureHours = 1 };
            var oldOffering = new CourseOfferingEntity { AcademicYear = previousYear, Section = oldSection, Subject = subject, Faculty = primary, SecondFaculty = alternate, LectureHours = 1 };
            var mapping = new ProgramSemesterSubjectEntity { Branch = branch, Semester = semester, Subject = subject };
            var room = new RoomEntity { Name = "101", Building = new BuildingEntity { Name = "Main", Code = "MAIN" } };
            var period = new TimePeriodEntity { Day = "Monday", PeriodNumber = 1, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(10, 0) };
            db.AddRange(mapping,
                new ProgramSemesterSubjectEntity { Branch = branch, Semester = oldSemester, Subject = subject },
                new ProgramSemesterSubjectEntity { Branch = branch, Semester = semester, Subject = retainedSubject },
                new CourseOfferingEntity { AcademicYear = currentYear, Section = section, Subject = retainedSubject, Faculty = primary, SecondFaculty = alternate, LectureHours = 1 },
                new TimetableEntryEntity { CourseOffering = offering, Room = room, StartTimePeriod = period, Duration = 1, Source = "Generated" },
                new TimetableEntryEntity { CourseOffering = oldOffering, Room = room, StartTimePeriod = period, Duration = 1, Source = "Generated" });
            await db.SaveChangesAsync();
            var originalEntryIds = await db.TimetableEntries.AsNoTracking().Select(entry => entry.Id).ToListAsync();
            var assignments = new CourseAssignmentsViewModel(path);
            assignments.SelectedBranch = Assert.Single(assignments.Branches);
            assignments.SelectedSemester = Assert.Single(assignments.Semesters, item => item.Id == semester.Id);
            var curriculum = new ProgramSemesterSubjectViewModel(path);
            curriculum.SelectedDepartment = Assert.Single(curriculum.Departments);
            curriculum.SelectedProgram = Assert.Single(curriculum.Programs);
            curriculum.SelectedSemester = Assert.Single(curriculum.Semesters, item => item.Id == semester.Id);
            curriculum.SetAssignedSubjectSelection(curriculum.AssignedSubjects.Where(item => item.Id == mapping.Id));
            if (failRemoval)
                await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER RejectMappingRemoval BEFORE DELETE ON ProgramSemesterSubjects BEGIN SELECT RAISE(ABORT, 'simulated removal failure'); END;");
            curriculum.RemoveCommand.Execute(null);
            Assert.Equal(failRemoval, await db.ProgramSemesterSubjects.AsNoTracking().AnyAsync(item => item.Id == mapping.Id));
            Assert.Equal(failRemoval, (await db.CourseOfferings.AsNoTracking().SingleAsync(item => item.Id == offering.Id)).IsActive);
            Assert.True((await db.CourseOfferings.AsNoTracking().SingleAsync(item => item.Id == oldOffering.Id)).IsActive);
            Assert.Equal(originalEntryIds.Order(), (await db.TimetableEntries.Select(entry => entry.Id).ToListAsync()).Order());
            if (failRemoval)
            {
                Assert.Contains("Could not remove", curriculum.Message);
                return;
            }
            Assert.Contains("retired", curriculum.Message);
            Assert.Equal(retainedSubject.Id, Assert.Single(new PersistedTimetableProblemFactory(db).Create(currentYear.Id).Offerings).Subject.Id);
            assignments.SaveCommand.Execute(null);
            Assert.Contains("Curriculum subjects changed", assignments.Message);
            Assert.False((await db.CourseOfferings.AsNoTracking().SingleAsync(item => item.Id == offering.Id)).IsActive);

            curriculum.SetAvailableSubjectSelection(curriculum.AvailableSubjects.Where(item => item.Id == subject.Id));
            curriculum.AddCommand.Execute(null);
            Assert.StartsWith("Added", curriculum.Message);
            assignments.Refresh();
            assignments.SaveCommand.Execute(null);
            Assert.StartsWith("Saved", assignments.Message);
            Assert.True((await db.CourseOfferings.AsNoTracking().SingleAsync(item => item.Id == offering.Id)).IsActive);
            Assert.Equal(3, await db.CourseOfferings.CountAsync());
            Assert.Equal(originalEntryIds.Order(), (await db.TimetableEntries.Select(entry => entry.Id).ToListAsync()).Order());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task CurriculumSubjectsCanBeAddedAndRemovedInBatchesWithoutStaleSelection()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"curriculum-subjects-{Guid.NewGuid():N}", "test.db");
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        try
        {
            await ProjectDatabase.InitializeAsync(databasePath);
            Guid departmentId;
            Guid subjectOneId;
            Guid subjectTwoId;
            await using (var setup = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
            {
                var year = new AcademicYearEntity { Name = "Test year", IsActive = true };
                var department = new DepartmentEntity { Name = "Test department", Code = "TD" };
                var branch = new BranchEntity { Name = "Test branch", Code = "TB", Department = department };
                var semesterFour = new SemesterEntity
                {
                    Name = "Semester 4", Number = 4, Branch = branch, AcademicYear = year, IsActive = true
                };
                var semesterFive = new SemesterEntity
                {
                    Name = "Semester 5", Number = 5, Branch = branch, AcademicYear = year, IsActive = true
                };
                var subjectOne = new SubjectEntity { Code = "BE040001", Name = "Subject One" };
                var subjectTwo = new SubjectEntity { Code = "BE040002", Name = "Subject Two" };
                setup.AddRange(year, department, branch, semesterFour, semesterFive, subjectOne, subjectTwo);
                await setup.SaveChangesAsync();
                departmentId = department.Id;
                subjectOneId = subjectOne.Id;
                subjectTwoId = subjectTwo.Id;
            }

            var viewModel = new ProgramSemesterSubjectViewModel(databasePath);
            viewModel.SelectedDepartment = viewModel.Departments.Single(x => x.Id == departmentId);
            viewModel.SelectedProgram = Assert.Single(viewModel.Programs);
            viewModel.SelectedSemester = viewModel.Semesters.Single(x => x.Number == 4);

            viewModel.AddCommand.Execute(null);
            Assert.Contains("Select one or more available subjects", viewModel.Message);

            viewModel.SetAvailableSubjectSelection(viewModel.AvailableSubjects);
            Assert.Equal(2, viewModel.SelectedAvailableSubjects.Count);
            viewModel.AddCommand.Execute(null);
            Assert.Equal(2, viewModel.AssignedSubjects.Count);
            Assert.Empty(viewModel.AvailableSubjects);

            await using (var verify = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
                Assert.Equal(2, await verify.ProgramSemesterSubjects.CountAsync());

            viewModel.SetAvailableSubjectSelection(new[]
            {
                new SubjectEntity { Id = subjectOneId, Code = "BE040001", Name = "Subject One" },
                new SubjectEntity { Id = subjectTwoId, Code = "BE040002", Name = "Subject Two" }
            });
            viewModel.AddCommand.Execute(null);
            Assert.Contains("already assigned", viewModel.Message);
            await using (var verify = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
                Assert.Equal(2, await verify.ProgramSemesterSubjects.CountAsync());

            viewModel.SetAssignedSubjectSelection(viewModel.AssignedSubjects);
            Assert.Equal(2, viewModel.SelectedAssignedSubjects.Count);
            viewModel.RemoveCommand.Execute(null);
            Assert.Empty(viewModel.AssignedSubjects);
            await using (var verify = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
                Assert.Empty(await verify.ProgramSemesterSubjects.ToListAsync());

            viewModel.SetAvailableSubjectSelection(viewModel.AvailableSubjects.Take(1));
            viewModel.SelectedSemester = viewModel.Semesters.Single(x => x.Number == 5);
            Assert.Empty(viewModel.SelectedAvailableSubjects);
            Assert.Empty(viewModel.SelectedAssignedSubjects);
            viewModel.RemoveCommand.Execute(null);
            Assert.Contains("Select one or more assigned subjects", viewModel.Message);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            var directory = Path.GetDirectoryName(databasePath)!;
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }
}

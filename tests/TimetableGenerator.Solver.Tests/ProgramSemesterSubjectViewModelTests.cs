using Microsoft.EntityFrameworkCore;
using TimetableGenerator.App;
using TimetableGenerator.Data;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class ProgramSemesterSubjectViewModelTests
{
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

using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using TimetableGenerator.App;
using TimetableGenerator.Data;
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
}

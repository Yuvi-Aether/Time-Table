using TimetableGenerator.Core;
using TimetableGenerator.Solver;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class TimetableSolverTests
{
    [Fact]
    public void DemoProblemProducesAValidConflictFreeTimetable()
    {
        var problem = DemoProblemFactory.Create();
        var result = TimetableSolver.Solve(problem);

        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible);
        Assert.True(result.Validation.IsValid, string.Join(Environment.NewLine, result.Validation.Issues));
        Assert.Equal(problem.Offerings.Sum(x => x.LectureHours + x.LabHours + x.TutorialHours), result.Entries.Sum(x => x.Duration));
    }

    [Fact]
    public void ValidatorDetectsFacultyOverlap()
    {
        var problem = DemoProblemFactory.Create();
        var offering = problem.Offerings[0];
        var room = problem.Rooms.First(x => !x.IsLab);
        var start = problem.Periods[0];
        var duplicate = new[]
        {
            new TimetableEntry(Guid.NewGuid(), offering, room, start, 1, SessionType.Lecture),
            new TimetableEntry(Guid.NewGuid(), offering, problem.Rooms.Last(x => !x.IsLab), start, 1, SessionType.Lecture)
        };

        var validation = SolutionValidator.Validate(problem, duplicate);

        Assert.Contains(validation.Issues, x => x.Code == "faculty-conflict");
    }

    [Fact]
    public void SolverReportsMissingCompatibleLab()
    {
        var source = DemoProblemFactory.Create();
        var impossible = new TimetableProblem { Faculty = source.Faculty, Rooms = source.Rooms.Where(x => !x.IsLab).ToList(), Periods = source.Periods, Offerings = source.Offerings, FacultyAvailability = source.FacultyAvailability };

        var result = TimetableSolver.Solve(impossible);

        Assert.Equal(GenerationStatus.Infeasible, result.Status);
        Assert.NotEmpty(result.Diagnostics);
    }
}

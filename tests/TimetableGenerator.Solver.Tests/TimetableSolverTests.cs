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

    [Fact]
    public void LockedSlotRuleForcesTheSubjectSectionAndFacultyIntoTheSelectedPeriod()
    {
        var source = DemoProblemFactory.Create();
        var offering = source.Offerings[0] with { LectureHours = 1, LabHours = 0, TutorialHours = 0 };
        var faculty = source.Faculty.First(x => x.Id != offering.Faculty.Id);
        var period = source.Periods.First(x => !x.IsBreak);
        var problem = new TimetableProblem
        {
            Faculty = source.Faculty,
            Rooms = source.Rooms,
            Periods = source.Periods,
            Offerings = [offering],
            TimeSlotRules = [new TimeSlotRule(period.Id, offering.Subject.Id, offering.Section.Id, faculty.Id, true)]
        };

        var result = TimetableSolver.Solve(problem);

        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible, string.Join(Environment.NewLine, result.Diagnostics));
        var scheduled = Assert.Single(result.Entries);
        Assert.Equal(period.Id, scheduled.StartPeriod.Id);
        Assert.Equal(faculty.Id, scheduled.Faculty.Id);
    }
}

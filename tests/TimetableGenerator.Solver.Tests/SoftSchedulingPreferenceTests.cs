using TimetableGenerator.Core;
using TimetableGenerator.Solver;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class SoftSchedulingPreferenceTests
{
    [Theory]
    [InlineData("faculty", AvailabilityType.Avoid)]
    [InlineData("faculty", AvailabilityType.Preferred)]
    [InlineData("room", AvailabilityType.Avoid)]
    [InlineData("room", AvailabilityType.Preferred)]
    [InlineData("section", AvailabilityType.Avoid)]
    [InlineData("section", AvailabilityType.Preferred)]
    public void AvailabilityPreferencesInfluencePlacement(string resource, AvailabilityType type)
    {
        var faculty = new Faculty(Guid.NewGuid(), "F1", "Teacher", 0, 10, 20);
        var room = new Room(Guid.NewGuid(), "101", RoomType.Classroom, false);
        var offering = new CourseOffering(Guid.NewGuid(), new Subject(Guid.NewGuid(), "S1", "Subject", 1, false),
            new Section(Guid.NewGuid(), "A"), faculty, 1, 0, 0);
        var periods = Enumerable.Range(1, 2).Select(number =>
            new TimePeriod(Guid.NewGuid(), "Monday", number, new TimeOnly(8 + number, 0), new TimeOnly(9 + number, 0))).ToArray();
        var resourceId = resource switch { "faculty" => faculty.Id, "room" => room.Id, _ => offering.Section.Id };
        var preference = new Availability(resourceId, periods[type == AvailabilityType.Avoid ? 0 : 1].Id, type);
        var problem = new TimetableProblem
        {
            Faculty = [faculty], Rooms = [room], Offerings = [offering], Periods = periods,
            FacultyAvailability = resource == "faculty" ? [preference] : [],
            RoomAvailability = resource == "room" ? [preference] : [],
            SectionAvailability = resource == "section" ? [preference] : []
        };
        var result = TimetableSolver.Solve(problem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));
        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible);
        Assert.Equal(periods[1].Id, Assert.Single(result.Entries).StartPeriod.Id);
        Assert.Equal(faculty.Id, result.Entries[0].Faculty?.Id);
    }

    [Fact]
    public void ASoftSubjectRuleAllowsParallelLabsForDifferentBatches()
    {
        var subject = new Subject(Guid.NewGuid(), "L1", "Lab", 2, true);
        var section = new Section(Guid.NewGuid(), "A");
        var offering = new CourseOffering(Guid.NewGuid(), subject, section, null, 0, 2, 0);
        var first = new LabBatch(Guid.NewGuid(), section.Id, "A1");
        var second = new LabBatch(Guid.NewGuid(), section.Id, "A2");
        var periods = Enumerable.Range(1, 2).Select(number =>
            new TimePeriod(Guid.NewGuid(), "Monday", number, new TimeOnly(8 + number, 0), new TimeOnly(9 + number, 0))).ToArray();
        var problem = new TimetableProblem
        {
            Faculty = [], Offerings = [offering], Periods = periods,
            Rooms = [new Room(Guid.NewGuid(), "Lab 1", RoomType.ComputerLab, true), new Room(Guid.NewGuid(), "Lab 2", RoomType.ComputerLab, true)],
            BatchLabOfferings = [new BatchLabOffering(offering.Id, first, 2), new BatchLabOffering(offering.Id, second, 2)],
            TimeSlotRules = [new TimeSlotRule(periods[0].Id, subject.Id, section.Id, null, false)]
        };
        var result = TimetableSolver.Solve(problem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));
        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible);
        Assert.Equal(2, result.Entries.Count);
        Assert.All(result.Entries, entry => Assert.Equal(periods[0].Id, entry.StartPeriod.Id));
    }

    [Fact]
    public void ASoftFacultyRulePrefersThatTeacherAtTheRequestedTime()
    {
        var first = new Faculty(Guid.NewGuid(), "F1", "First Teacher", 0, 10, 20);
        var second = new Faculty(Guid.NewGuid(), "F2", "Second Teacher", 0, 10, 20);
        var offering = new CourseOffering(Guid.NewGuid(), new Subject(Guid.NewGuid(), "S1", "Subject", 1, false),
            new Section(Guid.NewGuid(), "A"), first, 1, 0, 0, second);
        var periods = Enumerable.Range(1, 2).Select(number =>
            new TimePeriod(Guid.NewGuid(), "Monday", number, new TimeOnly(8 + number, 0), new TimeOnly(9 + number, 0))).ToArray();
        var problem = new TimetableProblem
        {
            Faculty = [first, second], Rooms = [new Room(Guid.NewGuid(), "101", RoomType.Classroom, false)],
            Periods = periods, Offerings = [offering],
            FacultyOfferingEligibilities = [new(first.Id, offering.Id, 1), new(second.Id, offering.Id, 1)],
            TimeSlotRules = [new TimeSlotRule(periods[1].Id, offering.Subject.Id, offering.Section.Id, second.Id, false)]
        };
        var result = TimetableSolver.Solve(problem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));
        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible);
        Assert.Equal(periods[1].Id, Assert.Single(result.Entries).StartPeriod.Id);
        Assert.Equal(second.Id, result.Entries[0].Faculty?.Id);
    }
}

using TimetableGenerator.Core;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class FacultyConflictDetectorTests
{
    [Fact]
    public void HighlightsEveryEntryInAllOverlappingIntervalsButNotOtherDaysOrAdjacentSlots()
    {
        var faculty = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var third = Guid.NewGuid();
        var adjacent = Guid.NewGuid();
        var otherDay = Guid.NewGuid();

        var conflicts = FacultyConflictDetector.FindConflictingEntryIds(
        [
            new(first, faculty, "Monday", new TimeOnly(9, 0), new TimeOnly(10, 0)),
            new(second, faculty, "Monday", new TimeOnly(9, 30), new TimeOnly(10, 30)),
            new(third, faculty, "Monday", new TimeOnly(10, 0), new TimeOnly(11, 0)),
            new(adjacent, faculty, "Monday", new TimeOnly(11, 0), new TimeOnly(12, 0)),
            new(otherDay, faculty, "Tuesday", new TimeOnly(9, 0), new TimeOnly(10, 0))
        ]);

        Assert.Equal(new HashSet<Guid> { first, second, third }, conflicts);
    }
}

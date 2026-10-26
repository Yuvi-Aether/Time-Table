namespace TimetableGenerator.Core;

public sealed record FacultyScheduleInterval(Guid EntryId, Guid FacultyId, string Day, TimeOnly Start, TimeOnly End);

/// <summary>Finds all post-solver timetable entries whose assigned faculty overlaps in time.</summary>
public static class FacultyConflictDetector
{
    public static IReadOnlySet<Guid> FindConflictingEntryIds(IEnumerable<FacultyScheduleInterval> assignments)
    {
        var conflicting = new HashSet<Guid>();
        foreach (var group in assignments
                     .Where(x => x.Start < x.End)
                     .GroupBy(x => (x.FacultyId, x.Day)))
        {
            var intervals = group.OrderBy(x => x.Start).ThenBy(x => x.End).ToArray();
            for (var left = 0; left < intervals.Length; left++)
            for (var right = left + 1; right < intervals.Length && intervals[right].Start < intervals[left].End; right++)
            {
                if (intervals[left].EntryId == intervals[right].EntryId || intervals[left].End <= intervals[right].Start) continue;
                conflicting.Add(intervals[left].EntryId);
                conflicting.Add(intervals[right].EntryId);
            }
        }
        return conflicting;
    }
}

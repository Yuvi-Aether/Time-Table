namespace TimetableGenerator.Core;

public sealed record RoomScheduleInterval(
    Guid EntryId,
    Guid RoomId,
    Guid SectionId,
    Guid SubjectId,
    SessionType SessionType,
    string Day,
    TimeOnly Start,
    TimeOnly End,
    bool AllowCombinedLab);

public static class RoomScheduleConflictDetector
{
    public static IReadOnlySet<Guid> FindConflictingEntryIds(IEnumerable<RoomScheduleInterval> assignments)
    {
        var conflicting = new HashSet<Guid>();
        foreach (var group in assignments
                     .Where(x => x.Start < x.End)
                     .GroupBy(x => (x.RoomId, Day: x.Day.ToUpperInvariant())))
        {
            var intervals = group.OrderBy(x => x.Start).ThenBy(x => x.End).ToArray();
            for (var left = 0; left < intervals.Length; left++)
            for (var right = left + 1; right < intervals.Length && intervals[right].Start < intervals[left].End; right++)
            {
                if (intervals[left].EntryId == intervals[right].EntryId || intervals[left].End <= intervals[right].Start)
                    continue;
                if (IsCombinedLab(intervals[left], intervals[right])) continue;
                conflicting.Add(intervals[left].EntryId);
                conflicting.Add(intervals[right].EntryId);
            }
        }

        return conflicting;
    }

    private static bool IsCombinedLab(RoomScheduleInterval left, RoomScheduleInterval right) =>
        left.AllowCombinedLab && right.AllowCombinedLab &&
        left.SessionType == SessionType.Lab && right.SessionType == SessionType.Lab &&
        left.SubjectId == right.SubjectId && left.SectionId != right.SectionId &&
        left.Start == right.Start && left.End == right.End;
}

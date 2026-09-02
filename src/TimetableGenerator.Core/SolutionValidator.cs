namespace TimetableGenerator.Core;

/// <summary>Checks a timetable independently of the scheduling engine.</summary>
public sealed class SolutionValidator
{
    public static ValidationResult Validate(TimetableProblem problem, IReadOnlyList<TimetableEntry> entries)
    {
        var result = new ValidationResult();
        var periods = problem.Periods.ToDictionary(x => x.Id);
        foreach (var entry in entries)
        {
            var occupied = OccupiedPeriodIds(entry, problem.Periods).ToList();
            if (occupied.Count != entry.Duration)
                result.Error("duration", $"{entry.Subject.Code} does not occupy {entry.Duration} consecutive usable periods.");
            if (entry.Room.Capacity < entry.Section.Capacity)
                result.Error("capacity", $"{entry.Room.Name} is too small for {entry.Section.Name}.");
            if (!IsCompatible(entry))
                result.Error("room-type", $"{entry.Room.Name} is incompatible with {entry.Subject.Code}.");
            CheckAvailability(result, problem.FacultyAvailability, entry.Faculty.Id, occupied, "faculty", entry.Subject.Code);
            CheckAvailability(result, problem.RoomAvailability, entry.Room.Id, occupied, "room", entry.Subject.Code);
            CheckAvailability(result, problem.SectionAvailability, entry.Section.Id, occupied, "section", entry.Subject.Code);
        }
        CheckConflicts(result, entries, problem.Periods, x => x.Faculty.Id, "faculty");
        CheckConflicts(result, entries, problem.Periods, x => x.Section.Id, "section");
        CheckConflicts(result, entries, problem.Periods, x => x.Room.Id, "room");
        CheckRequiredHours(result, problem.Offerings, entries);
        CheckLocks(result, problem.LockedEntries, entries);
        foreach (var faculty in problem.Faculty.Where(x => x.IsActive))
        {
            var hours = WorkloadCalculator.WeeklyHours(faculty, entries);
            if (hours > faculty.MaximumWeeklyHours) result.Error("maximum-load", $"{faculty.Name} has {hours} hours, over their maximum of {faculty.MaximumWeeklyHours}.");
            if (hours < faculty.MinimumWeeklyHours) result.Warning("minimum-load", $"{faculty.Name} has {hours} hours, below their minimum of {faculty.MinimumWeeklyHours}.");
        }
        return result;
    }

    public static bool IsCompatible(TimetableEntry entry) => entry.SessionType != SessionType.Lab
        ? !entry.Room.IsLab
        : entry.Room.IsLab && (entry.Subject.RequiredRoomType is null || entry.Room.Type == entry.Subject.RequiredRoomType);

    public static IEnumerable<Guid> OccupiedPeriodIds(TimetableEntry entry, IReadOnlyList<TimePeriod> periods)
    {
        var sorted = periods.Where(x => x.Day == entry.StartPeriod.Day).OrderBy(x => x.PeriodNumber).ToList();
        var index = sorted.FindIndex(x => x.Id == entry.StartPeriod.Id);
        if (index < 0 || index + entry.Duration > sorted.Count) return [];
        var occupied = sorted.Skip(index).Take(entry.Duration).ToList();
        return occupied.Any(x => x.IsBreak) || occupied.Select(x => x.PeriodNumber).Distinct().Count() != entry.Duration ? [] : occupied.Select(x => x.Id);
    }

    private static void CheckAvailability(ValidationResult result, IEnumerable<Availability> availability, Guid resourceId, IEnumerable<Guid> periods, string resource, string subject)
    {
        var unavailable = availability.Where(x => x.ResourceId == resourceId && x.Type == AvailabilityType.Unavailable).Select(x => x.TimePeriodId).ToHashSet();
        if (periods.Any(unavailable.Contains)) result.Error($"{resource}-availability", $"{subject} is scheduled during an unavailable {resource} period.");
    }

    private static void CheckConflicts(ValidationResult result, IEnumerable<TimetableEntry> entries, IReadOnlyList<TimePeriod> periods, Func<TimetableEntry, Guid> key, string type)
    {
        var clashes = entries.SelectMany(e => OccupiedPeriodIds(e, periods).Select(p => (Key: key(e), Period: p, Entry: e))).GroupBy(x => (x.Key, x.Period)).Where(x => x.Count() > 1);
        foreach (var clash in clashes) result.Error($"{type}-conflict", $"{type} conflict at period {clash.Key.Period} involving {string.Join(", ", clash.Select(x => x.Entry.Subject.Code))}.");
    }

    private static void CheckRequiredHours(ValidationResult result, IEnumerable<CourseOffering> offerings, IEnumerable<TimetableEntry> entries)
    {
        foreach (var offering in offerings)
        foreach (var pair in new[] { (SessionType.Lecture, offering.LectureHours), (SessionType.Lab, offering.LabHours), (SessionType.Tutorial, offering.TutorialHours) })
        {
            var actual = entries.Where(x => x.Offering.Id == offering.Id && x.SessionType == pair.Item1).Sum(x => x.Duration);
            if (actual != pair.Item2) result.Error("required-hours", $"{offering.Subject.Code} for {offering.Section.Name}: expected {pair.Item2} {pair.Item1} hours but found {actual}.");
        }
    }

    private static void CheckLocks(ValidationResult result, IEnumerable<TimetableEntry> locks, IEnumerable<TimetableEntry> entries)
    {
        foreach (var locked in locks.Where(x => x.IsLocked))
        {
            var retained = entries.Any(x => x.Offering.Id == locked.Offering.Id && x.SessionType == locked.SessionType && x.Room.Id == locked.Room.Id && x.StartPeriod.Id == locked.StartPeriod.Id && x.Duration == locked.Duration);
            if (!retained) result.Error("locked-entry", $"Locked {locked.Subject.Code} entry was not preserved.");
        }
    }
}

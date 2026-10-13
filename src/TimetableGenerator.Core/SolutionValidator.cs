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
            if (entry.Duration < 1)
                result.Error("duration", $"{entry.Subject.Code} must occupy at least one period.");
            var occupied = OccupiedPeriodIds(entry, problem.Periods).ToList();
            if (occupied.Count != entry.Duration)
                result.Error("duration", $"{entry.Subject.Code} does not occupy {entry.Duration} consecutive usable periods.");
            var requiredCapacity = entry.AttendingBatches.Count > 0
                ? entry.AttendingBatches.Sum(x => x.Capacity)
                : entry.CoveredOfferings.Select(x => x.Section).DistinctBy(x => x.Id).Sum(x => x.Capacity);
            if (entry.Room.Capacity < requiredCapacity)
                result.Error("capacity", $"{entry.Room.Name} is too small for the combined class.");
            foreach (var batch in entry.AttendingBatches.Where(x => entry.CoveredOfferings.All(o => o.Section.Id != x.SectionId)))
                result.Error("batch-section", $"Batch {batch.Name} does not belong to the scheduled section.");
            if (!IsCompatible(entry))
                result.Error("room-type", $"{entry.Room.Name} is incompatible with {entry.Subject.Code}.");
            foreach (var faculty in entry.FacultyMembers)
                CheckAvailability(result, problem.FacultyAvailability, faculty.Id, occupied, "faculty", entry.Subject.Code);
            CheckAvailability(result, problem.RoomAvailability, entry.Room.Id, occupied, "room", entry.Subject.Code);
            foreach (var section in entry.CoveredOfferings.Select(x => x.Section).DistinctBy(x => x.Id))
                CheckAvailability(result, problem.SectionAvailability, section.Id, occupied, "section", entry.Subject.Code);
        }
        CheckFacultyConflicts(result, entries, problem.Periods);
        CheckSectionConflicts(result, entries, problem.Periods);
        CheckConflicts(result, entries, problem.Periods, x => x.Room.Id, "room");
        CheckRequiredHours(result, problem, entries);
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
        if (entry.Duration < 1) return [];
        var sorted = periods.Where(x => x.Day == entry.StartPeriod.Day).OrderBy(x => x.PeriodNumber).ToList();
        var index = sorted.FindIndex(x => x.Id == entry.StartPeriod.Id);
        if (index < 0 || index + entry.Duration > sorted.Count) return [];
        var occupied = sorted.Skip(index).Take(entry.Duration).ToList();
        if (occupied.Any(x => x.IsBreak) || occupied.Zip(occupied.Skip(1), (a, b) => b.PeriodNumber == a.PeriodNumber + 1).Any(x => !x)) return [];
        return occupied.Select(x => x.Id);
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

    private static void CheckFacultyConflicts(ValidationResult result, IEnumerable<TimetableEntry> entries, IReadOnlyList<TimePeriod> periods)
    {
        var clashes = entries.SelectMany(entry => entry.FacultyMembers.SelectMany(faculty =>
                OccupiedPeriodIds(entry, periods).Select(period => (Faculty: faculty.Id, Period: period, Entry: entry))))
            .GroupBy(x => (x.Faculty, x.Period)).Where(x => x.Count() > 1);
        foreach (var clash in clashes)
            result.Error("faculty-conflict", $"Faculty conflict at period {clash.Key.Period} involving {string.Join(", ", clash.Select(x => x.Entry.Subject.Code))}.");
    }

    private static void CheckSectionConflicts(ValidationResult result, IEnumerable<TimetableEntry> entries, IReadOnlyList<TimePeriod> periods)
    {
        var clashes = entries.SelectMany(e => e.CoveredOfferings.SelectMany(o => OccupiedPeriodIds(e, periods).Select(p => (Entry: e, SectionId: o.Section.Id, Period: p))))
            .GroupBy(x => (x.SectionId, x.Period))
            .SelectMany(slotGroup =>
            {
                var items = slotGroup.ToList();
                return from i in Enumerable.Range(0, items.Count)
                       from j in Enumerable.Range(i + 1, items.Count - i - 1)
                       let left = items[i].Entry
                       let right = items[j].Entry
                       where left.AttendingBatches.Count == 0 || right.AttendingBatches.Count == 0 || left.AttendingBatches.Any(a => right.AttendingBatches.Any(b => a.Id == b.Id))
                       select (slotGroup.Key.Period, Left: left, Right: right);
            });
        foreach (var clash in clashes)
            result.Error("section-conflict", $"Section conflict at period {clash.Period} involving {clash.Left.Subject.Code} and {clash.Right.Subject.Code}.");
    }

    private static void CheckRequiredHours(ValidationResult result, TimetableProblem problem, IEnumerable<TimetableEntry> entries)
    {
        foreach (var offering in problem.Offerings)
        foreach (var pair in new[] { (SessionType.Lecture, offering.LectureHours), (SessionType.Lab, problem.BatchLabOfferings.Any(x => x.CourseOfferingId == offering.Id) ? 0 : offering.LabHours), (SessionType.Tutorial, offering.TutorialHours) })
        {
            var actual = entries.Where(x => x.CoveredOfferings.Any(o => o.Id == offering.Id) && x.SessionType == pair.Item1 && (pair.Item1 != SessionType.Lab || x.AttendingBatches.Count == 0)).Sum(x => x.Duration);
            if (actual != pair.Item2) result.Error("required-hours", $"{offering.Subject.Code} for {offering.Section.Name}: expected {pair.Item2} {pair.Item1} hours but found {actual}.");
        }
        foreach (var batchOffering in problem.BatchLabOfferings)
        {
            var actual = entries.Where(x => x.CoveredOfferings.Any(o => o.Id == batchOffering.CourseOfferingId) && x.AttendingBatches.Any(b => b.Id == batchOffering.Batch.Id) && x.SessionType == SessionType.Lab).Sum(x => x.Duration);
            var course = problem.Offerings.FirstOrDefault(x => x.Id == batchOffering.CourseOfferingId);
            if (course == null || actual != batchOffering.LabHours)
                result.Error("required-hours", $"{course?.Subject.Code ?? batchOffering.CourseOfferingId.ToString()} for batch {batchOffering.Batch.Name}: expected {batchOffering.LabHours} lab hours but found {actual}.");
        }
    }

    private static void CheckLocks(ValidationResult result, IEnumerable<TimetableEntry> locks, IEnumerable<TimetableEntry> entries)
    {
        foreach (var locked in locks.Where(x => x.IsLocked))
        {
            var lockedFacultyIds = locked.FacultyMembers.Select(x => x.Id).ToHashSet();
            var retained = entries.Any(x => x.CoveredOfferings.Any(o => o.Id == locked.Offering.Id) && x.SessionType == locked.SessionType && x.Room.Id == locked.Room.Id && x.StartPeriod.Id == locked.StartPeriod.Id && x.Duration == locked.Duration && x.FacultyMembers.Select(f => f.Id).ToHashSet().SetEquals(lockedFacultyIds) && x.AttendingBatches.Select(b => b.Id).ToHashSet().SetEquals(locked.AttendingBatches.Select(b => b.Id)));
            if (!retained) result.Error("locked-entry", $"Locked {locked.Subject.Code} entry was not preserved.");
        }
    }
}

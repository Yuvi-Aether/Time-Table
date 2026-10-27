namespace TimetableGenerator.Core;

/// <summary>Checks a timetable independently of the scheduling engine.</summary>
public sealed class SolutionValidator
{
    public const int MaximumBatchesPerLabSession = 2;

    public static ValidationResult Validate(TimetableProblem problem, IReadOnlyList<TimetableEntry> entries)
    {
        var result = new ValidationResult();
        var periods = problem.Periods.ToDictionary(x => x.Id);
        foreach (var entry in entries)
        {
            if (entry.Duration < 1)
                result.Error("duration", $"{entry.Subject.Code} must occupy at least one period.");
            if (entry.SessionType == SessionType.Lab && entry.AttendingBatches.Count > MaximumBatchesPerLabSession)
                result.Error("lab-batch-limit", $"{entry.Subject.Code} lab sessions can combine at most {MaximumBatchesPerLabSession} batches.");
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
            CheckAvailability(result, problem.RoomAvailability, entry.Room.Id, occupied, "room", entry.Subject.Code);
            foreach (var section in entry.CoveredOfferings.Select(x => x.Section).DistinctBy(x => x.Id))
                CheckAvailability(result, problem.SectionAvailability, section.Id, occupied, "section", entry.Subject.Code);
        }
        CheckFacultyConflicts(result, entries, problem.Periods);
        CheckFacultyAvailability(result, problem, entries);
        CheckFacultyQualifications(result, problem, entries);
        CheckFacultyMaximumHours(result, problem, entries);
        CheckSectionConflicts(result, entries, problem.Periods);
        CheckConflicts(result, entries, problem.Periods, x => x.Room.Id, "room");
        CheckRequiredHours(result, problem, entries);
        CheckLocks(result, problem.LockedEntries, entries);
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

    private static void CheckFacultyAvailability(ValidationResult result, TimetableProblem problem, IEnumerable<TimetableEntry> entries)
    {
        foreach (var entry in entries.Where(x => x.Faculty is not null))
        {
            var occupied = OccupiedPeriodIds(entry, problem.Periods).ToHashSet();
            var unavailable = problem.FacultyAvailability.Where(x => x.ResourceId == entry.Faculty!.Id && x.Type == AvailabilityType.Unavailable)
                .Select(x => x.TimePeriodId).ToHashSet();
            if (occupied.Overlaps(unavailable))
                result.Error("faculty-availability", $"{entry.Subject.Code} is scheduled during an unavailable faculty period for {entry.Faculty!.Name}.");
        }
    }

    private static void CheckFacultyQualifications(ValidationResult result, TimetableProblem problem, IEnumerable<TimetableEntry> entries)
    {
        var facultyById = problem.Faculty.ToDictionary(x => x.Id);
        foreach (var entry in entries.Where(x => x.Faculty is not null))
        {
            var faculty = entry.Faculty!;
            if (!facultyById.TryGetValue(faculty.Id, out var configuredFaculty) || !configuredFaculty.IsActive)
            {
                result.Error("faculty-inactive", $"{entry.Subject.Code} is assigned to inactive or unconfigured faculty {faculty.Name}.");
                continue;
            }

            var eligibleForAllOfferings = entry.CoveredOfferings.All(offering =>
                problem.FacultyOfferingEligibilities.Any(x => x.FacultyId == faculty.Id && x.CourseOfferingId == offering.Id) ||
                (!problem.EnforceFacultyQualifications &&
                    (offering.Faculty?.Id == faculty.Id || offering.CoFaculty?.Id == faculty.Id)));
            var explicitlyAssigned = problem.TimeSlotRules.Any(rule => rule.IsLocked && rule.FacultyId == faculty.Id &&
                rule.TimePeriodId == entry.StartPeriod.Id && rule.SubjectId == entry.Subject.Id &&
                entry.CoveredOfferings.Any(offering => offering.Section.Id == rule.SectionId));
            if (!eligibleForAllOfferings && !explicitlyAssigned)
                result.Error("faculty-qualification", $"{faculty.Name} is not qualified for {entry.Subject.Code}.");
        }
    }

    private static void CheckFacultyMaximumHours(ValidationResult result, TimetableProblem problem, IEnumerable<TimetableEntry> entries)
    {
        var assignedHours = entries.Where(x => x.Faculty is not null)
            .GroupBy(x => x.Faculty!.Id)
            .ToDictionary(x => x.Key, x => x.Sum(entry => entry.Duration));
        foreach (var faculty in problem.Faculty.Where(x => assignedHours.ContainsKey(x.Id)))
            if (assignedHours[faculty.Id] > faculty.MaximumWeeklyHours)
                result.Error("faculty-maximum-hours", $"{faculty.Name} is assigned {assignedHours[faculty.Id]} weekly hours, above the maximum of {faculty.MaximumWeeklyHours}.");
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
            var retained = entries.Any(x => x.CoveredOfferings.Any(o => o.Id == locked.Offering.Id) && x.SessionType == locked.SessionType && x.Room.Id == locked.Room.Id && x.StartPeriod.Id == locked.StartPeriod.Id && x.Duration == locked.Duration &&
                (locked.AttendingBatches.Count == 0 && locked.SessionType == SessionType.Lab || x.AttendingBatches.Select(b => b.Id).ToHashSet().SetEquals(locked.AttendingBatches.Select(b => b.Id))));
            if (!retained) result.Error("locked-entry", $"Locked {locked.Subject.Code} entry was not preserved.");
        }
    }
}

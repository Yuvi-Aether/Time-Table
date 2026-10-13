using Google.OrTools.Sat;
using TimetableGenerator.Core;

namespace TimetableGenerator.Solver;

public enum GenerationStatus { Optimal, Feasible, Infeasible, TimedOut, Invalid }
public sealed record SolverSettings(double MaximumSolveSeconds = 120, int RandomSeed = 42, int Workers = 4, int PreferredPeriodWeight = 10, int AvoidPeriodWeight = 10, int PreferredLectureRoomWeight = 10, int PreferredLabRoomZoneWeight = 10);
public sealed class SolverResult
{
    public required GenerationStatus Status { get; init; }
    public required IReadOnlyList<TimetableEntry> Entries { get; init; }
    public required ValidationResult Validation { get; init; }
    public IReadOnlyList<string> Diagnostics { get; init; } = [];
    public double ObjectiveValue { get; init; }
}

/// <summary>Creates a conflict-free timetable with CP-SAT; it is deliberately independent of the UI.</summary>
public sealed class TimetableSolver
{
    public static SolverResult Solve(TimetableProblem problem, SolverSettings? settings = null, CancellationToken cancellationToken = default)
    {
        settings ??= new SolverSettings();
        var diagnostics = Preflight(problem);
        if (diagnostics.Count > 0) return Failure(diagnostics);

        var model = new CpModel();
        var sessions = BuildSessions(problem);
        if (sessions.Any(x => x.Candidates.Count == 0))
            return Failure(sessions.Where(x => x.Candidates.Count == 0).Select(x => $"No eligible placement for {x.Subject.Code} ({x.SessionType}){(x.Batches.Count == 0 ? "" : $" batch {string.Join(" + ", x.Batches.Select(b => b.Name))}")}.").ToList());

        var all = new List<Candidate>();
        foreach (var session in sessions)
        {
            foreach (var placement in session.Candidates)
            {
                var candidate = new Candidate(placement) { Variable = model.NewBoolVar($"s{session.Number}_c{all.Count}") };
                session.Variables.Add(candidate);
                all.Add(candidate);
            }
            model.Add(LinearExpr.Sum(session.Variables.Select(x => x.Variable)) == 1);
        }
        AddFacultyConflicts(model, all);
        AddSectionConflicts(model, all);
        AddBatchConflicts(model, all);
        AddResourceConflicts(model, all, x => x.Entry.Room.Id);
        AddWorkloadMaximums(model, all, problem.Faculty);

        foreach (var locked in problem.LockedEntries.Where(x => x.IsLocked))
        {
            var matches = all.Where(x => MatchesLock(x.Entry, locked)).Select(x => x.Variable).ToList();
            if (matches.Count == 0) return Failure([$"Locked {locked.Subject.Code} placement has no eligible candidate."]);
            model.Add(LinearExpr.Sum(matches) == 1);
        }
        foreach (var rule in problem.TimeSlotRules.Where(x => x.IsLocked))
        {
            var lockedCandidates = all.Where(x => x.Entry.StartPeriod.Id == rule.TimePeriodId &&
                x.Entry.Subject.Id == rule.SubjectId && x.Entry.CoveredOfferings.Any(o => o.Section.Id == rule.SectionId) && x.Entry.FacultyMembers.Any(f => f.Id == rule.FacultyId))
                .Select(x => x.Variable).ToList();
            if (lockedCandidates.Count == 0) return Failure([$"Locked time-slot rule for subject {rule.SubjectId} has no eligible session at period {rule.TimePeriodId}."]);
            model.Add(LinearExpr.Sum(lockedCandidates) == 1);
        }

        AddPreferenceObjective(model, all, problem.FacultyAvailability, problem.TimeSlotRules, problem.PreferredLectureRoomBySection, problem.PreferredLabRoomPrefixBySection, settings);
        // Search workers multiply memory use; keep automatic mode single-worker by default.
        var workers = settings.Workers > 0 ? settings.Workers : 1;
        var solver = new CpSolver { StringParameters = $"max_time_in_seconds:{settings.MaximumSolveSeconds} num_search_workers:{workers} random_seed:{settings.RandomSeed}" };
        cancellationToken.ThrowIfCancellationRequested();
        var status = solver.Solve(model);
        if (status is not (CpSolverStatus.Optimal or CpSolverStatus.Feasible))
        {
            if (status == CpSolverStatus.Infeasible)
                return Failure(["The supplied requirements cannot be scheduled together. Relax availability, rooms, locked entries, or maximum loads."]);
            if (status == CpSolverStatus.Unknown)
                return Failure(["The solver reached its time limit before finding a timetable. Reduce constraints or increase the solve time limit."] , GenerationStatus.TimedOut);
            return Failure([$"The solver could not process the model ({status}). {solver.ResponseStats()}"] , GenerationStatus.Invalid);
        }

        var selected = all.Where(x => solver.Value(x.Variable) == 1).Select(x => x.Entry).ToList();
        var entries = selected.Select(entry =>
        {
            var lockEntry = problem.LockedEntries.FirstOrDefault(x => x.IsLocked && MatchesLock(entry, x));
            return lockEntry == null ? entry : entry with { Id = lockEntry.Id, IsLocked = true, Source = lockEntry.Source };
        }).ToList();
        var validation = SolutionValidator.Validate(problem, entries);
        return new SolverResult
        {
            Status = validation.IsValid ? (status == CpSolverStatus.Optimal ? GenerationStatus.Optimal : GenerationStatus.Feasible) : GenerationStatus.Invalid,
            Entries = entries,
            Validation = validation,
            Diagnostics = validation.Issues.Where(x => !x.IsError).Select(x => x.Message).ToList(),
            ObjectiveValue = solver.ObjectiveValue
        };
    }

    private static SolverResult Failure(IReadOnlyList<string> diagnostics, GenerationStatus status = GenerationStatus.Infeasible) => new()
    {
        Status = status, Entries = [], Validation = new ValidationResult(), Diagnostics = diagnostics
    };

    private static List<string> Preflight(TimetableProblem problem)
    {
        var messages = new List<string>();
        if (problem.Periods.Count == 0) messages.Add("At least one time period is required.");
        if (problem.Periods.Select(x => x.Id).Distinct().Count() != problem.Periods.Count) messages.Add("Time periods must have unique IDs.");
        if (problem.Periods.GroupBy(x => (x.Day, x.PeriodNumber)).Any(x => x.Count() > 1)) messages.Add("Time periods must have unique day and period numbers.");
        if (problem.Periods.Any(x => x.PeriodNumber < 1 || x.StartTime >= x.EndTime)) messages.Add("Every time period must have a positive period number and an end time later than its start time.");
        if (problem.Rooms.GroupBy(x => x.Id).Any(x => x.Count() > 1)) messages.Add("Room IDs must be unique.");
        if (problem.Faculty.GroupBy(x => x.Id).Any(x => x.Count() > 1)) messages.Add("Faculty IDs must be unique.");
        if (problem.Offerings.GroupBy(x => x.Id).Any(x => x.Count() > 1)) messages.Add("Course offering IDs must be unique.");

        foreach (var offering in problem.Offerings)
        {
            if (!offering.Faculty.IsActive || !offering.Section.IsActive) messages.Add($"{offering.Subject.Code} references an inactive faculty member or section.");
            if (!problem.Faculty.Any(x => x.Id == offering.Faculty.Id)) messages.Add($"{offering.Subject.Code} references faculty missing from the active faculty list.");
            if (offering.CoFaculty is { } coFaculty && (!coFaculty.IsActive || !problem.Faculty.Any(x => x.Id == coFaculty.Id))) messages.Add($"{offering.Subject.Code} references an inactive or unknown co-teacher.");
            if (offering.CoFaculty?.Id == offering.Faculty.Id) messages.Add($"{offering.Subject.Code} cannot assign the same faculty member as both instructors.");
            if (offering.LectureHours < 0 || offering.LabHours < 0 || offering.TutorialHours < 0) messages.Add($"{offering.Subject.Code} has negative teaching hours.");
            if (offering.Subject.RequiresConsecutivePeriods && offering.Subject.DefaultSessionDuration < 1) messages.Add($"{offering.Subject.Code} must have a positive consecutive session duration.");
            const int labDuration = 2;
            foreach (var (type, hours) in new[] { (SessionType.Lecture, offering.LectureHours), (SessionType.Lab, offering.LabHours), (SessionType.Tutorial, offering.TutorialHours) })
            {
                var duration = type == SessionType.Lab ? labDuration : 1;
                if (hours >= 0 && duration > 0 && hours % duration != 0 && !problem.BatchLabOfferings.Any(x => x.CourseOfferingId == offering.Id && type == SessionType.Lab))
                    messages.Add($"{offering.Subject.Code} {type} hours must divide into {duration}-period sessions.");
            }
            if (offering.LabHours > 0 && !problem.BatchLabOfferings.Any(x => x.CourseOfferingId == offering.Id) && !HasLabRoom(problem, offering, offering.Section.Capacity))
                messages.Add($"No compatible lab exists for {offering.Subject.Code}.");
        }
        foreach (var batchOffering in problem.BatchLabOfferings)
        {
            var offering = problem.Offerings.FirstOrDefault(x => x.Id == batchOffering.CourseOfferingId);
            if (offering == null) { messages.Add($"Batch lab requirement references missing course offering {batchOffering.CourseOfferingId}."); continue; }
            if (!batchOffering.Batch.IsActive) messages.Add($"Batch {batchOffering.Batch.Name} is inactive.");
            if (batchOffering.Batch.SectionId != offering.Section.Id) messages.Add($"Batch {batchOffering.Batch.Name} does not belong to {offering.Section.Name}.");
            if (batchOffering.Faculty is { } batchFaculty && (!batchFaculty.IsActive || !problem.Faculty.Any(x => x.Id == batchFaculty.Id))) messages.Add($"Batch {batchOffering.Batch.Name} references an inactive or unknown faculty member.");
            if (batchOffering.LabHours < 0) messages.Add($"Batch {batchOffering.Batch.Name} has negative lab hours.");
            const int duration = 2;
            if (batchOffering.LabHours >= 0 && duration > 0 && batchOffering.LabHours % duration != 0) messages.Add($"{offering.Subject.Code} lab hours for batch {batchOffering.Batch.Name} must divide into {duration}-period sessions.");
            if (batchOffering.LabHours > 0 && !HasLabRoom(problem, offering, Math.Min(batchOffering.Batch.Capacity, offering.Section.Capacity)))
                messages.Add($"No compatible lab exists for {offering.Subject.Code} and batch {batchOffering.Batch.Name}.");
        }
        foreach (var left in problem.BatchLabOfferings)
        foreach (var right in problem.BatchLabOfferings.Where(x => x.CourseOfferingId != left.CourseOfferingId && IsMatchingBatchPair(left.Batch.Name, x.Batch.Name)))
        {
            var leftOffering = problem.Offerings.FirstOrDefault(x => x.Id == left.CourseOfferingId);
            var rightOffering = problem.Offerings.FirstOrDefault(x => x.Id == right.CourseOfferingId);
            if (leftOffering == null || rightOffering == null || leftOffering.Subject.Id != rightOffering.Subject.Id || !SameCohort(leftOffering.Section, rightOffering.Section) || !IsDivisionPair(leftOffering.Section.Name, rightOffering.Section.Name)) continue;
            if ((left.CourseOfferingId, left.Batch.Id).CompareTo((right.CourseOfferingId, right.Batch.Id)) >= 0) continue;
            if (left.LabHours != right.LabHours)
                messages.Add($"Paired batches {left.Batch.Name} and {right.Batch.Name} must have the same weekly lab hours.");
            var leftFaculty = left.Faculty?.Id ?? leftOffering.Faculty.Id;
            var rightFaculty = right.Faculty?.Id ?? rightOffering.Faculty.Id;
            if (leftFaculty != rightFaculty)
                messages.Add($"Paired batches {left.Batch.Name} and {right.Batch.Name} must use the same lab instructor.");
        }
        return messages;
    }

    private static bool HasLabRoom(TimetableProblem problem, CourseOffering offering, int capacity) =>
        problem.Rooms.Any(r => r.IsActive && r.IsLab && r.Capacity >= capacity && (offering.Subject.RequiredRoomType is null || r.Type == offering.Subject.RequiredRoomType));

    private static Dictionary<(Guid, Guid), int> SelectDivisionLectureMerges(TimetableProblem problem)
    {
        var result = new Dictionary<(Guid, Guid), int>();
        var load = new Dictionary<Guid, double>();
        foreach (var offering in problem.Offerings)
        {
            var hours = offering.LectureHours + offering.TutorialHours + (problem.BatchLabOfferings.Any(x => x.CourseOfferingId == offering.Id) ? 0 : offering.LabHours);
            var eligibleFaculty = EligibleFaculty(offering);
            foreach (var member in eligibleFaculty)
                load[member.Id] = load.GetValueOrDefault(member.Id) + (double)hours / eligibleFaculty.Count;
        }
        var handledBatchLabs = new HashSet<(Guid OfferingId, Guid BatchId)>();
        foreach (var batchLab in problem.BatchLabOfferings)
        {
            if (!handledBatchLabs.Add((batchLab.CourseOfferingId, batchLab.Batch.Id))) continue;
            var offering = problem.Offerings.FirstOrDefault(x => x.Id == batchLab.CourseOfferingId);
            if (offering == null) continue;
            var pairedOffering = problem.Offerings.FirstOrDefault(other => other.Id != offering.Id && other.Subject.Id == offering.Subject.Id && SameCohort(offering.Section, other.Section) && IsDivisionPair(offering.Section.Name, other.Section.Name));
            var pairedBatch = pairedOffering == null ? null : problem.BatchLabOfferings.FirstOrDefault(other => other.CourseOfferingId == pairedOffering.Id && !handledBatchLabs.Contains((other.CourseOfferingId, other.Batch.Id)) && IsMatchingBatchPair(batchLab.Batch.Name, other.Batch.Name));
            if (pairedBatch != null) handledBatchLabs.Add((pairedBatch.CourseOfferingId, pairedBatch.Batch.Id));
            var eligibleFaculty = batchLab.Faculty is { } assignedFaculty
                ? new List<Faculty> { assignedFaculty }
                : EligibleFaculty(offering);
            foreach (var instructor in eligibleFaculty)
                load[instructor.Id] = load.GetValueOrDefault(instructor.Id) + (double)batchLab.LabHours / eligibleFaculty.Count;
        }
        foreach (var faculty in problem.Faculty.Where(x => x.IsActive))
        {
            var excess = (int)Math.Ceiling(load.GetValueOrDefault(faculty.Id) - faculty.MaximumWeeklyHours);
            if (excess <= 0) continue;
            foreach (var left in problem.Offerings.Where(x => FacultyMembersFor(x, faculty.Id) && x.LectureHours > 0))
            foreach (var right in problem.Offerings.Where(x => x.Id != left.Id && FacultyMembersFor(x, faculty.Id) && x.LectureHours > 0 && x.Subject.Id == left.Subject.Id && SameCohort(left.Section, x.Section) && IsDivisionPair(left.Section.Name, x.Section.Name)))
            {
                var key = left.Id.CompareTo(right.Id) < 0 ? (left.Id, right.Id) : (right.Id, left.Id);
                if (result.ContainsKey(key)) continue;
                var count = Math.Min(excess, Math.Min(left.LectureHours, right.LectureHours));
                if (count <= 0) continue;
                result[key] = count;
                excess -= count;
                if (excess == 0) break;
            }
        }
        return result;
    }

    private static bool FacultyMembersFor(CourseOffering offering, Guid facultyId) => offering.Faculty.Id == facultyId || offering.CoFaculty?.Id == facultyId;

    private static List<Faculty> EligibleFaculty(CourseOffering offering)
    {
        var faculty = new List<Faculty> { offering.Faculty };
        if (offering.CoFaculty is { } coFaculty) faculty.Add(coFaculty);
        return faculty.DistinctBy(x => x.Id).ToList();
    }

    private static bool SameCohort(Section left, Section right) => left.CohortKey != null && left.CohortKey == right.CohortKey;

    private static bool IsDivisionPair(string left, string right)
    {
        var a = NormalizeDivision(left);
        var b = NormalizeDivision(right);
        return (a is "A" or "B") && (b is "A" or "B") && a != b;
    }

    private static string NormalizeDivision(string name)
    {
        var value = name.Trim();
        if (value.StartsWith("Division", StringComparison.OrdinalIgnoreCase)) value = value[8..].Trim(' ', '-');
        else if (value.StartsWith("Div", StringComparison.OrdinalIgnoreCase)) value = value[3..].Trim(' ', '-');
        return value;
    }

    private static bool IsMatchingBatchPair(string left, string right)
    {
        var a = NormalizeBatch(left);
        var b = NormalizeBatch(right);
        return a.Length > 1 && b.Length > 1 && a[1..] == b[1..] && (a[0] is 'A' or 'B') && (b[0] is 'A' or 'B') && a[0] != b[0];
    }

    private static string NormalizeBatch(string name)
    {
        var value = name.Trim();
        if (value.StartsWith("Batch", StringComparison.OrdinalIgnoreCase)) value = value[5..].Trim(' ', '-');
        return value.ToUpperInvariant();
    }

    private static List<Session> BuildSessions(TimetableProblem problem)
    {
        var sessions = new List<Session>();
        var handledBatchLabs = new HashSet<(Guid OfferingId, Guid BatchId)>();
        var mergedLectureHours = SelectDivisionLectureMerges(problem);
        foreach (var offeringGroup in problem.Offerings.GroupBy(x => x.Subject.Id))
        {
            var pairedOfferings = new HashSet<Guid>();
            foreach (var offering in offeringGroup)
            {
                if (pairedOfferings.Contains(offering.Id)) continue;
                var mergeWith = problem.Offerings.FirstOrDefault(x => x.Id != offering.Id && mergedLectureHours.ContainsKey(offering.Id.CompareTo(x.Id) < 0 ? (offering.Id, x.Id) : (x.Id, offering.Id)));
                if (mergeWith != null)
                {
                    pairedOfferings.Add(offering.Id);
                    pairedOfferings.Add(mergeWith.Id);
                    var mergedCount = mergedLectureHours[offering.Id.CompareTo(mergeWith.Id) < 0 ? (offering.Id, mergeWith.Id) : (mergeWith.Id, offering.Id)];
                    AddSessions(sessions, problem, [offering, mergeWith], SessionType.Lecture, mergedCount, []);
                    AddSessions(sessions, problem, [offering], SessionType.Lecture, offering.LectureHours - mergedCount, []);
                    AddSessions(sessions, problem, [mergeWith], SessionType.Lecture, mergeWith.LectureHours - mergedCount, []);
                }
                else
                    AddSessions(sessions, problem, [offering], SessionType.Lecture, offering.LectureHours, []);
            }

            foreach (var offering in offeringGroup)
            {
                AddSessions(sessions, problem, [offering], SessionType.Tutorial, offering.TutorialHours, []);
                var batches = problem.BatchLabOfferings.Where(x => x.CourseOfferingId == offering.Id).ToList();
                if (batches.Count == 0) AddSessions(sessions, problem, [offering], SessionType.Lab, offering.LabHours, []);
                else
                {
                    foreach (var first in batches)
                    {
                        if (!handledBatchLabs.Add((offering.Id, first.Batch.Id))) continue;
                        var firstFacultyId = (first.Faculty ?? offering.Faculty).Id;
                        var pairedOffering = problem.Offerings.FirstOrDefault(other => other.Id != offering.Id && other.Subject.Id == offering.Subject.Id && SameCohort(offering.Section, other.Section) && IsDivisionPair(offering.Section.Name, other.Section.Name) && FacultyMembersFor(other, firstFacultyId));
                        var pair = pairedOffering == null ? null : problem.BatchLabOfferings.FirstOrDefault(other => other.CourseOfferingId == pairedOffering.Id && !handledBatchLabs.Contains((other.CourseOfferingId, other.Batch.Id)) && IsMatchingBatchPair(first.Batch.Name, other.Batch.Name));
                        if (pair != null)
                        {
                            handledBatchLabs.Add((pair.CourseOfferingId, pair.Batch.Id));
                            var pairFaculty = pair.Faculty ?? pairedOffering!.Faculty;
                            var firstFaculty = first.Faculty ?? offering.Faculty;
                            if (firstFaculty.Id != pairFaculty.Id) continue;
                            var sharedLabOfferings = new[] { offering with { Faculty = firstFaculty }, pairedOffering! with { Faculty = pairFaculty } };
                            AddSessions(sessions, problem, sharedLabOfferings, SessionType.Lab, first.LabHours, [first.Batch, pair.Batch]);
                        }
                        else
                        {
                            var labOffering = first.Faculty == null ? offering : offering with { Faculty = first.Faculty };
                            AddSessions(sessions, problem, [labOffering], SessionType.Lab, first.LabHours, [first.Batch]);
                        }
                    }
                }
            }
        }
        return sessions;
    }

    private static void AddSessions(List<Session> sessions, TimetableProblem problem, CourseOffering[] offerings, SessionType type, int hours, IReadOnlyList<LabBatch> batches)
    {
        var offering = offerings[0];
        var duration = type == SessionType.Lab ? 2 : 1;
        if (duration < 1 || hours % duration != 0) return;
        var candidates = CreateCandidates(problem, offerings, type, duration, batches).ToList();
        for (var i = 0; i < hours / duration; i++)
                sessions.Add(new Session(sessions.Count, offering.Subject, type, batches, candidates));
    }

    private static IEnumerable<CandidatePlacement> CreateCandidates(TimetableProblem problem, CourseOffering[] offerings, SessionType sessionType, int duration, IReadOnlyList<LabBatch> batches)
    {
        var offering = offerings[0];
        var targetCapacity = batches.Count > 0 ? batches.Sum(x => x.Capacity) : offerings.Select(x => x.Section).DistinctBy(x => x.Id).Sum(x => x.Capacity);
        var sectionBlocked = offerings.SelectMany(x => Blocked(problem.SectionAvailability, x.Section.Id)).ToHashSet();
        var roomBlocked = BuildUnavailableByResource(problem.RoomAvailability);
        var facultyBlocked = BuildUnavailableByResource(problem.FacultyAvailability);
        var periodsByDay = problem.Periods.GroupBy(x => x.Day)
            .ToDictionary(x => x.Key, x => x.OrderBy(p => p.PeriodNumber).ToList(), StringComparer.Ordinal);
        var periods = problem.Periods.Where(x => !x.IsBreak && (sessionType != SessionType.Lab || x.PeriodNumber is 1 or 3 or 5))
            .OrderBy(x => x.Day, StringComparer.Ordinal).ThenBy(x => x.PeriodNumber);
        var compatibleRooms = problem.Rooms.Where(x => x.IsActive && x.Capacity >= targetCapacity && IsRoomCompatible(x, offering.Subject, sessionType)).ToList();
        foreach (var start in periods)
        {
            var ruleFaculties = problem.TimeSlotRules
                .Where(x => x.TimePeriodId == start.Id && x.SubjectId == offering.Subject.Id && offerings.Any(o => o.Section.Id == x.SectionId))
                .Select(x => problem.Faculty.FirstOrDefault(f => f.Id == x.FacultyId))
                .Where(x => x is { IsActive: true }).Cast<Faculty>().DistinctBy(x => x.Id).ToList();
            var facultyOptions = EligibleFaculty(offering).Concat(ruleFaculties)
                .Where(x => x.IsActive).DistinctBy(x => x.Id).ToList();
            var occupied = Occupied(start, duration, periodsByDay).ToList();
            if (occupied.Count != duration || occupied.Any(x => sectionBlocked.Contains(x.Id))) continue;
            foreach (var room in compatibleRooms)
            {
                if (roomBlocked.TryGetValue(room.Id, out var unavailableRoomPeriods) && occupied.Any(x => unavailableRoomPeriods.Contains(x.Id))) continue;
                foreach (var faculty in facultyOptions)
                {
                    var assignedOffering = offering with { Faculty = faculty, CoFaculty = null };
                    var sharedOfferings = offerings.Select(x => x with { Faculty = faculty, CoFaculty = null }).ToList();
                    if (facultyBlocked.TryGetValue(faculty.Id, out var unavailableFacultyPeriods) && occupied.Any(period => unavailableFacultyPeriods.Contains(period.Id))) continue;
                    var entry = new TimetableEntry(Guid.NewGuid(), assignedOffering, room, start, duration, sessionType,
                        Batch: batches.Count > 0 ? batches[0] : null, CombinedBatches: batches.Count > 1 ? batches : null,
                        SharedOfferings: offerings.Length > 1 ? sharedOfferings : null);
                    yield return new CandidatePlacement(entry, occupied.Select(x => x.Id).ToHashSet());
                }
            }
        }
    }

    private static List<TimePeriod> Occupied(TimePeriod start, int duration, Dictionary<string, List<TimePeriod>> periodsByDay)
    {
        if (!periodsByDay.TryGetValue(start.Day, out var sorted)) return [];
        var index = sorted.FindIndex(x => x.Id == start.Id);
        if (index < 0 || index + duration > sorted.Count) return [];
        var occupied = sorted.Skip(index).Take(duration).ToList();
        if (occupied.Any(x => x.IsBreak) || occupied.Zip(occupied.Skip(1), (a, b) => b.PeriodNumber == a.PeriodNumber + 1).Any(x => !x)) return [];
        return occupied;
    }

    private static HashSet<Guid> Blocked(IEnumerable<Availability> availability, Guid resourceId) =>
        availability.Where(x => x.ResourceId == resourceId && x.Type == AvailabilityType.Unavailable).Select(x => x.TimePeriodId).ToHashSet();

    private static Dictionary<Guid, HashSet<Guid>> BuildUnavailableByResource(IEnumerable<Availability> availability) =>
        availability.Where(x => x.Type == AvailabilityType.Unavailable)
            .GroupBy(x => x.ResourceId)
            .ToDictionary(x => x.Key, x => x.Select(row => row.TimePeriodId).ToHashSet());

    private static bool IsRoomCompatible(Room room, Subject subject, SessionType type) =>
        type == SessionType.Lab ? room.IsLab && (subject.RequiredRoomType is null || room.Type == subject.RequiredRoomType) : !room.IsLab;

    private static void AddResourceConflicts(CpModel model, IEnumerable<Candidate> candidates, Func<Candidate, Guid> resource)
    {
        foreach (var group in candidates.SelectMany(x => x.OccupiedPeriodIds.Select(p => (Resource: resource(x), Period: p, Candidate: x))).GroupBy(x => (x.Resource, x.Period)))
            model.Add(LinearExpr.Sum(group.Select(x => x.Candidate.Variable)) <= 1);
    }

    private static void AddBatchConflicts(CpModel model, IEnumerable<Candidate> candidates)
    {
        var rows = candidates.SelectMany(candidate => candidate.Entry.AttendingBatches.SelectMany(batch =>
            candidate.OccupiedPeriodIds.Select(period => (Batch: batch.Id, Period: period, Candidate: candidate))));
        foreach (var group in rows.GroupBy(x => (x.Batch, x.Period)))
            model.Add(LinearExpr.Sum(group.Select(x => x.Candidate.Variable)) <= 1);
    }

    private static void AddFacultyConflicts(CpModel model, IEnumerable<Candidate> candidates)
    {
        foreach (var group in candidates.SelectMany(candidate => candidate.OccupiedPeriodIds
                     .SelectMany(period => candidate.Entry.FacultyMembers.Select(faculty => (Faculty: faculty.Id, Period: period, Candidate: candidate))))
                 .GroupBy(x => (x.Faculty, x.Period)))
            model.Add(LinearExpr.Sum(group.Select(x => x.Candidate.Variable)) <= 1);
    }

    private static void AddSectionConflicts(CpModel model, IEnumerable<Candidate> candidates)
    {
        foreach (var group in candidates.SelectMany(c => c.Entry.CoveredOfferings.Select(o => o.Section.Id).Distinct().SelectMany(sectionId => c.OccupiedPeriodIds.Select(p => (Candidate: c, SectionId: sectionId, Period: p)))).GroupBy(x => (x.SectionId, x.Period)))
        {
            var items = group.ToList();
            for (var i = 0; i < items.Count; i++)
            for (var j = i + 1; j < items.Count; j++)
            {
                var left = items[i].Candidate;
                var right = items[j].Candidate;
                if (left.Entry.AttendingBatches.Count == 0 || right.Entry.AttendingBatches.Count == 0 || left.Entry.AttendingBatches.Any(a => right.Entry.AttendingBatches.Any(b => a.Id == b.Id)))
                    model.Add(left.Variable + right.Variable <= 1);
            }
        }
    }

    private static bool MatchesLock(TimetableEntry candidate, TimetableEntry locked) =>
        candidate.Offering.Id == locked.Offering.Id && candidate.SessionType == locked.SessionType &&
        candidate.Room.Id == locked.Room.Id && candidate.StartPeriod.Id == locked.StartPeriod.Id &&
        candidate.Duration == locked.Duration && FacultyIds(candidate).SetEquals(FacultyIds(locked)) && candidate.AttendingBatches.Select(x => x.Id).ToHashSet().SetEquals(locked.AttendingBatches.Select(x => x.Id));

    private static HashSet<Guid> FacultyIds(TimetableEntry entry) => entry.FacultyMembers.Select(x => x.Id).ToHashSet();

    private static void AddWorkloadMaximums(CpModel model, IEnumerable<Candidate> candidates, IEnumerable<Faculty> faculty)
    {
        foreach (var member in faculty.Where(x => x.IsActive))
        {
            var workload = LinearExpr.Sum(candidates.Where(x => x.Entry.FacultyMembers.Any(f => f.Id == member.Id)).Select(x => LinearExpr.Term(x.Variable, x.Entry.Duration)));
            model.Add(workload <= member.MaximumWeeklyHours);
            model.Add(workload >= member.MinimumWeeklyHours);
        }
    }

    private static void AddPreferenceObjective(CpModel model, IEnumerable<Candidate> candidates, IEnumerable<Availability> availability, IEnumerable<TimeSlotRule> slotRules, IReadOnlyDictionary<Guid, Guid> preferredLectureRoomBySection, IReadOnlyDictionary<Guid, string> preferredLabRoomPrefixBySection, SolverSettings settings)
    {
        var terms = new List<LinearExpr>();
        var availabilityByFaculty = availability.GroupBy(x => x.ResourceId)
            .ToDictionary(x => x.Key, x => new
            {
                Preferred = x.Where(row => row.Type == AvailabilityType.Preferred).Select(row => row.TimePeriodId).ToHashSet(),
                Avoided = x.Where(row => row.Type == AvailabilityType.Avoid).Select(row => row.TimePeriodId).ToHashSet()
            });
        var rules = slotRules.Where(x => !x.IsLocked)
            .Select(x => (x.TimePeriodId, x.SubjectId, x.SectionId, x.FacultyId))
            .ToHashSet();
        foreach (var candidate in candidates)
        {
            foreach (var faculty in candidate.Entry.FacultyMembers)
            {
                if (availabilityByFaculty.TryGetValue(faculty.Id, out var preferences))
                {
                    if (candidate.OccupiedPeriodIds.Any(preferences.Preferred.Contains)) terms.Add(LinearExpr.Term(candidate.Variable, -settings.PreferredPeriodWeight));
                    if (candidate.OccupiedPeriodIds.Any(preferences.Avoided.Contains)) terms.Add(LinearExpr.Term(candidate.Variable, settings.AvoidPeriodWeight));
                }
                if (candidate.Entry.CoveredOfferings.Any(o => rules.Contains((candidate.Entry.StartPeriod.Id, candidate.Entry.Subject.Id, o.Section.Id, faculty.Id))))
                    terms.Add(LinearExpr.Term(candidate.Variable, -settings.PreferredPeriodWeight));
            }
            if (candidate.Entry.SessionType == SessionType.Lecture && candidate.Entry.CoveredOfferings.Any(o => preferredLectureRoomBySection.TryGetValue(o.Section.Id, out var preferredRoomId) && candidate.Entry.Room.Id == preferredRoomId))
                terms.Add(LinearExpr.Term(candidate.Variable, -settings.PreferredLectureRoomWeight));
            if (candidate.Entry.SessionType == SessionType.Lab && candidate.Entry.CoveredOfferings.Any(o => preferredLabRoomPrefixBySection.TryGetValue(o.Section.Id, out var preferredPrefix) && candidate.Entry.Room.Name.StartsWith(preferredPrefix, StringComparison.OrdinalIgnoreCase)))
                terms.Add(LinearExpr.Term(candidate.Variable, -settings.PreferredLabRoomZoneWeight));
        }
        if (terms.Count > 0) model.Minimize(LinearExpr.Sum(terms));
    }

    private sealed class CandidatePlacement(TimetableEntry entry, HashSet<Guid> occupiedPeriodIds)
    {
        public TimetableEntry Entry { get; } = entry;
        public HashSet<Guid> OccupiedPeriodIds { get; } = occupiedPeriodIds;
    }

    private sealed class Candidate(CandidatePlacement placement)
    {
        public TimetableEntry Entry => placement.Entry;
        public HashSet<Guid> OccupiedPeriodIds => placement.OccupiedPeriodIds;
        public BoolVar Variable { get; set; } = null!;
    }
    private sealed class Session(int number, Subject subject, SessionType sessionType, IReadOnlyList<LabBatch> batches, List<CandidatePlacement> candidates)
    {
        public int Number { get; } = number;
        public Subject Subject { get; } = subject;
        public SessionType SessionType { get; } = sessionType;
        public IReadOnlyList<LabBatch> Batches { get; } = batches;
        public List<CandidatePlacement> Candidates { get; } = candidates;
        public List<Candidate> Variables { get; } = [];
    }
}


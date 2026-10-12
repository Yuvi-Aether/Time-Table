using Google.OrTools.Sat;
using TimetableGenerator.Core;

namespace TimetableGenerator.Solver;

public enum GenerationStatus { Optimal, Feasible, Infeasible, Invalid }
public sealed record SolverSettings(double MaximumSolveSeconds = 10, int RandomSeed = 42, int Workers = 1, int PreferredPeriodWeight = 10, int AvoidPeriodWeight = 10, int PreferredLectureRoomWeight = 10, int PreferredLabRoomZoneWeight = 10);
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
        if (diagnostics.Count > 0) return new SolverResult { Status = GenerationStatus.Infeasible, Entries = [], Validation = new ValidationResult(), Diagnostics = diagnostics };

        var model = new CpModel();
        var candidatesBySession = BuildCandidates(problem).ToList();
        if (candidatesBySession.Any(x => x.Candidates.Count == 0))
        {
            var missing = candidatesBySession.Where(x => x.Candidates.Count == 0).Select(x => $"No eligible placement for {x.Subject.Code} ({x.SessionType}).").ToList();
            return new SolverResult { Status = GenerationStatus.Infeasible, Entries = [], Validation = new ValidationResult(), Diagnostics = missing };
        }
        var all = new List<Candidate>();
        foreach (var session in candidatesBySession)
        {
            foreach (var candidate in session.Candidates) candidate.Variable = model.NewBoolVar($"s{session.Number}_c{all.Count}");
            model.Add(LinearExpr.Sum(session.Candidates.Select(x => x.Variable)) == 1);
            all.AddRange(session.Candidates);
        }
        AddResourceConflicts(model, all, problem.Periods, x => x.Entry.Faculty.Id);
        AddResourceConflicts(model, all, problem.Periods, x => x.Entry.Section.Id);
        AddResourceConflicts(model, all, problem.Periods, x => x.Entry.Room.Id);
        AddWorkloadMaximums(model, all, problem.Faculty);
        foreach (var rule in problem.TimeSlotRules.Where(x => x.IsLocked))
        {
            var lockedCandidates = all.Where(x => x.Entry.StartPeriod.Id == rule.TimePeriodId &&
                x.Entry.Subject.Id == rule.SubjectId && x.Entry.Section.Id == rule.SectionId && x.Entry.Faculty.Id == rule.FacultyId)
                .Select(x => x.Variable).ToList();
            model.Add(LinearExpr.Sum(lockedCandidates) == 1);
        }
        AddPreferenceObjective(model, all, problem.FacultyAvailability, problem.TimeSlotRules, problem.PreferredLectureRoomBySection, problem.PreferredLabRoomPrefixBySection, settings);

        var solver = new CpSolver { StringParameters = $"max_time_in_seconds:{settings.MaximumSolveSeconds} num_search_workers:{settings.Workers} random_seed:{settings.RandomSeed}" };
        cancellationToken.ThrowIfCancellationRequested();
        var status = solver.Solve(model);
        if (status is not (CpSolverStatus.Optimal or CpSolverStatus.Feasible))
            return new SolverResult { Status = GenerationStatus.Infeasible, Entries = [], Validation = new ValidationResult(), Diagnostics = ["The supplied requirements cannot be scheduled together. Relax availability, rooms, locked entries, or maximum loads."] };

        var entries = all.Where(x => solver.Value(x.Variable) == 1).Select(x => x.Entry).ToList();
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

    private static List<string> Preflight(TimetableProblem problem)
    {
        var messages = new List<string>();
        foreach (var offering in problem.Offerings)
        {
            if (!offering.Faculty.IsActive || !offering.Section.IsActive) messages.Add($"{offering.Subject.Code} references an inactive faculty member or section.");
            if (offering.LectureHours < 0 || offering.LabHours < 0 || offering.TutorialHours < 0) messages.Add($"{offering.Subject.Code} has negative teaching hours.");
            if (offering.LabHours > 0 && !problem.Rooms.Any(r => r.IsLab && r.Capacity >= offering.Section.Capacity && (offering.Subject.RequiredRoomType is null || r.Type == offering.Subject.RequiredRoomType))) messages.Add($"No compatible lab exists for {offering.Subject.Code}.");
        }
        return messages;
    }

    private static IEnumerable<Session> BuildCandidates(TimetableProblem problem)
    {
        var sessionNumber = 0;
        foreach (var offering in problem.Offerings)
        {
            foreach (var (type, hours) in new[] { (SessionType.Lecture, offering.LectureHours), (SessionType.Lab, offering.LabHours), (SessionType.Tutorial, offering.TutorialHours) })
            {
                var duration = type == SessionType.Lab && offering.Subject.RequiresConsecutivePeriods ? offering.Subject.DefaultSessionDuration : 1;
                if (hours % duration != 0) throw new InvalidOperationException($"{offering.Subject.Code} {type} hours must divide into {duration}-period sessions.");
                for (var i = 0; i < hours / duration; i++)
                {
                    var candidates = CreateCandidates(problem, offering, type, duration).ToList();
                    yield return new Session(sessionNumber++, offering.Subject, type, candidates);
                }
            }
        }
    }

    private static IEnumerable<Candidate> CreateCandidates(TimetableProblem problem, CourseOffering offering, SessionType sessionType, int duration)
    {
        var sectionBlocked = Blocked(problem.SectionAvailability, offering.Section.Id);
        foreach (var start in problem.Periods.Where(x => !x.IsBreak).OrderBy(x => x.Day).ThenBy(x => x.PeriodNumber))
        {
            var ruleFaculties = problem.TimeSlotRules
                .Where(x => x.TimePeriodId == start.Id && x.SubjectId == offering.Subject.Id && x.SectionId == offering.Section.Id)
                .Select(x => problem.Faculty.FirstOrDefault(f => f.Id == x.FacultyId))
                .Where(x => x != null).Cast<Faculty>().DistinctBy(x => x.Id).ToList();
            var facultyOptions = ruleFaculties.Append(offering.Faculty).DistinctBy(x => x.Id).ToList();
            var occupied = Occupied(start, duration, problem.Periods).ToList();
            if (occupied.Count != duration || occupied.Any(x => sectionBlocked.Contains(x.Id))) continue;
            foreach (var room in problem.Rooms.Where(x => x.IsActive && x.Capacity >= offering.Section.Capacity && IsRoomCompatible(x, offering.Subject, sessionType)))
            {
                if (occupied.Any(x => Blocked(problem.RoomAvailability, room.Id).Contains(x.Id))) continue;
                foreach (var faculty in facultyOptions)
                {
                    var facultyBlocked = Blocked(problem.FacultyAvailability, faculty.Id);
                    if (occupied.Any(x => facultyBlocked.Contains(x.Id))) continue;
                    var assignedOffering = faculty.Id == offering.Faculty.Id ? offering : offering with { Faculty = faculty };
                    var entry = new TimetableEntry(Guid.NewGuid(), assignedOffering, room, start, duration, sessionType);
                    yield return new Candidate(entry, occupied.Select(x => x.Id).ToHashSet());
                }
            }
        }
    }

    private static IEnumerable<TimePeriod> Occupied(TimePeriod start, int duration, IReadOnlyList<TimePeriod> allPeriods)
    {
        return allPeriods.Where(x => x.Day == start.Day && x.PeriodNumber >= start.PeriodNumber).OrderBy(x => x.PeriodNumber).Take(duration).Where(x => !x.IsBreak && x.PeriodNumber == start.PeriodNumber + allPeriods.Where(p => p.Day == start.Day && p.PeriodNumber >= start.PeriodNumber && p.PeriodNumber <= x.PeriodNumber).Count(p => !p.IsBreak) - 1);
    }

    private static HashSet<Guid> Blocked(IEnumerable<Availability> availability, Guid resourceId) => availability.Where(x => x.ResourceId == resourceId && x.Type == AvailabilityType.Unavailable).Select(x => x.TimePeriodId).ToHashSet();
    private static bool IsRoomCompatible(Room room, Subject subject, SessionType type) => type == SessionType.Lab ? room.IsLab && (subject.RequiredRoomType is null || room.Type == subject.RequiredRoomType) : !room.IsLab;

    private static void AddResourceConflicts(CpModel model, IEnumerable<Candidate> candidates, IReadOnlyList<TimePeriod> periods, Func<Candidate, Guid> resource)
    {
        foreach (var group in candidates.SelectMany(x => x.OccupiedPeriodIds.Select(p => (Resource: resource(x), Period: p, Candidate: x))).GroupBy(x => (x.Resource, x.Period)))
            model.Add(LinearExpr.Sum(group.Select(x => x.Candidate.Variable)) <= 1);
    }

    private static void AddWorkloadMaximums(CpModel model, IEnumerable<Candidate> candidates, IEnumerable<Faculty> faculty)
    {
        foreach (var member in faculty) model.Add(LinearExpr.Sum(candidates.Where(x => x.Entry.Faculty.Id == member.Id).Select(x => LinearExpr.Term(x.Variable, x.Entry.Duration))) <= member.MaximumWeeklyHours);
    }

    private static void AddPreferenceObjective(CpModel model, IEnumerable<Candidate> candidates, IEnumerable<Availability> availability, IEnumerable<TimeSlotRule> slotRules, IReadOnlyDictionary<Guid, Guid> preferredLectureRoomBySection, IReadOnlyDictionary<Guid, string> preferredLabRoomPrefixBySection, SolverSettings settings)
    {
        var terms = new List<LinearExpr>();
        foreach (var candidate in candidates)
        {
            var preferred = availability.Where(x => x.ResourceId == candidate.Entry.Faculty.Id && x.Type == AvailabilityType.Preferred).Select(x => x.TimePeriodId).ToHashSet();
            var avoided = availability.Where(x => x.ResourceId == candidate.Entry.Faculty.Id && x.Type == AvailabilityType.Avoid).Select(x => x.TimePeriodId).ToHashSet();
            if (candidate.OccupiedPeriodIds.Any(preferred.Contains)) terms.Add(LinearExpr.Term(candidate.Variable, -settings.PreferredPeriodWeight));
            if (candidate.OccupiedPeriodIds.Any(avoided.Contains)) terms.Add(LinearExpr.Term(candidate.Variable, settings.AvoidPeriodWeight));
            if (slotRules.Any(x => !x.IsLocked && x.TimePeriodId == candidate.Entry.StartPeriod.Id && x.SubjectId == candidate.Entry.Subject.Id && x.SectionId == candidate.Entry.Section.Id && x.FacultyId == candidate.Entry.Faculty.Id))
                terms.Add(LinearExpr.Term(candidate.Variable, -settings.PreferredPeriodWeight));
            if (candidate.Entry.SessionType == SessionType.Lecture &&
                preferredLectureRoomBySection.TryGetValue(candidate.Entry.Section.Id, out var preferredRoomId) &&
                candidate.Entry.Room.Id == preferredRoomId)
                terms.Add(LinearExpr.Term(candidate.Variable, -settings.PreferredLectureRoomWeight));
            if (candidate.Entry.SessionType == SessionType.Lab &&
                preferredLabRoomPrefixBySection.TryGetValue(candidate.Entry.Section.Id, out var preferredPrefix) &&
                candidate.Entry.Room.Name.StartsWith(preferredPrefix, StringComparison.OrdinalIgnoreCase))
                terms.Add(LinearExpr.Term(candidate.Variable, -settings.PreferredLabRoomZoneWeight));
        }
        if (terms.Count > 0) model.Minimize(LinearExpr.Sum(terms));
    }

    private sealed class Candidate(TimetableEntry entry, HashSet<Guid> occupiedPeriodIds)
    {
        public TimetableEntry Entry { get; } = entry;
        public HashSet<Guid> OccupiedPeriodIds { get; } = occupiedPeriodIds;
        public BoolVar Variable { get; set; } = null!;
    }
    private sealed record Session(int Number, Subject Subject, SessionType SessionType, List<Candidate> Candidates);
}

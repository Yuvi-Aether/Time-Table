using Google.OrTools.Sat;
using TimetableGenerator.Core;

namespace TimetableGenerator.Solver;

public enum GenerationStatus { Optimal, Feasible, Infeasible, TimedOut, Invalid }
public sealed record SolverSettings(double MaximumSolveSeconds = 120, int RandomSeed = 42, int Workers = 6, int PreferredLectureRoomWeight = 10, int PreferredLabRoomZoneWeight = 10);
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
    private static readonly Dictionary<string, int> DayPriorityByName = new(StringComparer.Ordinal)
    {
        ["Monday"] = 0,
        ["Tuesday"] = 1,
        ["Wednesday"] = 2,
        ["Thursday"] = 3,
        ["Friday"] = 4,
        ["Saturday"] = 5,
        ["Sunday"] = 6
    };

    public static SolverResult Solve(TimetableProblem problem, SolverSettings? settings = null, CancellationToken cancellationToken = default)
    {
        settings ??= new SolverSettings();
        var diagnostics = Preflight(problem);
        if (diagnostics.Count > 0) return Failure(diagnostics);

        var model = new CpModel();
        var candidateContext = new CandidateContext(problem);
        var sessions = BuildSessions(problem, candidateContext);
        RemovePlacementsConflictingWithLocks(sessions, problem);
        if (sessions.Any(x => x.Candidates.Count == 0))
            return Failure(sessions.Where(x => x.Candidates.Count == 0).Select(x => $"No eligible placement for {x.Subject.Code} ({x.SessionType}){(x.Batches.Count == 0 ? "" : $" batch {string.Join(" + ", x.Batches.Select(b => b.Name))}")}.").ToList());

        if (sessions.Any(x => x.Candidates.Count < x.RequiredCount))
            return Failure(sessions.Where(x => x.Candidates.Count < x.RequiredCount)
                .Select(x => $"Not enough eligible placements for {x.Subject.Code} ({x.SessionType}): requires {x.RequiredCount}, has {x.Candidates.Count}.").ToList());

        var all = new List<Candidate>(sessions.Sum(x => x.Candidates.Count));
        var variablesByPlacement = new Dictionary<CandidatePlacement, Candidate>();
        foreach (var session in sessions)
        {
            foreach (var placement in session.Candidates)
            {
                if (variablesByPlacement.TryGetValue(placement, out var sharedCandidate))
                {
                    session.Variables.Add(sharedCandidate);
                    continue;
                }
                var candidate = new Candidate(placement, session.Candidates.Count) { Variable = model.NewBoolVar($"s{session.Number}_c{all.Count}") };
                IReadOnlyList<CourseOffering?> facultyScopes = candidate.Entry.SessionType == SessionType.Lab && candidate.Entry.CoveredOfferings.Count > 1
                    ? candidate.Entry.CoveredOfferings.Select(x => (CourseOffering?)x).ToList()
                    : new CourseOffering?[] { null };
                for (var scopeIndex = 0; scopeIndex < facultyScopes.Count; scopeIndex++)
                {
                    var scope = facultyScopes[scopeIndex];
                    var choices = CreateFacultyChoices(problem, candidateContext, candidate.Entry, scope)
                        .Select((choice, index) => choice with
                        {
                            OfferingId = scope?.Id,
                            Variable = model.NewBoolVar($"s{session.Number}_c{all.Count}_g{scopeIndex}_f{index}")
                        })
                        .ToList();
                    candidate.FacultyChoices.AddRange(choices);
                    model.Add(LinearExpr.Sum(choices.Select(x => x.Variable)) == candidate.Variable);
                }
                session.Variables.Add(candidate);
                variablesByPlacement.Add(placement, candidate);
                all.Add(candidate);
            }
            // Repeated weekly sessions share one placement set; cardinality removes symmetric copies.
            model.Add(LinearExpr.Sum(session.Variables.Select(x => x.Variable)) == session.RequiredCount);
        }
        foreach (var session in sessions.Where(x => x.PairedSession is not null))
        {
            var pairedSession = session.PairedSession!;
            foreach (var periodId in session.Variables.Concat(pairedSession.Variables).Select(x => x.Entry.StartPeriod.Id).Distinct())
                model.Add(SumOrZero(session.Variables.Where(x => x.Entry.StartPeriod.Id == periodId).Select(x => x.Variable)) ==
                    SumOrZero(pairedSession.Variables.Where(x => x.Entry.StartPeriod.Id == periodId).Select(x => x.Variable)));
        }
        var searchOrder = all
            .OrderBy(x => DayPriorityByName.TryGetValue(x.Entry.StartPeriod.Day, out var dayPriority) ? dayPriority : int.MaxValue)
            .ThenBy(x => x.Entry.StartPeriod.PeriodNumber)
            .ThenBy(x => x.ChoicesAtSession)
            .Select(x => x.Variable)
            .ToList();
        model.AddDecisionStrategy(searchOrder,
            DecisionStrategyProto.Types.VariableSelectionStrategy.ChooseFirst,
            DecisionStrategyProto.Types.DomainReductionStrategy.SelectMaxValue);

        AddSectionConflicts(model, all);
        AddBatchConflicts(model, all);
        AddSynchronizedLabPairSlots(model, all, problem);
        AddDailySubjectConstraints(model, all);
        AddFacultyConflicts(model, all);
        AddFacultyMaximumHours(model, all, problem.Faculty);
        var labSubjectRepetitions = AddLabSubjectRepetitionSoftConstraints(model, all);
        var extraLabBlocks = AddDailyLabBlockSoftConstraints(model, all);
        AddParallelDivisionSubjectSlotConstraints(model, all, problem);
        AddResourceConflicts(model, all, x => x.Entry.Room.Id);

        foreach (var locked in problem.LockedEntries.Where(x => x.IsLocked))
        {
            var matches = all.Where(x => MatchesLock(x.Entry, locked)).Select(x => x.Variable).ToList();
            if (matches.Count == 0) return Failure([$"Locked {locked.Subject.Code} placement has no eligible candidate."]);
            model.Add(LinearExpr.Sum(matches) == 1);
        }
        foreach (var rule in problem.TimeSlotRules.Where(x => x.IsLocked))
        {
            var lockedCandidates = all.Where(x => x.Entry.StartPeriod.Id == rule.TimePeriodId &&
                x.Entry.Subject.Id == rule.SubjectId && x.Entry.CoveredOfferings.Any(o => o.Section.Id == rule.SectionId))
                .Select(x => x.Variable).ToList();
            if (lockedCandidates.Count == 0) return Failure([$"Locked time-slot rule for subject {rule.SubjectId} has no eligible session at period {rule.TimePeriodId}."]);
            model.Add(LinearExpr.Sum(lockedCandidates) == 1);
            if (rule.FacultyId is Guid facultyId)
            {
                var facultyChoices = all.Where(x => x.Entry.StartPeriod.Id == rule.TimePeriodId &&
                        x.Entry.Subject.Id == rule.SubjectId && x.Entry.CoveredOfferings.Any(o => o.Section.Id == rule.SectionId))
                    .SelectMany(x => x.FacultyChoices.Where(choice => choice.Faculty?.Id == facultyId &&
                        (choice.OfferingId is Guid offeringId
                            ? x.Entry.CoveredOfferings.Any(offering => offering.Id == offeringId && offering.Section.Id == rule.SectionId)
                            : x.Entry.CoveredOfferings.Any(offering => offering.Section.Id == rule.SectionId)))
                        .Select(choice => choice.Variable))
                    .ToList();
                model.Add(SumOrZero(facultyChoices) == 1);
            }
        }

        AddPreferenceObjective(model, all, sessions, extraLabBlocks, labSubjectRepetitions,
            problem, settings);
        // Search workers multiply memory use; keep automatic mode single-worker by default.
        var workers = settings.Workers > 0 ? settings.Workers : 1;
        var solver = new CpSolver { StringParameters = $"max_time_in_seconds:{settings.MaximumSolveSeconds} num_search_workers:{workers} random_seed:{settings.RandomSeed} search_branching:PARTIAL_FIXED_SEARCH" };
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

        var selected = all.Where(x => solver.Value(x.Variable) == 1).ToList();
        var entries = selected.Select(candidate =>
        {
            var selectedFacultyChoices = candidate.FacultyChoices.Where(choice => solver.Value(choice.Variable) == 1).ToList();
            var perOffering = selectedFacultyChoices.Where(choice => choice.OfferingId.HasValue)
                .ToDictionary(choice => choice.OfferingId!.Value, choice => choice.Faculty);
            var entry = candidate.Entry with
            {
                AssignedFaculty = selectedFacultyChoices.Select(choice => choice.Faculty).FirstOrDefault(faculty => faculty is not null),
                AssignedFacultyByOffering = perOffering.Count == 0 ? null : perOffering
            };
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
        var availableTeachingPeriods = problem.Periods.Count(x => !x.IsBreak);
        if (problem.Periods.Count == 0) messages.Add("At least one time period is required.");
        if (problem.Periods.Select(x => x.Id).Distinct().Count() != problem.Periods.Count) messages.Add("Time periods must have unique IDs.");
        if (problem.Periods.GroupBy(x => (x.Day, x.PeriodNumber)).Any(x => x.Count() > 1)) messages.Add("Time periods must have unique day and period numbers.");
        if (problem.Periods.Any(x => x.PeriodNumber < 1 || x.StartTime >= x.EndTime)) messages.Add("Every time period must have a positive period number and an end time later than its start time.");
        if (problem.Rooms.GroupBy(x => x.Id).Any(x => x.Count() > 1)) messages.Add("Room IDs must be unique.");
        if (problem.Offerings.GroupBy(x => x.Id).Any(x => x.Count() > 1)) messages.Add("Course offering IDs must be unique.");
        if (problem.Faculty.GroupBy(x => x.Id).Any(x => x.Count() > 1)) messages.Add("Faculty IDs must be unique.");

        if (availableTeachingPeriods > 0)
        {
            var availableDays = problem.Periods.Where(x => !x.IsBreak).Select(x => x.Day).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            foreach (var sectionOfferings in problem.Offerings.GroupBy(x => x.Section.Id))
            {
                var section = sectionOfferings.First().Section;
                var offeringRows = sectionOfferings.ToList();
                var nonLabPeriods = offeringRows.Sum(x => x.LectureHours + x.TutorialHours);
                var wholeSectionLabPeriods = offeringRows.Where(x => !problem.BatchLabOfferings.Any(batch => batch.CourseOfferingId == x.Id)).Sum(x => x.LabHours);
                var batchLabPeriods = problem.BatchLabOfferings
                    .Where(x => x.Batch.SectionId == section.Id)
                    .GroupBy(x => x.Batch.Id)
                    .Select(x => x.Sum(batch => batch.LabHours))
                    .DefaultIfEmpty(0)
                    .Max();
                var requiredPeriods = nonLabPeriods + wholeSectionLabPeriods + batchLabPeriods;
                if (requiredPeriods > availableTeachingPeriods)
                    messages.Add($"{section.DisplayName} requires {requiredPeriods} weekly class periods, but only {availableTeachingPeriods} non-break periods are configured. Add teaching periods or reduce this section's required course hours.");
            }

            foreach (var subjectOfferingGroup in problem.Offerings.GroupBy(x => (x.Section.Id, x.Subject.Id)))
            {
                var offering = subjectOfferingGroup.First();
                if (subjectOfferingGroup.Sum(x => x.LectureHours + x.TutorialHours) > availableDays)
                    messages.Add($"{offering.Subject.Code} requires more than one lecture/tutorial on a day in {offering.Section.DisplayName}, but only {availableDays} teaching days are configured.");
                if (subjectOfferingGroup.Where(x => !problem.BatchLabOfferings.Any(batch => batch.CourseOfferingId == x.Id)).Sum(x => x.LabHours) / 2 > availableDays)
                    messages.Add($"{offering.Subject.Code} requires more than one lab session on a day in {offering.Section.DisplayName}, but only {availableDays} teaching days are configured.");
            }
            foreach (var batchOffering in problem.BatchLabOfferings)
                if (batchOffering.LabHours / 2 > availableDays)
                {
                    var offering = problem.Offerings.FirstOrDefault(x => x.Id == batchOffering.CourseOfferingId);
                    messages.Add($"{offering?.Subject.Code ?? "Lab"} requires more than one lab session on a day for batch {batchOffering.Batch.Name}, but only {availableDays} teaching days are configured.");
                }

        }

        messages.AddRange(ValidateParallelDivisionSubjects(problem));

        foreach (var offering in problem.Offerings)
        {
            if (!offering.Section.IsActive) messages.Add($"{offering.Subject.Code} references an inactive section.");
            if (offering.LectureHours < 0 || offering.LabHours < 0 || offering.TutorialHours < 0) messages.Add($"{offering.Subject.Code} has negative teaching hours.");
            if (offering.Subject.RequiresConsecutivePeriods && offering.Subject.DefaultSessionDuration < 1) messages.Add($"{offering.Subject.Code} must have a positive consecutive session duration.");
            const int labDuration = 2;
            foreach (var (type, hours) in new[] { (SessionType.Lecture, offering.LectureHours), (SessionType.Lab, offering.LabHours), (SessionType.Tutorial, offering.TutorialHours) })
            {
                var duration = type == SessionType.Lab ? labDuration : 1;
                if (hours >= 0 && duration > 0 && hours % duration != 0 && !problem.BatchLabOfferings.Any(x => x.CourseOfferingId == offering.Id && type == SessionType.Lab))
                    messages.Add($"{offering.Subject.Code} {type} hours must divide into {duration}-period sessions.");
            }
            if (offering.LabHours > 0 && !problem.BatchLabOfferings.Any(x => x.CourseOfferingId == offering.Id) && !HasLabRoom(problem, offering))
                messages.Add($"No compatible lab exists for {offering.Subject.Code}.");
        }
        foreach (var batchOffering in problem.BatchLabOfferings)
        {
            var offering = problem.Offerings.FirstOrDefault(x => x.Id == batchOffering.CourseOfferingId);
            if (offering == null) { messages.Add($"Batch lab requirement references missing course offering {batchOffering.CourseOfferingId}."); continue; }
            if (!batchOffering.Batch.IsActive) messages.Add($"Batch {batchOffering.Batch.Name} is inactive.");
            if (batchOffering.Batch.SectionId != offering.Section.Id) messages.Add($"Batch {batchOffering.Batch.Name} does not belong to {offering.Section.Name}.");
            if (batchOffering.LabHours < 0) messages.Add($"Batch {batchOffering.Batch.Name} has negative lab hours.");
            const int duration = 2;
            if (batchOffering.LabHours >= 0 && duration > 0 && batchOffering.LabHours % duration != 0) messages.Add($"{offering.Subject.Code} lab hours for batch {batchOffering.Batch.Name} must divide into {duration}-period sessions.");
            if (batchOffering.LabHours > 0 && !HasLabRoom(problem, offering))
                messages.Add($"No compatible lab exists for {offering.Subject.Code} and batch {batchOffering.Batch.Name}.");
        }
        return messages;
    }

    private static List<string> ValidateParallelDivisionSubjects(TimetableProblem problem)
    {
        var messages = new List<string>();
        var offeringsBySection = problem.Offerings.GroupBy(x => x.Section.Id).ToDictionary(x => x.Key, x => x.ToList());
        var sections = problem.Offerings.Select(x => x.Section).DistinctBy(x => x.Id).ToList();
        for (var leftIndex = 0; leftIndex < sections.Count; leftIndex++)
        for (var rightIndex = leftIndex + 1; rightIndex < sections.Count; rightIndex++)
        {
            var leftSection = sections[leftIndex];
            var rightSection = sections[rightIndex];
            if (!SameCohort(leftSection, rightSection) || !IsDivisionPair(leftSection.Name, rightSection.Name)) continue;

            var leftSubjects = offeringsBySection[leftSection.Id]
                .Where(x => x.LectureHours + x.TutorialHours > 0)
                .GroupBy(x => x.Subject.Id)
                .ToDictionary(x => x.Key, x => (Code: x.First().Subject.Code, Hours: x.Sum(o => o.LectureHours + o.TutorialHours)));
            var rightSubjects = offeringsBySection[rightSection.Id]
                .Where(x => x.LectureHours + x.TutorialHours > 0)
                .GroupBy(x => x.Subject.Id)
                .ToDictionary(x => x.Key, x => (Code: x.First().Subject.Code, Hours: x.Sum(o => o.LectureHours + o.TutorialHours)));

            foreach (var subjectId in leftSubjects.Keys.Union(rightSubjects.Keys))
            {
                if (!leftSubjects.TryGetValue(subjectId, out var left))
                {
                    messages.Add($"Parallel divisions {leftSection.DisplayName} and {rightSection.DisplayName} must have the same lecture/tutorial subjects in matching time slots; {rightSubjects[subjectId].Code} is missing from {leftSection.Name}.");
                    continue;
                }
                if (!rightSubjects.TryGetValue(subjectId, out var right))
                {
                    messages.Add($"Parallel divisions {leftSection.DisplayName} and {rightSection.DisplayName} must have the same lecture/tutorial subjects in matching time slots; {left.Code} is missing from {rightSection.Name}.");
                    continue;
                }
                if (left.Hours != right.Hours)
                    messages.Add($"Parallel divisions {leftSection.DisplayName} and {rightSection.DisplayName} must have equal weekly lecture/tutorial hours for {left.Code} to cover the same time slots.");
            }
        }
        return messages;
    }

    private static bool HasLabRoom(TimetableProblem problem, CourseOffering offering) =>
        problem.Rooms.Any(r => r.IsActive && r.IsLab && (offering.Subject.RequiredRoomType is null || r.Type == offering.Subject.RequiredRoomType));

    private static bool SameCohort(Section left, Section right) => left.CohortKey != null && left.CohortKey == right.CohortKey;

    private static bool IsDivisionPair(string left, string right)
    {
        var a = DivisionSuffix(left);
        var b = DivisionSuffix(right);
        return a is 'A' or 'B' && b is 'A' or 'B' && a != b;
    }

    private static char DivisionSuffix(string name)
    {
        var value = name.Trim();
        if (value.StartsWith("Division", StringComparison.OrdinalIgnoreCase)) value = value[8..].Trim(' ', '-');
        else if (value.StartsWith("Div", StringComparison.OrdinalIgnoreCase)) value = value[3..].Trim(' ', '-');
        var compact = new string(value.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return compact.Length == 0 ? '\0' : compact[^1];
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

    private static List<Session> BuildSessions(TimetableProblem problem, CandidateContext candidateContext)
    {
        var sessions = new List<Session>();
        var handledBatchLabs = new HashSet<(Guid OfferingId, Guid BatchId)>();
        foreach (var offeringGroup in problem.Offerings.GroupBy(x => x.Subject.Id))
        {
            foreach (var offering in offeringGroup)
                AddSessions(sessions, problem, candidateContext, [offering], SessionType.Lecture, offering.LectureHours, []);

            foreach (var offering in offeringGroup)
            {
                AddSessions(sessions, problem, candidateContext, [offering], SessionType.Tutorial, offering.TutorialHours, []);
                var batches = problem.BatchLabOfferings.Where(x => x.CourseOfferingId == offering.Id).ToList();
                if (batches.Count == 0) AddSessions(sessions, problem, candidateContext, [offering], SessionType.Lab, offering.LabHours, []);
                else
                {
                    foreach (var batchOffering in batches)
                    {
                        if (!handledBatchLabs.Add((offering.Id, batchOffering.Batch.Id))) continue;
                        var pairedOffering = problem.Offerings.FirstOrDefault(other => other.Id != offering.Id && other.Subject.Id == offering.Subject.Id && SameCohort(offering.Section, other.Section) && IsDivisionPair(offering.Section.Name, other.Section.Name));
                        var pairedBatch = pairedOffering == null ? null : problem.BatchLabOfferings.FirstOrDefault(other => other.CourseOfferingId == pairedOffering.Id && !handledBatchLabs.Contains((other.CourseOfferingId, other.Batch.Id)) && other.LabHours == batchOffering.LabHours && IsMatchingBatchPair(batchOffering.Batch.Name, other.Batch.Name));
                        if (pairedBatch != null)
                        {
                            handledBatchLabs.Add((pairedBatch.CourseOfferingId, pairedBatch.Batch.Id));
                            var leftSession = AddSessions(sessions, problem, candidateContext, [offering], SessionType.Lab, batchOffering.LabHours, [batchOffering.Batch]);
                            var rightSession = AddSessions(sessions, problem, candidateContext, [pairedOffering!], SessionType.Lab, pairedBatch.LabHours, [pairedBatch.Batch]);
                            if (leftSession is not null && rightSession is not null)
                            {
                                var sharedPlacements = CreateCandidates(problem, candidateContext, [offering, pairedOffering!],
                                    SessionType.Lab, 2, [batchOffering.Batch, pairedBatch.Batch]).ToList();
                                leftSession.PairedSession = rightSession;
                                leftSession.Candidates.AddRange(sharedPlacements);
                                rightSession.Candidates.AddRange(sharedPlacements);
                            }
                        }
                        else
                        {
                            AddSessions(sessions, problem, candidateContext, [offering], SessionType.Lab, batchOffering.LabHours, [batchOffering.Batch]);
                        }
                    }
                }
            }
        }
        return sessions;
    }

    private static Session? AddSessions(List<Session> sessions, TimetableProblem problem, CandidateContext candidateContext, CourseOffering[] offerings, SessionType type, int hours, IReadOnlyList<LabBatch> batches)
    {
        var offering = offerings[0];
        var duration = type == SessionType.Lab ? 2 : 1;
        if (duration < 1 || hours % duration != 0) return null;
        var requiredCount = hours / duration;
        if (requiredCount == 0) return null;
        var candidates = CreateCandidates(problem, candidateContext, offerings, type, duration, batches).ToList();
        var session = new Session(sessions.Count, offering.Subject, type, batches, requiredCount, candidates);
        sessions.Add(session);
        return session;
    }

    private static IEnumerable<CandidatePlacement> CreateCandidates(TimetableProblem problem, CandidateContext context, CourseOffering[] offerings, SessionType sessionType, int duration, IReadOnlyList<LabBatch> batches)
    {
        if (sessionType == SessionType.Lab && batches.Count > SolutionValidator.MaximumBatchesPerLabSession)
            yield break;

        var offering = offerings[0];
        var sectionBlocked = new HashSet<Guid>();
        foreach (var sectionId in offerings.Select(x => x.Section.Id).Distinct())
            if (context.SectionUnavailable.TryGetValue(sectionId, out var unavailableSectionPeriods))
                sectionBlocked.UnionWith(unavailableSectionPeriods);
        var compatibleRooms = problem.Rooms.Where(x => x.IsActive && IsRoomCompatible(x, offering.Subject, sessionType)
            && (batches.Count <= 1 && offerings.Length <= 1 || x.AllowCombinedLab)).ToList();
        foreach (var start in context.TeachingPeriods)
        {
            if (!context.OccupiedByStartAndDuration.TryGetValue((start.Id, duration), out var occupied) ||
                occupied.Any(x => sectionBlocked.Contains(x.Id))) continue;
            var occupiedPeriodIds = occupied.Select(x => x.Id).ToArray();
            foreach (var room in compatibleRooms)
            {
                if (context.RoomUnavailable.TryGetValue(room.Id, out var unavailableRoomPeriods) && occupiedPeriodIds.Any(unavailableRoomPeriods.Contains)) continue;
                var sharedOfferings = offerings.Length > 1
                    ? offerings.ToList()
                    : null;
                var entry = new TimetableEntry(Guid.NewGuid(), offering, room, start, duration, sessionType,
                    Batch: batches.Count > 0 ? batches[0] : null, CombinedBatches: batches.Count > 1 ? batches : null,
                    SharedOfferings: sharedOfferings);
                yield return new CandidatePlacement(entry, occupiedPeriodIds);
            }
        }
    }

    private static Dictionary<Guid, HashSet<Guid>> BuildUnavailableByResource(IEnumerable<Availability> availability) =>
        availability.Where(x => x.Type == AvailabilityType.Unavailable)
            .GroupBy(x => x.ResourceId)
            .ToDictionary(x => x.Key, x => x.Select(row => row.TimePeriodId).ToHashSet());

    private static List<FacultyChoice> CreateFacultyChoices(TimetableProblem problem, CandidateContext context, TimetableEntry entry, CourseOffering? offeringScope)
    {
        IReadOnlyList<CourseOffering> relevantOfferings = offeringScope is null ? entry.CoveredOfferings : [offeringScope];
        var possibleFacultyByOffering = relevantOfferings.Select(offering =>
        {
            var ids = context.EligibilityByOffering.GetValueOrDefault(offering.Id)?.Keys.ToHashSet() ?? [];
            if (!problem.EnforceFacultyQualifications)
            {
                if (offering.Faculty is not null) ids.Add(offering.Faculty.Id);
                if (offering.CoFaculty is not null) ids.Add(offering.CoFaculty.Id);
            }
            return ids;
        }).ToList();
        var eligibleFacultyIds = possibleFacultyByOffering.Count == 0
            ? new HashSet<Guid>()
            : possibleFacultyByOffering.Skip(1).Aggregate(possibleFacultyByOffering[0], (eligible, offering) =>
            {
                eligible.IntersectWith(offering);
                return eligible;
            });
        var explicitlyAssignedFacultyIds = problem.TimeSlotRules
            .Where(x => x.IsLocked && x.TimePeriodId == entry.StartPeriod.Id && x.SubjectId == entry.Subject.Id &&
                relevantOfferings.Any(offering => offering.Section.Id == x.SectionId) && x.FacultyId.HasValue)
            .Select(x => x.FacultyId!.Value)
            .ToHashSet();
        eligibleFacultyIds.UnionWith(explicitlyAssignedFacultyIds);
        var hasFacultyPreferenceForOffering = relevantOfferings.Any(offering =>
            context.EligibilityByOffering.TryGetValue(offering.Id, out var eligibilities) &&
            eligibilities.Values.Any(rank => rank.HasValue));
        var unavailable = context.FacultyUnavailable;
        var occupiedPeriodIds = context.OccupiedByStartAndDuration
            .GetValueOrDefault((entry.StartPeriod.Id, entry.Duration))?
            .Select(x => x.Id)
            .ToArray() ?? [];
        var choices = problem.Faculty
            .Where(faculty => faculty.IsActive &&
                eligibleFacultyIds.Contains(faculty.Id) &&
                (!unavailable.TryGetValue(faculty.Id, out var unavailablePeriods) ||
                    !occupiedPeriodIds.Any(unavailablePeriods.Contains)))
            .Select(faculty =>
            {
                var ranks = relevantOfferings
                    .Select(offering => context.EligibilityByOffering.GetValueOrDefault(offering.Id))
                    .Where(eligibilities => eligibilities is not null && eligibilities.ContainsKey(faculty.Id))
                    .Select(eligibilities => eligibilities![faculty.Id])
                    .Where(rank => rank.HasValue)
                    .Select(rank => rank!.Value)
                    .ToList();
                int? rank = ranks.Count == 0 ? null : ranks.Min();
                if (!rank.HasValue && !hasFacultyPreferenceForOffering)
                {
                    if (relevantOfferings.Any(x => x.Faculty?.Id == faculty.Id)) rank = 1;
                    else if (relevantOfferings.Any(x => x.CoFaculty?.Id == faculty.Id)) rank = 2;
                }
                var preferenceCost = rank switch { 1 => 0, 2 => 1, 3 => 2, 4 => 3, 5 => 4, _ => 5 };
                return new FacultyChoice(faculty, preferenceCost);
            })
            .OrderBy(x => x.PreferenceCost)
            .ThenBy(x => x.Faculty!.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x => x.Faculty!.Id)
            .ToList();

        // Leaving a class unassigned is always allowed; assignment is best-effort.
        choices.Add(new FacultyChoice(null, 0));
        return choices;
    }

    private static void AddFacultyConflicts(CpModel model, IEnumerable<Candidate> candidates)
    {
        var rows = candidates.SelectMany(candidate => candidate.FacultyChoices
            .Where(choice => choice.Faculty is not null)
            .SelectMany(choice => candidate.OccupiedPeriodIds.Select(period =>
                (FacultyId: choice.Faculty!.Id, PeriodId: period, choice.Variable))));
        foreach (var group in rows.GroupBy(x => (x.FacultyId, x.PeriodId)))
            model.Add(LinearExpr.Sum(group.Select(x => x.Variable)) <= 1);
    }

    private static void AddFacultyMaximumHours(CpModel model, IEnumerable<Candidate> candidates, IReadOnlyList<Faculty> faculty)
    {
        var candidateRows = candidates.ToList();
        foreach (var member in faculty.Where(x => x.IsActive))
        {
            var assignments = candidateRows.SelectMany(candidate => candidate.FacultyChoices
                .Where(choice => choice.Faculty?.Id == member.Id)
                .Select(choice => LinearExpr.Term(choice.Variable, candidate.Entry.Duration)))
                .ToArray();
            if (assignments.Length > 0)
                model.Add(LinearExpr.Sum(assignments) <= Math.Max(0, member.MaximumWeeklyHours));
        }
    }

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

    private static void AddSynchronizedLabPairSlots(CpModel model, IEnumerable<Candidate> candidates, TimetableProblem problem)
    {
        var sectionsById = problem.Offerings.Select(x => x.Section).DistinctBy(x => x.Id).ToDictionary(x => x.Id);
        var pairRows = new List<(string CohortKey, string PairKey)>();
        foreach (var batchOffering in problem.BatchLabOfferings.Where(x => x.LabHours > 0))
        {
            if (!sectionsById.TryGetValue(batchOffering.Batch.SectionId, out var section) ||
                string.IsNullOrWhiteSpace(section.CohortKey) || DivisionSuffix(section.Name) is not ('A' or 'B')) continue;
            pairRows.Add((section.CohortKey, LabBatchPairKey(batchOffering.Batch.Name)));
        }

        var pairsByCohort = pairRows.Distinct().GroupBy(x => x.CohortKey)
            .Where(group => group.Select(x => x.PairKey).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1);
        var labCandidates = candidates.Where(x => x.Entry.SessionType == SessionType.Lab).ToList();
        var candidateRows = labCandidates
            .SelectMany(candidate => candidate.Entry.AttendingBatches
                .Where(batch => sectionsById.TryGetValue(batch.SectionId, out var section) &&
                    !string.IsNullOrWhiteSpace(section.CohortKey) && DivisionSuffix(section.Name) is 'A' or 'B')
                .Select(batch =>
                {
                    var section = sectionsById[batch.SectionId];
                    return (CohortKey: section.CohortKey!, PairKey: LabBatchPairKey(batch.Name),
                        PeriodId: candidate.Entry.StartPeriod.Id, Candidate: candidate);
                }))
            .ToList();

        foreach (var cohort in pairsByCohort)
        foreach (var periodId in labCandidates.Select(x => x.Entry.StartPeriod.Id).Distinct())
        {
            var scheduledByPair = new List<BoolVar>();
            foreach (var pairKey in cohort.Select(x => x.PairKey).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var variables = candidateRows
                    .Where(x => string.Equals(x.CohortKey, cohort.Key, StringComparison.Ordinal) &&
                        string.Equals(x.PairKey, pairKey, StringComparison.OrdinalIgnoreCase) && x.PeriodId == periodId)
                    .Select(x => x.Candidate.Variable)
                    .Distinct()
                    .ToArray();
                var scheduled = model.NewBoolVar($"lab_pair_{cohort.Key}_{pairKey}_{periodId}");
                if (variables.Length == 0)
                {
                    model.Add(scheduled == 0);
                }
                else
                {
                    var selectedPairLabs = LinearExpr.Sum(variables);
                    model.Add(selectedPairLabs <= LinearExpr.Term(scheduled, variables.Length));
                    model.Add(scheduled <= selectedPairLabs);
                }
                scheduledByPair.Add(scheduled);
            }

            for (var index = 1; index < scheduledByPair.Count; index++)
                model.Add(scheduledByPair[index] == scheduledByPair[0]);
        }
    }

    private static string LabBatchPairKey(string batchName)
    {
        var normalized = NormalizeBatch(batchName);
        return normalized.Length > 1 && normalized[0] is 'A' or 'B' ? normalized[1..] : normalized;
    }

    private static void AddDailySubjectConstraints(CpModel model, IEnumerable<Candidate> candidates)
    {
        var audienceCandidates = candidates.SelectMany(candidate =>
        {
            var batchIds = candidate.Entry.AttendingBatches.Count == 0
                ? new Guid?[] { null }
                : candidate.Entry.AttendingBatches.Select(x => (Guid?)x.Id).ToArray();
            return candidate.Entry.CoveredOfferings.SelectMany(offering => batchIds.Select(batchId =>
                (Key: (SectionId: offering.Section.Id, SubjectId: candidate.Entry.Subject.Id,
                    Day: candidate.Entry.StartPeriod.Day.ToUpperInvariant(), BatchId: batchId), Candidate: candidate)));
        });
        foreach (var group in audienceCandidates.GroupBy(x => x.Key))
        {
            var variables = group.Select(x => x.Candidate).DistinctBy(x => x.Entry.Id).Select(x => x.Variable).ToArray();
            model.Add(LinearExpr.Sum(variables) <= 1);
        }
    }

    private static List<IntVar> AddLabSubjectRepetitionSoftConstraints(CpModel model, IEnumerable<Candidate> candidates)
    {
        var labSubjectSlots = candidates
            .Where(candidate => candidate.Entry.SessionType == SessionType.Lab)
            .SelectMany(candidate => candidate.Entry.CoveredOfferings.Select(offering =>
                (SectionId: offering.Section.Id, PeriodId: candidate.Entry.StartPeriod.Id,
                    SubjectId: candidate.Entry.Subject.Id, Candidate: candidate)));

        var repetitions = new List<IntVar>();
        foreach (var group in labSubjectSlots.GroupBy(x => (x.SectionId, x.PeriodId, x.SubjectId)))
        {
            var variables = group.Select(x => x.Candidate.Variable).Distinct().ToArray();
            if (variables.Length <= 1) continue;

            var repeatedSessions = model.NewIntVar(0, variables.Length - 1,
                $"repeated_lab_subject_{group.Key.SectionId}_{group.Key.PeriodId}_{group.Key.SubjectId}");
            model.Add(LinearExpr.Term(repeatedSessions, 1) >= LinearExpr.Sum(variables) - 1);
            repetitions.Add(repeatedSessions);
        }

        return repetitions;
    }

    private static List<IntVar> AddDailyLabBlockSoftConstraints(CpModel model, IEnumerable<Candidate> candidates)
    {
        var labCandidates = candidates.Where(x => x.Entry.SessionType == SessionType.Lab).ToList();
        var extraLabBlocks = new List<IntVar>();
        var sectionIds = labCandidates.SelectMany(x => x.Entry.CoveredOfferings.Select(o => o.Section.Id)).Distinct();
        foreach (var sectionId in sectionIds)
        foreach (var dayGroup in labCandidates
                     .Where(x => x.Entry.CoveredOfferings.Any(o => o.Section.Id == sectionId))
                     .GroupBy(x => x.Entry.StartPeriod.Day, StringComparer.OrdinalIgnoreCase))
        {
            var starts = dayGroup.GroupBy(x => x.Entry.StartPeriod.Id).ToList();
            if (starts.Count <= 1) continue;

            var blockIndicators = new List<BoolVar>(starts.Count);
            foreach (var startGroup in starts)
            {
                var variables = startGroup.Select(x => x.Variable).Distinct().ToArray();
                var indicator = model.NewBoolVar($"lab_block_{sectionId}_{startGroup.Key}");
                var scheduledCandidates = LinearExpr.Sum(variables);
                model.Add(scheduledCandidates <= LinearExpr.Term(indicator, variables.Length));
                model.Add(indicator <= scheduledCandidates);
                blockIndicators.Add(indicator);
            }

            // Several disjoint batch labs at the same start count as one block. Prefer no
            // additional blocks for a division on a day, but permit them when weekly
            // requirements cannot fit within one block per day.
            var extraBlocks = model.NewIntVar(0, starts.Count - 1, $"extra_lab_blocks_{sectionId}_{dayGroup.Key}");
            model.Add(LinearExpr.Term(extraBlocks, 1) >= LinearExpr.Sum(blockIndicators) - 1);
            extraLabBlocks.Add(extraBlocks);
        }

        return extraLabBlocks;
    }

    private static void AddParallelDivisionSubjectSlotConstraints(CpModel model, IEnumerable<Candidate> candidates, TimetableProblem problem)
    {
        var materializedCandidates = candidates.ToList();
        var offeringsBySection = problem.Offerings.GroupBy(x => x.Section.Id).ToDictionary(x => x.Key, x => x.ToList());
        var sections = problem.Offerings.Select(x => x.Section).DistinctBy(x => x.Id).ToList();
        var periods = problem.Periods.Where(x => !x.IsBreak).ToList();
        for (var leftIndex = 0; leftIndex < sections.Count; leftIndex++)
        for (var rightIndex = leftIndex + 1; rightIndex < sections.Count; rightIndex++)
        {
            var leftSection = sections[leftIndex];
            var rightSection = sections[rightIndex];
            if (!SameCohort(leftSection, rightSection) || !IsDivisionPair(leftSection.Name, rightSection.Name)) continue;

            var leftSubjectIds = offeringsBySection[leftSection.Id].Where(x => x.LectureHours + x.TutorialHours > 0).Select(x => x.Subject.Id).ToHashSet();
            var rightSubjectIds = offeringsBySection[rightSection.Id].Where(x => x.LectureHours + x.TutorialHours > 0).Select(x => x.Subject.Id).ToHashSet();
            foreach (var subjectId in leftSubjectIds.Intersect(rightSubjectIds))
            foreach (var period in periods)
            {
                var leftVariables = materializedCandidates.Where(x => (x.Entry.SessionType is SessionType.Lecture or SessionType.Tutorial) &&
                        x.Entry.StartPeriod.Id == period.Id &&
                        x.Entry.CoveredOfferings.Any(o => o.Section.Id == leftSection.Id && o.Subject.Id == subjectId))
                    .Select(x => x.Variable).ToArray();
                var rightVariables = materializedCandidates.Where(x => (x.Entry.SessionType is SessionType.Lecture or SessionType.Tutorial) &&
                        x.Entry.StartPeriod.Id == period.Id &&
                        x.Entry.CoveredOfferings.Any(o => o.Section.Id == rightSection.Id && o.Subject.Id == subjectId))
                    .Select(x => x.Variable).ToArray();
                model.Add(SumOrZero(leftVariables) == SumOrZero(rightVariables));
            }
        }
    }

    private static LinearExpr SumOrZero(IEnumerable<BoolVar> variables)
    {
        var materialized = variables.ToArray();
        return materialized.Length == 0 ? LinearExpr.Constant(0) : LinearExpr.Sum(materialized);
    }

    private static void AddSectionConflicts(CpModel model, IEnumerable<Candidate> candidates)
    {
        var rows = candidates.SelectMany(candidate => candidate.Entry.CoveredOfferings
            .Select(x => x.Section.Id).Distinct()
            .SelectMany(sectionId => candidate.OccupiedPeriodIds.Select(period => (Candidate: candidate, SectionId: sectionId, PeriodId: period))));
        foreach (var sectionPeriod in rows.GroupBy(x => (x.SectionId, x.PeriodId)))
        {
            var wholeSection = new List<Candidate>();
            var batches = new Dictionary<Guid, List<Candidate>>();
            foreach (var item in sectionPeriod)
            {
                var candidate = item.Candidate;
                var attendingBatches = candidate.Entry.AttendingBatches;
                if (attendingBatches.Count == 0)
                {
                    wholeSection.Add(candidate);
                    continue;
                }

                foreach (var batch in attendingBatches)
                {
                    if (!batches.TryGetValue(batch.Id, out var batchCandidates))
                        batches.Add(batch.Id, batchCandidates = []);
                    batchCandidates.Add(candidate);
                }
            }

            if (wholeSection.Count > 1)
                model.Add(LinearExpr.Sum(wholeSection.Select(x => x.Variable)) <= 1);
            foreach (var batchCandidates in batches.Values)
            {
                if (wholeSection.Count > 0) batchCandidates.AddRange(wholeSection);
                if (batchCandidates.Count > 1)
                    model.Add(LinearExpr.Sum(batchCandidates.Select(x => x.Variable)) <= 1);
            }
        }
    }

    private static bool MatchesLock(TimetableEntry candidate, TimetableEntry locked) =>
        candidate.CoveredOfferings.Any(x => x.Id == locked.Offering.Id) && candidate.SessionType == locked.SessionType &&
        candidate.Room.Id == locked.Room.Id && candidate.StartPeriod.Id == locked.StartPeriod.Id &&
        candidate.Duration == locked.Duration &&
        (locked.AttendingBatches.Count == 0 && locked.SessionType == SessionType.Lab ||
         candidate.AttendingBatches.Where(batch => locked.CoveredOfferings.Any(offering => offering.Section.Id == batch.SectionId))
            .Select(x => x.Id).ToHashSet().SetEquals(locked.AttendingBatches.Select(x => x.Id)));

    private static void RemovePlacementsConflictingWithLocks(List<Session> sessions, TimetableProblem problem)
    {
        var lockedPlacements = problem.LockedEntries.Where(x => x.IsLocked)
            .Select(entry => new LockedPlacement(entry,
                SolutionValidator.OccupiedPeriodIds(entry, problem.Periods).ToHashSet(),
                entry.CoveredOfferings.Select(x => x.Section.Id).ToHashSet(),
                entry.AttendingBatches.Select(x => x.Id).ToHashSet()))
            .Where(x => x.OccupiedPeriodIds.Count > 0)
            .ToList();
        if (lockedPlacements.Count == 0) return;

        var lockedByPeriod = new Dictionary<Guid, List<LockedPlacement>>();
        foreach (var locked in lockedPlacements)
        foreach (var periodId in locked.OccupiedPeriodIds)
        {
            if (!lockedByPeriod.TryGetValue(periodId, out var periodLocks))
                lockedByPeriod.Add(periodId, periodLocks = []);
            periodLocks.Add(locked);
        }

        foreach (var session in sessions)
        {
            session.Candidates.RemoveAll(candidate =>
            {
                foreach (var periodId in candidate.OccupiedPeriodIds)
                {
                    if (!lockedByPeriod.TryGetValue(periodId, out var periodLocks)) continue;
                    foreach (var locked in periodLocks)
                        if (!MatchesLock(candidate.Entry, locked.Entry) && ConflictsWithLock(candidate.Entry, locked))
                            return true;
                }
                return false;
            });
        }
    }

    private static bool ConflictsWithLock(TimetableEntry candidate, LockedPlacement locked)
    {
        if (candidate.Room.Id == locked.Entry.Room.Id) return true;
        if (candidate.AttendingBatches.Any(x => locked.BatchIds.Contains(x.Id))) return true;
        return candidate.CoveredOfferings.Any(x => locked.SectionIds.Contains(x.Section.Id)) &&
            (candidate.AttendingBatches.Count == 0 || locked.BatchIds.Count == 0);
    }

    private static void AddPreferenceObjective(CpModel model, IEnumerable<Candidate> candidates,
        IReadOnlyCollection<Session> sessions, List<IntVar> extraLabBlocks, List<IntVar> labSubjectRepetitions,
        TimetableProblem problem, SolverSettings settings)
    {
        var terms = new List<LinearExpr>();
        var candidateRows = candidates.ToList();
        var preferredLectureRoomBySection = problem.PreferredLectureRoomBySection;
        var preferredLabRoomPrefixBySection = problem.PreferredLabRoomPrefixBySection;
        var roomAvailability = problem.RoomAvailability.ToLookup(row => row.ResourceId);
        var sectionAvailability = problem.SectionAvailability.ToLookup(row => row.ResourceId);
        var facultyAvailability = problem.FacultyAvailability.ToLookup(row => row.ResourceId);
        var maximumPlacementAvailabilityPenalty = 0;
        var maximumFacultyAvailabilityPenalty = 0;
        var softRuleCount = 0;
        foreach (var rule in problem.TimeSlotRules.Where(rule => !rule.IsLocked))
        {
            var placements = candidateRows.Where(candidate => candidate.Entry.StartPeriod.Id == rule.TimePeriodId &&
                candidate.Entry.Subject.Id == rule.SubjectId && candidate.Entry.CoveredOfferings.Any(offering => offering.Section.Id == rule.SectionId));
            var matches = rule.FacultyId is Guid facultyId
                ? placements.SelectMany(candidate => candidate.FacultyChoices.Where(choice => choice.Faculty?.Id == facultyId &&
                    (choice.OfferingId is null || candidate.Entry.CoveredOfferings.Any(offering =>
                        offering.Id == choice.OfferingId && offering.Section.Id == rule.SectionId))).Select(choice => choice.Variable))
                : placements.Select(candidate => candidate.Variable);
            var missed = model.NewBoolVar($"soft_slot_{softRuleCount++}");
            var matchedCount = SumOrZero(matches.Distinct());
            model.Add(matchedCount >= 1).OnlyEnforceIf(missed.Not());
            model.Add(matchedCount == 0).OnlyEnforceIf(missed);
            terms.Add(missed);
        }
        // Favor sharing an eligible lab when the other scheduling preferences tie.
        terms.AddRange(candidateRows.Where(x => x.Entry.SessionType == SessionType.Lab)
            .Select(x => LinearExpr.Term(x.Variable, 1)));
        foreach (var candidate in candidateRows)
        {
            var availabilityPenalty = AvailabilityPreferencePenalty(roomAvailability, candidate.Entry.Room.Id, candidate.OccupiedPeriodIds)
                + candidate.Entry.CoveredOfferings.Select(offering => offering.Section.Id).Distinct()
                    .Sum(sectionId => AvailabilityPreferencePenalty(sectionAvailability, sectionId, candidate.OccupiedPeriodIds));
            maximumPlacementAvailabilityPenalty = Math.Max(maximumPlacementAvailabilityPenalty, availabilityPenalty);
            if (availabilityPenalty > 0) terms.Add(LinearExpr.Term(candidate.Variable, availabilityPenalty));
            foreach (var choice in candidate.FacultyChoices.Where(choice => choice.Faculty is not null))
            {
                var facultyPenalty = AvailabilityPreferencePenalty(facultyAvailability, choice.Faculty!.Id, candidate.OccupiedPeriodIds);
                maximumFacultyAvailabilityPenalty = Math.Max(maximumFacultyAvailabilityPenalty, facultyPenalty);
                if (facultyPenalty > 0) terms.Add(LinearExpr.Term(choice.Variable, facultyPenalty));
            }
            foreach (var offering in candidate.Entry.CoveredOfferings)
            {
                if (candidate.Entry.SessionType == SessionType.Lecture &&
                    preferredLectureRoomBySection.TryGetValue(offering.Section.Id, out var preferredRoomId) &&
                    candidate.Entry.Room.Id != preferredRoomId)
                    terms.Add(LinearExpr.Term(candidate.Variable, settings.PreferredLectureRoomWeight));
                if (candidate.Entry.SessionType == SessionType.Lab &&
                    preferredLabRoomPrefixBySection.TryGetValue(offering.Section.Id, out var preferredPrefix) &&
                    !candidate.Entry.Room.Name.StartsWith(preferredPrefix, StringComparison.OrdinalIgnoreCase))
                    terms.Add(LinearExpr.Term(candidate.Variable, settings.PreferredLabRoomZoneWeight));
            }
        }
        var selectedSessionsUpperBound = sessions.Sum(x => (long)x.RequiredCount);
        var offeringsPerCandidateUpperBound = Math.Max(1, candidateRows.Select(x => x.Entry.CoveredOfferings.Count).DefaultIfEmpty(1).Max());
        var maximumRoomPreferenceWeight = Math.Max(Math.Abs((long)settings.PreferredLectureRoomWeight), Math.Abs((long)settings.PreferredLabRoomZoneWeight));
        var maximumSoftPreferenceCost = softRuleCount + selectedSessionsUpperBound *
            (maximumPlacementAvailabilityPenalty + (long)offeringsPerCandidateUpperBound * maximumFacultyAvailabilityPenalty);
        var maximumRoomPreferenceCost = selectedSessionsUpperBound * offeringsPerCandidateUpperBound * maximumRoomPreferenceWeight
            + selectedSessionsUpperBound + maximumSoftPreferenceCost;
        var labSubjectRepetitionPenalty = maximumRoomPreferenceCost + 1;
        var maximumLabRepetitionCount = selectedSessionsUpperBound * offeringsPerCandidateUpperBound;
        var maximumSubjectDiversityCost = maximumLabRepetitionCount * labSubjectRepetitionPenalty;
        var dailyLabBlockPenalty = maximumSubjectDiversityCost + maximumRoomPreferenceCost + 1;
        if (labSubjectRepetitions.Count > 0)
            terms.AddRange(labSubjectRepetitions.Select(repetitions => LinearExpr.Term(repetitions, labSubjectRepetitionPenalty)));

        if (extraLabBlocks.Count > 0)
            terms.AddRange(extraLabBlocks.Select(extra => LinearExpr.Term(extra, dailyLabBlockPenalty)));

        var maximumExtraLabBlockCount = selectedSessionsUpperBound * offeringsPerCandidateUpperBound;
        var maximumSchedulingPreferenceCost = maximumExtraLabBlockCount * dailyLabBlockPenalty +
            maximumLabRepetitionCount * labSubjectRepetitionPenalty + maximumRoomPreferenceCost;
        var maximumFacultyChoiceCount = selectedSessionsUpperBound * offeringsPerCandidateUpperBound;
        var facultyRankWeight = maximumSchedulingPreferenceCost + 1;
        var maximumFacultyRankCost = maximumFacultyChoiceCount * 5 * facultyRankWeight;
        var unassignedFacultyPenalty = maximumSchedulingPreferenceCost + maximumFacultyRankCost + 1;
        foreach (var choice in candidateRows.SelectMany(x => x.FacultyChoices))
        {
            if (choice.Faculty is null)
                terms.Add(LinearExpr.Term(choice.Variable, unassignedFacultyPenalty));
            else if (choice.PreferenceCost > 0)
                terms.Add(LinearExpr.Term(choice.Variable, choice.PreferenceCost * facultyRankWeight));
        }

        if (terms.Count > 0) model.Minimize(LinearExpr.Sum(terms));
    }

    private static int AvailabilityPreferencePenalty(ILookup<Guid, Availability> availability, Guid resourceId, IReadOnlyCollection<Guid> occupiedPeriods) =>
        availability[resourceId].Count(row => row.Type == AvailabilityType.Avoid && occupiedPeriods.Contains(row.TimePeriodId) ||
            row.Type == AvailabilityType.Preferred && !occupiedPeriods.Contains(row.TimePeriodId));

    private sealed class CandidateContext
    {
        public CandidateContext(TimetableProblem problem)
        {
            TeachingPeriods = problem.Periods.Where(x => !x.IsBreak)
                .OrderBy(x => DayPriorityByName.TryGetValue(x.Day, out var dayPriority) ? dayPriority : int.MaxValue)
                .ThenBy(x => x.Day, StringComparer.Ordinal).ThenBy(x => x.PeriodNumber).ToList();
            SectionUnavailable = BuildUnavailableByResource(problem.SectionAvailability);
            RoomUnavailable = BuildUnavailableByResource(problem.RoomAvailability);
            FacultyUnavailable = BuildUnavailableByResource(problem.FacultyAvailability);
            EligibilityByOffering = problem.FacultyOfferingEligibilities
                .GroupBy(x => x.CourseOfferingId)
                .ToDictionary(offering => offering.Key, offering => (IReadOnlyDictionary<Guid, int?>)offering
                    .GroupBy(x => x.FacultyId)
                    .ToDictionary(faculty => faculty.Key, faculty => faculty.Where(x => x.PreferenceRank.HasValue)
                        .Select(x => x.PreferenceRank).Min()));

            foreach (var day in problem.Periods.GroupBy(x => x.Day, StringComparer.Ordinal))
            {
                var periods = day.OrderBy(x => x.PeriodNumber).ToArray();
                for (var startIndex = 0; startIndex < periods.Length; startIndex++)
                for (var duration = 1; duration <= 2; duration++)
                {
                    if (startIndex + duration > periods.Length) continue;
                    var occupied = periods.Skip(startIndex).Take(duration).ToArray();
                    if (occupied.Any(x => x.IsBreak) ||
                        occupied.Zip(occupied.Skip(1), (left, right) => right.PeriodNumber == left.PeriodNumber + 1).Any(consecutive => !consecutive)) continue;
                    OccupiedByStartAndDuration[(periods[startIndex].Id, duration)] = occupied;
                }
            }
        }

        public List<TimePeriod> TeachingPeriods { get; }
        public Dictionary<Guid, HashSet<Guid>> SectionUnavailable { get; }
        public Dictionary<Guid, HashSet<Guid>> RoomUnavailable { get; }
        public Dictionary<Guid, HashSet<Guid>> FacultyUnavailable { get; }
        public Dictionary<Guid, IReadOnlyDictionary<Guid, int?>> EligibilityByOffering { get; }
        public Dictionary<(Guid StartPeriodId, int Duration), TimePeriod[]> OccupiedByStartAndDuration { get; } = [];
    }

    private sealed class CandidatePlacement(TimetableEntry entry, Guid[] occupiedPeriodIds)
    {
        public TimetableEntry Entry { get; } = entry;
        public Guid[] OccupiedPeriodIds { get; } = occupiedPeriodIds;
    }

    private sealed class LockedPlacement(TimetableEntry entry, HashSet<Guid> occupiedPeriodIds,
        HashSet<Guid> sectionIds, HashSet<Guid> batchIds)
    {
        public TimetableEntry Entry { get; } = entry;
        public HashSet<Guid> OccupiedPeriodIds { get; } = occupiedPeriodIds;
        public HashSet<Guid> SectionIds { get; } = sectionIds;
        public HashSet<Guid> BatchIds { get; } = batchIds;
    }

    private sealed class Candidate(CandidatePlacement placement, int choicesAtSession)
    {
        public TimetableEntry Entry => placement.Entry;
        public Guid[] OccupiedPeriodIds => placement.OccupiedPeriodIds;
        public int ChoicesAtSession { get; } = choicesAtSession;
        public BoolVar Variable { get; set; } = null!;
        public List<FacultyChoice> FacultyChoices { get; } = [];
    }

    private sealed record FacultyChoice(Faculty? Faculty, int PreferenceCost)
    {
        public Guid? OfferingId { get; init; }
        public BoolVar Variable { get; init; } = null!;
    }

    private sealed class Session(int number, Subject subject, SessionType sessionType, IReadOnlyList<LabBatch> batches, int requiredCount, List<CandidatePlacement> candidates)
    {
        public int Number { get; } = number;
        public Subject Subject { get; } = subject;
        public SessionType SessionType { get; } = sessionType;
        public IReadOnlyList<LabBatch> Batches { get; } = batches;
        public int RequiredCount { get; } = requiredCount;
        public List<CandidatePlacement> Candidates { get; } = candidates;
        public List<Candidate> Variables { get; } = new(candidates.Count);
        public Session? PairedSession { get; set; }
    }
}


namespace TimetableGenerator.Core;

public enum RoomType { Classroom, ComputerLab, ElectronicsLab, PhysicsLab, SeminarHall }
public enum SessionType { Lecture, Lab, Tutorial }
public enum AvailabilityType { Available, Unavailable, Preferred, Avoid }

public sealed record Faculty(Guid Id, string EmployeeCode, string Name, int MinimumWeeklyHours, int TargetWeeklyHours, int MaximumWeeklyHours, bool IsActive = true);
/// <summary>Faculty qualified for one offering, with an optional subject preference rank from 1 to 3.</summary>
public sealed record FacultyOfferingEligibility(Guid FacultyId, Guid CourseOfferingId, int? PreferenceRank = null);
public sealed record Section(Guid Id, string Name, bool IsActive = true, string? CohortKey = null, string? BranchCode = null, int? SemesterNumber = null)
{
    public string DisplayName => BranchCode is null || SemesterNumber is null ? Name : $"{BranchCode} S{SemesterNumber} {Name}";
}
public sealed record LabBatch(Guid Id, Guid SectionId, string Name, bool IsActive = true);
public sealed record Room(Guid Id, string Name, RoomType Type, bool IsLab, bool IsActive = true, bool AllowCombinedLab = false);
public sealed record Subject(Guid Id, string Code, string Name, int DefaultSessionDuration, bool RequiresConsecutivePeriods, RoomType? RequiredRoomType = null);
public sealed record CourseOffering(Guid Id, Subject Subject, Section Section, Faculty? Faculty, int LectureHours, int LabHours, int TutorialHours, Faculty? CoFaculty = null);
/// <summary>Weekly lab hours required for one student batch within a class section.</summary>
public sealed record BatchLabOffering(Guid CourseOfferingId, LabBatch Batch, int LabHours, Faculty? Faculty = null);
public sealed record TimePeriod(Guid Id, string Day, int PeriodNumber, TimeOnly StartTime, TimeOnly EndTime, bool IsBreak = false)
{
    public string Label => $"{Day} P{PeriodNumber} ({StartTime:HH\\:mm}-{EndTime:HH\\:mm})";
}

public sealed record Availability(Guid ResourceId, Guid TimePeriodId, AvailabilityType Type);
public sealed record TimeSlotRule(Guid TimePeriodId, Guid SubjectId, Guid SectionId, Guid? FacultyId, bool IsLocked);
public sealed record TimetableEntry(Guid Id, CourseOffering Offering, Room Room, TimePeriod StartPeriod, int Duration, SessionType SessionType, bool IsLocked = false, string Source = "Generated", LabBatch? Batch = null, IReadOnlyList<LabBatch>? CombinedBatches = null, IReadOnlyList<CourseOffering>? SharedOfferings = null, Faculty? AssignedFaculty = null)
{
    public IReadOnlyList<LabBatch> AttendingBatches => CombinedBatches ?? (Batch is null ? [] : [Batch]);
    public IReadOnlyList<CourseOffering> CoveredOfferings => SharedOfferings ?? [Offering];
    /// <summary>Per-offering faculty assignments for synchronized sessions that use separate teachers.</summary>
    public IReadOnlyDictionary<Guid, Faculty?>? AssignedFacultyByOffering { get; init; }
    /// <summary>Faculty selected with the schedule or changed afterward; null when no assignment fits.</summary>
    public Faculty? Faculty => AssignedFaculty;
    public IReadOnlyList<Faculty> FacultyMembers => AssignedFacultyByOffering is { } assignments
        ? assignments.Values.OfType<Faculty>().DistinctBy(x => x.Id).ToList()
        : AssignedFaculty is null ? [] : [AssignedFaculty];
    public Faculty? FacultyFor(CourseOffering offering) => AssignedFacultyByOffering is { } assignments && assignments.TryGetValue(offering.Id, out var faculty)
        ? faculty
        : AssignedFaculty;
    public string FacultyNames => string.Join(" + ", FacultyMembers.Select(x => x.Name));
    public Section Section => Offering.Section;
    public Subject Subject => Offering.Subject;
}

public sealed class TimetableProblem
{
    public required IReadOnlyList<Faculty> Faculty { get; init; }
    public required IReadOnlyList<Room> Rooms { get; init; }
    public required IReadOnlyList<TimePeriod> Periods { get; init; }
    public required IReadOnlyList<CourseOffering> Offerings { get; init; }
    /// <summary>When true, faculty choices must be mapped to each course offering through its subject qualifications.</summary>
    public bool EnforceFacultyQualifications { get; init; }
    public IReadOnlyList<FacultyOfferingEligibility> FacultyOfferingEligibilities { get; init; } = [];
    public IReadOnlyList<BatchLabOffering> BatchLabOfferings { get; init; } = [];
    public IReadOnlyList<Availability> FacultyAvailability { get; init; } = [];
    public IReadOnlyList<TimeSlotRule> TimeSlotRules { get; init; } = [];
    public IReadOnlyList<Availability> RoomAvailability { get; init; } = [];
    public IReadOnlyList<Availability> SectionAvailability { get; init; } = [];
    /// <summary>Preferred lecture room, keyed by class section ID; other compatible rooms remain eligible.</summary>
    public IReadOnlyDictionary<Guid, Guid> PreferredLectureRoomBySection { get; init; } = new Dictionary<Guid, Guid>();
    /// <summary>Preferred lab room-number prefix, keyed by class section ID; other compatible labs remain eligible.</summary>
    public IReadOnlyDictionary<Guid, string> PreferredLabRoomPrefixBySection { get; init; } = new Dictionary<Guid, string>();
    /// <summary>Room number from each faculty member's designated cabin, used as a soft lab-room preference.</summary>
    public IReadOnlyDictionary<Guid, string> FacultyCabinNumberById { get; init; } = new Dictionary<Guid, string>();
    public IReadOnlyList<TimetableEntry> LockedEntries { get; init; } = [];
}

public sealed record ValidationIssue(string Code, string Message, bool IsError = true);
public sealed class ValidationResult
{
    public List<ValidationIssue> Issues { get; } = [];
    public bool IsValid => Issues.All(x => !x.IsError);
    public void Error(string code, string message) => Issues.Add(new ValidationIssue(code, message));
    public void Warning(string code, string message) => Issues.Add(new ValidationIssue(code, message, false));
}

public sealed class WorkloadCalculator
{
    public static int WeeklyHours(Faculty faculty, IEnumerable<TimetableEntry> entries) => entries.Where(x => x.FacultyMembers.Any(member => member.Id == faculty.Id)).Sum(x => x.Duration);
    public static IReadOnlyDictionary<string, int> DailyHours(Faculty faculty, IEnumerable<TimetableEntry> entries) => entries.Where(x => x.FacultyMembers.Any(member => member.Id == faculty.Id)).GroupBy(x => x.StartPeriod.Day).ToDictionary(x => x.Key, x => x.Sum(y => y.Duration));
}

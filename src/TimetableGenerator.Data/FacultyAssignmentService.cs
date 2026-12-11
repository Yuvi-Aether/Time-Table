using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using TimetableGenerator.Core;

namespace TimetableGenerator.Data;

public sealed record FacultyAssignmentOption(Guid FacultyId, string Name, int? SubjectPreferenceRank)
{
    public string Label => $"{(SubjectPreferenceRank == 1 ? "★ " : string.Empty)}{Name} — {(SubjectPreferenceRank is int rank ? $"Preference {rank}" : "No preference set")}";
}

/// <summary>Faculty eligibility, manual assignment and conflict operations for scheduled entries.</summary>
public sealed class FacultyAssignmentService(AppDbContext context)
{
    public IReadOnlyList<FacultyAssignmentOption> GetEligibleFaculty(Guid timetableEntryId)
    {
        var cellContext = context.TimetableEntries.AsNoTracking()
            .Where(x => x.Id == timetableEntryId)
            .Select(x => new { x.CourseOffering.SubjectId, x.CourseOffering.Section.SemesterId, BranchId = x.CourseOffering.Section.Semester.BranchId })
            .SingleOrDefault();
        if (cellContext == null || !context.ProgramSemesterSubjects.AsNoTracking().Any(x =>
                x.SubjectId == cellContext.SubjectId && x.SemesterId == cellContext.SemesterId && x.BranchId == cellContext.BranchId)) return [];

        var qualifiedFacultyIds = context.FacultySubjects.AsNoTracking()
            .Where(x => x.SubjectId == cellContext.SubjectId && x.Faculty.IsActive)
            .Select(x => x.FacultyId)
            .ToHashSet();
        var preferences = context.FacultyPreferences.AsNoTracking().ToList();
        var ranks = preferences.ToDictionary(x => x.FacultyId, x => PreferenceRank(x, cellContext.SubjectId));
        qualifiedFacultyIds.UnionWith(ranks.Where(x => x.Value.HasValue).Select(x => x.Key));
        var eligibleFacultyIds = qualifiedFacultyIds.ToArray();

        var faculty = context.Faculty.AsNoTracking()
            .Where(x => x.IsActive && eligibleFacultyIds.Contains(x.Id))
            .ToList();
        return faculty
            .Select(x => new FacultyAssignmentOption(x.Id, x.Name, ranks.GetValueOrDefault(x.Id)))
            .OrderBy(x => x.SubjectPreferenceRank ?? int.MaxValue)
            .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x => x.FacultyId)
            .ToList();
    }

    public void AssignFaculty(Guid timetableEntryId, Guid? facultyId)
    {
        var entry = context.TimetableEntries.Include(x => x.CourseOffering).ThenInclude(x => x.Section).ThenInclude(x => x.Semester)
            .Include(x => x.Room).Include(x => x.StartTimePeriod)
            .SingleOrDefault(x => x.Id == timetableEntryId)
            ?? throw new InvalidOperationException("This timetable cell is no longer available.");
        if (facultyId is Guid id)
        {
            var mappedSubject = context.ProgramSemesterSubjects.Any(x => x.SubjectId == entry.CourseOffering.SubjectId &&
                x.SemesterId == entry.CourseOffering.Section.SemesterId && x.BranchId == entry.CourseOffering.Section.Semester.BranchId);
            var eligible = mappedSubject && (context.FacultySubjects.Any(x => x.FacultyId == id && x.SubjectId == entry.CourseOffering.SubjectId && x.Faculty.IsActive) ||
                context.FacultyPreferences.Any(x => x.FacultyId == id && x.Faculty.IsActive &&
                    (x.Preference1SubjectId == entry.CourseOffering.SubjectId ||
                     x.Preference2SubjectId == entry.CourseOffering.SubjectId ||
                     x.Preference3SubjectId == entry.CourseOffering.SubjectId ||
                     x.Preference4SubjectId == entry.CourseOffering.SubjectId ||
                     x.Preference5SubjectId == entry.CourseOffering.SubjectId)));
            if (!eligible) throw new InvalidOperationException("Choose an active faculty member qualified for this subject.");
        }

        entry.FacultyOverrideId = facultyId;
        if (facultyId is Guid assignedFacultyId && entry.SessionType == SessionType.Lab)
        {
            var pairedEntry = FindPairedLabEntry(entry);
            if (pairedEntry != null)
            {
                var otherFaculty = GetEligibleFaculty(pairedEntry.Id)
                    .Where(option => option.FacultyId != assignedFacultyId)
                    .FirstOrDefault(option => IsAvailableForPairedEntry(option.FacultyId, pairedEntry, entry.Id));
                pairedEntry.FacultyOverrideId = otherFaculty?.FacultyId;
            }
        }
        context.SaveChanges();
    }

    private TimetableEntryEntity? FindPairedLabEntry(TimetableEntryEntity entry)
    {
        var currentBatchNames = ReadBatchNames(entry.BatchNamesJson);
        if (currentBatchNames.Length == 0) return null;

        return context.TimetableEntries
            .Include(x => x.CourseOffering).ThenInclude(x => x.Section).ThenInclude(x => x.Semester)
            .Include(x => x.StartTimePeriod)
            .Where(x => x.Id != entry.Id && x.SessionType == SessionType.Lab &&
                x.CourseOffering.SubjectId == entry.CourseOffering.SubjectId &&
                x.CourseOffering.Section.SemesterId == entry.CourseOffering.Section.SemesterId &&
                x.RoomId == entry.RoomId && x.StartTimePeriodId == entry.StartTimePeriodId && x.Duration == entry.Duration)
            .ToList()
            .FirstOrDefault(candidate => IsDivisionPair(entry.CourseOffering.Section.Name, candidate.CourseOffering.Section.Name) &&
                HasMatchingBatchPair(currentBatchNames, ReadBatchNames(candidate.BatchNamesJson)));
    }

    private bool IsAvailableForPairedEntry(Guid facultyId, TimetableEntryEntity target, Guid pairedEntryId)
    {
        var dayPeriods = context.TimePeriods.AsNoTracking()
            .Where(x => x.Day == target.StartTimePeriod.Day)
            .OrderBy(x => x.PeriodNumber)
            .ToList();
        var startIndex = dayPeriods.FindIndex(x => x.Id == target.StartTimePeriodId);
        if (startIndex < 0 || startIndex + target.Duration > dayPeriods.Count) return false;
        var occupiedPeriodIds = dayPeriods.Skip(startIndex).Take(target.Duration).Select(x => x.Id).ToHashSet();
        if (context.Availability.AsNoTracking().Any(x => x.ResourceId == facultyId && x.Type == AvailabilityType.Unavailable && occupiedPeriodIds.Contains(x.TimePeriodId)))
            return false;

        var excludedEntryIds = new HashSet<Guid> { target.Id, pairedEntryId };
        var competingEntries = context.TimetableEntries.AsNoTracking()
            .Include(x => x.StartTimePeriod)
            .Where(x => x.FacultyOverrideId == facultyId && x.CourseOffering.AcademicYearId == target.CourseOffering.AcademicYearId)
            .ToList();
        return competingEntries.All(other => excludedEntryIds.Contains(other.Id) ||
            !string.Equals(other.StartTimePeriod.Day, target.StartTimePeriod.Day, StringComparison.OrdinalIgnoreCase) ||
            other.StartTimePeriod.PeriodNumber >= target.StartTimePeriod.PeriodNumber + target.Duration ||
            target.StartTimePeriod.PeriodNumber >= other.StartTimePeriod.PeriodNumber + other.Duration);
    }

    private static string[] ReadBatchNames(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<string[]>(json)?
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToArray() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static bool HasMatchingBatchPair(IEnumerable<string> leftNames, IEnumerable<string> rightNames) =>
        leftNames.Select(NormalizeBatchName).Any(left => rightNames.Select(NormalizeBatchName)
            .Any(right => left.Length > 1 && right.Length > 1 && left[1..] == right[1..] &&
                left[0] is 'A' or 'B' && right[0] is 'A' or 'B' && left[0] != right[0]));

    private static string NormalizeBatchName(string name)
    {
        var value = name.Trim();
        if (value.StartsWith("Batch", StringComparison.OrdinalIgnoreCase)) value = value[5..].Trim(' ', '-');
        return value.ToUpperInvariant();
    }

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

    public IReadOnlySet<Guid> GetConflictingEntryIds(Guid? academicYearId = null, bool includeInactive = false)
    {
        var periods = context.TimePeriods.AsNoTracking().ToList();
        var domainPeriods = periods.Select(ToDomainPeriod).ToList();
        var periodById = periods.ToDictionary(x => x.Id);
        var combinedLabRoomIds = context.Rooms.AsNoTracking().Where(x => x.AllowCombinedLab).Select(x => x.Id).ToHashSet();
        var intervals = new List<FacultyScheduleInterval>();
        var entryService = new TimetableEntryService(context);
        var entryTask = academicYearId is Guid yearId
            ? entryService.GetEntriesByAcademicYearAsync(yearId, includeInactive)
            : entryService.GetAllEntriesAsync();
        var entries = entryTask.GetAwaiter().GetResult()
            .Where(x => x.Faculty != null)
            .ToList();
        var groupedEntries = entries.GroupBy(x => x.SessionType == SessionType.Lab && combinedLabRoomIds.Contains(x.Room.Id)
                ? new FacultyIntervalKey(x.Faculty!.Id, x.Subject.Id, x.Room.Id, x.StartPeriod.Id, x.Duration, Guid.Empty)
                : new FacultyIntervalKey(x.Faculty!.Id, x.Subject.Id, x.Room.Id, x.StartPeriod.Id, x.Duration, x.Id))
            .ToList();
        var entryIdsByRepresentative = new Dictionary<Guid, Guid[]>();
        foreach (var group in groupedEntries)
        {
            var entry = group.First();
            var occupiedIds = SolutionValidator.OccupiedPeriodIds(entry, domainPeriods).ToList();
            if (occupiedIds.Count != entry.Duration || occupiedIds.Count == 0 || occupiedIds.Any(x => !periodById.ContainsKey(x))) continue;
            var start = periodById[occupiedIds[0]];
            var end = periodById[occupiedIds[^1]];
            intervals.Add(new FacultyScheduleInterval(entry.Id, entry.Faculty!.Id, start.Day, start.StartTime, end.EndTime));
            entryIdsByRepresentative.Add(entry.Id, group.Select(x => x.Id).ToArray());
        }
        var conflictingRepresentatives = FacultyConflictDetector.FindConflictingEntryIds(intervals);
        return conflictingRepresentatives
            .Where(entryIdsByRepresentative.ContainsKey)
            .SelectMany(entryId => entryIdsByRepresentative[entryId])
            .ToHashSet();
    }

    private static int? PreferenceRank(FacultyPreferenceEntity preference, Guid subjectId)
    {
        if (preference.Preference1SubjectId == subjectId) return 1;
        if (preference.Preference2SubjectId == subjectId) return 2;
        if (preference.Preference3SubjectId == subjectId) return 3;
        if (preference.Preference4SubjectId == subjectId) return 4;
        if (preference.Preference5SubjectId == subjectId) return 5;
        return null;
    }

    private static TimePeriod ToDomainPeriod(TimePeriodEntity period) => new(
        period.Id, period.Day, period.PeriodNumber, period.StartTime, period.EndTime, period.IsBreak);

    private readonly record struct FacultyIntervalKey(Guid FacultyId, Guid SubjectId, Guid RoomId, Guid StartPeriodId, int Duration, Guid UniqueEntryId);
}

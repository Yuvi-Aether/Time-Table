using Microsoft.EntityFrameworkCore;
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

        var faculty = context.FacultySubjects.AsNoTracking()
            .Where(x => x.SubjectId == cellContext.SubjectId && x.Faculty.IsActive)
            .Select(x => new { x.FacultyId, x.Faculty.Name })
            .ToList();
        var preferences = context.FacultyPreferences.AsNoTracking().ToList();
        var ranks = preferences.ToDictionary(x => x.FacultyId, x => PreferenceRank(x, cellContext.SubjectId));

        return faculty
            .Select(x => new FacultyAssignmentOption(x.FacultyId, x.Name, ranks.GetValueOrDefault(x.FacultyId)))
            .OrderBy(x => x.SubjectPreferenceRank ?? int.MaxValue)
            .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x => x.FacultyId)
            .ToList();
    }

    public void AssignFaculty(Guid timetableEntryId, Guid? facultyId)
    {
        var entry = context.TimetableEntries.Include(x => x.CourseOffering).ThenInclude(x => x.Section).ThenInclude(x => x.Semester)
            .SingleOrDefault(x => x.Id == timetableEntryId)
            ?? throw new InvalidOperationException("This timetable cell is no longer available.");
        if (facultyId is Guid id)
        {
            var mappedSubject = context.ProgramSemesterSubjects.Any(x => x.SubjectId == entry.CourseOffering.SubjectId &&
                x.SemesterId == entry.CourseOffering.Section.SemesterId && x.BranchId == entry.CourseOffering.Section.Semester.BranchId);
            var eligible = mappedSubject && context.FacultySubjects.Any(x => x.FacultyId == id && x.SubjectId == entry.CourseOffering.SubjectId && x.Faculty.IsActive);
            if (!eligible) throw new InvalidOperationException("Choose an active faculty member qualified for this subject.");
        }

        entry.FacultyOverrideId = facultyId;
        context.SaveChanges();
    }

    public IReadOnlySet<Guid> GetConflictingEntryIds()
    {
        var periods = context.TimePeriods.AsNoTracking().ToList();
        var domainPeriods = periods.Select(ToDomainPeriod).ToList();
        var periodById = periods.ToDictionary(x => x.Id);
        var combinedLabRoomIds = context.Rooms.AsNoTracking().Where(x => x.AllowCombinedLab).Select(x => x.Id).ToHashSet();
        var intervals = new List<FacultyScheduleInterval>();
        var entries = new TimetableEntryService(context).GetAllEntriesAsync().GetAwaiter().GetResult()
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
        return null;
    }

    private static TimePeriod ToDomainPeriod(TimePeriodEntity period) => new(
        period.Id, period.Day, period.PeriodNumber, period.StartTime, period.EndTime, period.IsBreak);

    private readonly record struct FacultyIntervalKey(Guid FacultyId, Guid SubjectId, Guid RoomId, Guid StartPeriodId, int Duration, Guid UniqueEntryId);
}

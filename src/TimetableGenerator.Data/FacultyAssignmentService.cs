using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Core;

namespace TimetableGenerator.Data;

public sealed record FacultyAssignmentOption(Guid FacultyId, string Name, int? SubjectPreferenceRank)
{
    public string Label => $"{(SubjectPreferenceRank == 1 ? "★ " : string.Empty)}{Name} — {(SubjectPreferenceRank is int rank ? $"Preference {rank}" : "No preference set")}";
}

/// <summary>Post-solver faculty eligibility, preference ordering, assignment and conflict operations.</summary>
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
        var periodById = periods.ToDictionary(x => x.Id);
        var intervals = new List<FacultyScheduleInterval>();
        foreach (var entry in new TimetableEntryService(context).GetAllEntriesAsync().GetAwaiter().GetResult().Where(x => x.Faculty != null))
        {
            var occupiedIds = SolutionValidator.OccupiedPeriodIds(entry, periods.Select(ToDomainPeriod).ToList()).ToList();
            if (occupiedIds.Count != entry.Duration || occupiedIds.Count == 0 || occupiedIds.Any(x => !periodById.ContainsKey(x))) continue;
            var start = periodById[occupiedIds[0]];
            var end = periodById[occupiedIds[^1]];
            intervals.Add(new FacultyScheduleInterval(entry.Id, entry.Faculty!.Id, start.Day, start.StartTime, end.EndTime));
        }
        return FacultyConflictDetector.FindConflictingEntryIds(intervals);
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
}

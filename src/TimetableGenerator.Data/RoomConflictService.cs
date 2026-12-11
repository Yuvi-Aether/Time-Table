using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Core;

namespace TimetableGenerator.Data;

public sealed class RoomConflictService(AppDbContext context)
{
    public IReadOnlySet<Guid> GetConflictingEntryIds(Guid? academicYearId = null, bool includeInactive = false)
    {
        var periods = context.TimePeriods.AsNoTracking().ToList();
        var periodsByDay = periods.GroupBy(x => x.Day)
            .ToDictionary(x => x.Key, x => x.OrderBy(p => p.PeriodNumber).ToList());
        var entries = context.TimetableEntries.AsNoTracking()
            .Where(x => (academicYearId == null || x.CourseOffering.AcademicYearId == academicYearId)
                && (includeInactive || x.CourseOffering.IsActive && x.CourseOffering.Subject.IsActive && x.CourseOffering.Section.IsActive
                    && (academicYearId == null || x.CourseOffering.Section.Semester.AcademicYearId == academicYearId
                        && x.CourseOffering.Section.Semester.IsActive && x.CourseOffering.Section.Semester.Branch.IsActive)))
            .Include(x => x.CourseOffering).ThenInclude(x => x.Subject)
            .Include(x => x.CourseOffering).ThenInclude(x => x.Section)
            .Include(x => x.Room)
            .Include(x => x.StartTimePeriod)
            .ToList();

        var intervals = new List<RoomScheduleInterval>();
        foreach (var entry in entries)
        {
            if (!periodsByDay.TryGetValue(entry.StartTimePeriod.Day, out var dayPeriods)) continue;
            var startIndex = dayPeriods.FindIndex(x => x.Id == entry.StartTimePeriodId);
            if (entry.Duration < 1 || startIndex < 0 || startIndex + entry.Duration > dayPeriods.Count) continue;
            var occupied = dayPeriods.Skip(startIndex).Take(entry.Duration).ToList();
            if (occupied.Any(x => x.IsBreak) ||
                occupied.Zip(occupied.Skip(1), (left, right) => right.PeriodNumber == left.PeriodNumber + 1).Any(x => !x))
                continue;

            intervals.Add(new RoomScheduleInterval(
                entry.Id,
                entry.RoomId,
                entry.CourseOffering.SectionId,
                entry.CourseOffering.SubjectId,
                entry.SessionType,
                entry.StartTimePeriod.Day,
                occupied[0].StartTime,
                occupied[^1].EndTime,
                entry.Room.AllowCombinedLab));
        }

        return RoomScheduleConflictDetector.FindConflictingEntryIds(intervals);
    }
}

using TimetableGenerator.Core;
using Microsoft.EntityFrameworkCore;

namespace TimetableGenerator.Data;

/// <summary>
/// Handles persistence and retrieval of generated timetable entries.
/// Maps between domain TimetableEntry and TimetableEntryEntity.
/// </summary>
public sealed class TimetableEntryService(AppDbContext context)
{
    /// <summary>
    /// Saves a collection of generated timetable entries to the database.
    /// Requires that all referenced CourseOfferings, Rooms, and TimePeriods already exist.
    /// </summary>
    public async Task SaveEntriesAsync(IReadOnlyList<TimetableEntry> entries, CancellationToken cancellationToken = default)
    {
        var offeringIds = entries.Select(x => x.Offering.Id).Distinct().ToArray();
        var originalFacultyByOffering = await context.CourseOfferings.AsNoTracking()
            .Where(x => offeringIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.FacultyId, cancellationToken);
        foreach (var entry in entries)
        {
            var entity = new TimetableEntryEntity
            {
                Id = entry.Id,
                CourseOfferingId = entry.Offering.Id,
                FacultyOverrideId = originalFacultyByOffering.TryGetValue(entry.Offering.Id, out var originalFacultyId) && originalFacultyId != entry.Faculty.Id
                    ? entry.Faculty.Id
                    : null,
                RoomId = entry.Room.Id,
                StartTimePeriodId = entry.StartPeriod.Id,
                Duration = entry.Duration,
                SessionType = entry.SessionType,
                IsLocked = entry.IsLocked,
                Source = entry.Source
            };
            context.TimetableEntries.Add(entity);
        }
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Retrieves all timetable entries for a given academic year.
    /// Eagerly loads related entities (CourseOffering with Subject/Section/Faculty, Room, StartTimePeriod).
    /// </summary>
    public async Task<List<TimetableEntry>> GetEntriesByAcademicYearAsync(Guid academicYearId, CancellationToken cancellationToken = default)
    {
        var entities = await context.TimetableEntries
            .AsNoTracking()
            .Include(x => x.CourseOffering)
                .ThenInclude(x => x.Subject)
            .Include(x => x.CourseOffering)
                .ThenInclude(x => x.Section)
            .Include(x => x.CourseOffering)
                .ThenInclude(x => x.Faculty)
            .Include(x => x.CourseOffering)
                .ThenInclude(x => x.SecondFaculty)
            .Include(x => x.FacultyOverride)
            .Include(x => x.Room)
            .Include(x => x.StartTimePeriod)
            .Where(x => x.CourseOffering.AcademicYearId == academicYearId)
            .ToListAsync(cancellationToken);

        return entities.Select(e => ToDomain(e)).ToList();
    }

    /// <summary>
    /// Retrieves all timetable entries.
    /// Eagerly loads related entities.
    /// </summary>
    public async Task<List<TimetableEntry>> GetAllEntriesAsync(CancellationToken cancellationToken = default)
    {
        var entities = await context.TimetableEntries
            .AsNoTracking()
            .Include(x => x.CourseOffering)
                .ThenInclude(x => x.Subject)
            .Include(x => x.CourseOffering)
                .ThenInclude(x => x.Section)
            .Include(x => x.CourseOffering)
                .ThenInclude(x => x.Faculty)
            .Include(x => x.CourseOffering)
                .ThenInclude(x => x.SecondFaculty)
            .Include(x => x.FacultyOverride)
            .Include(x => x.Room)
            .Include(x => x.StartTimePeriod)
            .ToListAsync(cancellationToken);

        return entities.Select(e => ToDomain(e)).ToList();
    }

    /// <summary>
    /// Deletes all timetable entries for a given academic year.
    /// </summary>
    public async Task ClearEntriesAsync(Guid academicYearId, CancellationToken cancellationToken = default)
    {
        var entriesToDelete = await context.TimetableEntries
            .Where(x => x.CourseOffering.AcademicYearId == academicYearId)
            .ToListAsync(cancellationToken);

        context.TimetableEntries.RemoveRange(entriesToDelete);
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Maps a TimetableEntryEntity to a domain TimetableEntry record.
    /// Requires that all navigation properties are loaded.
    /// </summary>
    private static TimetableEntry ToDomain(TimetableEntryEntity entity)
    {
        var offering = new CourseOffering(
            entity.CourseOffering.Id,
            new Subject(
                entity.CourseOffering.Subject.Id,
                entity.CourseOffering.Subject.Code,
                entity.CourseOffering.Subject.Name,
                entity.CourseOffering.Subject.DefaultSessionDuration,
                entity.CourseOffering.Subject.RequiresConsecutivePeriods,
                entity.CourseOffering.Subject.RequiredRoomType
            ),
            new Section(
                entity.CourseOffering.Section.Id,
                entity.CourseOffering.Section.Name,
                entity.CourseOffering.Section.Capacity,
                entity.CourseOffering.Section.IsActive
            ),
            ToDomainFaculty(entity.FacultyOverride ?? entity.CourseOffering.Faculty),
            entity.CourseOffering.LectureHours,
            entity.CourseOffering.LabHours,
            entity.CourseOffering.TutorialHours,
            entity.CourseOffering.SecondFaculty is { } coFaculty
                ? ToDomainFaculty(coFaculty)
                : null
        );

        var room = new Room(
            entity.Room.Id,
            entity.Room.Name,
            entity.Room.Type,
            entity.Room.Capacity,
            entity.Room.IsLab,
            entity.Room.IsActive
        );

        var timePeriod = new TimePeriod(
            entity.StartTimePeriod.Id,
            entity.StartTimePeriod.Day,
            entity.StartTimePeriod.PeriodNumber,
            entity.StartTimePeriod.StartTime,
            entity.StartTimePeriod.EndTime,
            entity.StartTimePeriod.IsBreak
        );

        return new TimetableEntry(
            entity.Id,
            offering,
            room,
            timePeriod,
            entity.Duration,
            entity.SessionType,
            entity.IsLocked,
            entity.Source
        );
    }

    private static Faculty ToDomainFaculty(FacultyEntity faculty) => new(
        faculty.Id, faculty.EmployeeCode, faculty.Name,
        faculty.MinimumWeeklyHours, faculty.TargetWeeklyHours,
        faculty.MaximumWeeklyHours, faculty.IsActive);
}

using TimetableGenerator.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Text.Json;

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
        context.TimetableEntries.AddRange(entries.SelectMany(ToEntities));
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Replaces the saved timetable for the selected academic year.</summary>
    public Task ReplaceEntriesForAcademicYearAsync(Guid academicYearId, IReadOnlyList<TimetableEntry> entries, CancellationToken cancellationToken = default) =>
        TryReplaceEntriesForAcademicYearAsync(academicYearId, entries, null, cancellationToken);

    /// <summary>Reads the change counter on the connection held open throughout generation.</summary>
    public async Task<long> ReadDataVersionAsync(CancellationToken cancellationToken = default)
    {
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = "PRAGMA data_version;";
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    public async Task<bool> TryReplaceEntriesForAcademicYearAsync(Guid academicYearId, IReadOnlyList<TimetableEntry> entries,
        long? expectedDataVersion, CancellationToken cancellationToken = default)
    {
        var replacements = entries.SelectMany(ToEntities).ToArray();
        var offeringIds = replacements.Select(x => x.CourseOfferingId).ToHashSet();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (expectedDataVersion.HasValue && await ReadDataVersionAsync(cancellationToken) != expectedDataVersion.Value)
            return false;
        var matchingOfferings = await context.CourseOfferings.CountAsync(
            x => x.AcademicYearId == academicYearId && x.Section.Semester.AcademicYearId == academicYearId && offeringIds.Contains(x.Id),
            cancellationToken);
        if (matchingOfferings != offeringIds.Count)
            throw new InvalidOperationException("The generated timetable contains course offerings outside the selected academic year.");

        await context.TimetableEntries.Where(x => x.CourseOffering.AcademicYearId == academicYearId)
            .ExecuteDeleteAsync(cancellationToken);
        context.ChangeTracker.Clear();
        context.TimetableEntries.AddRange(replacements);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// Retrieves all timetable entries for a given academic year.
    /// Eagerly loads related entities (CourseOffering with Subject/Section/Faculty, Room, StartTimePeriod).
    /// </summary>
    public Task<List<TimetableEntry>> GetEntriesByAcademicYearAsync(Guid academicYearId, CancellationToken cancellationToken = default) =>
        GetEntriesByAcademicYearAsync(academicYearId, includeInactive: false, cancellationToken);

    public async Task<List<TimetableEntry>> GetEntriesByAcademicYearAsync(Guid academicYearId, bool includeInactive, CancellationToken cancellationToken = default)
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
            .Where(x => x.CourseOffering.AcademicYearId == academicYearId &&
                (includeInactive || x.CourseOffering.IsActive && x.CourseOffering.Subject.IsActive && x.CourseOffering.Section.IsActive
                    && x.CourseOffering.Section.Semester.AcademicYearId == academicYearId
                    && x.CourseOffering.Section.Semester.IsActive && x.CourseOffering.Section.Semester.Branch.IsActive))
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
            .Where(x => x.CourseOffering.IsActive && x.CourseOffering.Subject.IsActive)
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
                entity.CourseOffering.Section.IsActive
            ),
            ToDomainFaculty(entity.CourseOffering.Faculty),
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
            entity.Room.IsLab,
            entity.Room.IsActive,
            entity.Room.AllowCombinedLab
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
            entity.Source,
            AssignedFaculty: entity.FacultyOverride == null ? null : ToDomainFaculty(entity.FacultyOverride)
        );
    }

    private static Faculty ToDomainFaculty(FacultyEntity faculty) => new(
        faculty.Id, faculty.EmployeeCode, faculty.Name,
        faculty.MinimumWeeklyHours, faculty.TargetWeeklyHours,
        faculty.MaximumWeeklyHours, faculty.IsActive);

    private static IEnumerable<TimetableEntryEntity> ToEntities(TimetableEntry entry) =>
        entry.CoveredOfferings.Select((offering, index) =>
        {
            // Combined lab sessions can cover offerings from more than one section.
            // Persist only the batches belonging to the row that will represent this section.
            var batchNames = entry.CoveredOfferings.Count == 1
                ? entry.AttendingBatches.Select(x => x.Name)
                : entry.AttendingBatches.Where(x => x.SectionId == offering.Section.Id).Select(x => x.Name);
            var distinctBatchNames = batchNames
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
            var facultyId = entry.AssignedFacultyByOffering is { } facultyByOffering && facultyByOffering.TryGetValue(offering.Id, out var faculty)
                ? faculty?.Id
                : entry.Faculty?.Id;

            return new TimetableEntryEntity
            {
                Id = index == 0 ? entry.Id : Guid.NewGuid(),
                CourseOfferingId = offering.Id,
                FacultyOverrideId = facultyId,
                RoomId = entry.Room.Id,
                StartTimePeriodId = entry.StartPeriod.Id,
                Duration = entry.Duration,
                SessionType = entry.SessionType,
                BatchNamesJson = distinctBatchNames.Length == 0 ? null : JsonSerializer.Serialize(distinctBatchNames),
                IsLocked = entry.IsLocked,
                Source = entry.Source
            };
        });
}

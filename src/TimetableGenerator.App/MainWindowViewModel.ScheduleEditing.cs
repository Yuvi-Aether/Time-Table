using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Core;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public sealed partial class MainWindowViewModel
{
    private bool _isTimetableEditMode;

    public bool IsTimetableEditMode
    {
        get => _isTimetableEditMode;
        private set
        {
            if (_isTimetableEditMode == value) return;
            _isTimetableEditMode = value;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsTimetableEditMode)));
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(TimetableEditModeButtonText)));
        }
    }

    public string TimetableEditModeButtonText => IsTimetableEditMode ? "Exit edit mode (Ctrl+Y)" : "Edit schedule (Ctrl+Y)";

    public void ToggleTimetableEditMode()
    {
        IsTimetableEditMode = !IsTimetableEditMode;
        MasterTimetableChanged?.Invoke(this, EventArgs.Empty);
    }

    public ScheduleEditOptions GetScheduleEditOptions(Guid entryId)
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var entry = db.TimetableEntries.AsNoTracking()
            .Include(x => x.CourseOffering).ThenInclude(x => x.Subject)
            .Include(x => x.CourseOffering).ThenInclude(x => x.Section)
            .Include(x => x.CourseOffering).ThenInclude(x => x.AcademicYear)
            .SingleOrDefault(x => x.Id == entryId)
            ?? throw new InvalidOperationException("This timetable session is no longer available.");

        var periods = db.TimePeriods.AsNoTracking().ToList();
        var days = periods.GroupBy(x => x.Day)
            .OrderBy(x => MasterDayOrder.Contains(x.Key) ? Array.IndexOf(MasterDayOrder, x.Key) : int.MaxValue)
            .ThenBy(x => x.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => x.Key)
            .ToList();
        var periodsByDay = periods.GroupBy(x => x.Day)
            .ToDictionary(x => x.Key, x => x.OrderBy(period => period.PeriodNumber).ToList(), StringComparer.OrdinalIgnoreCase);
        var sectionEntries = db.TimetableEntries.AsNoTracking()
            .Where(x => x.CourseOffering.SectionId == entry.CourseOffering.SectionId &&
                        x.CourseOffering.AcademicYearId == entry.CourseOffering.AcademicYearId &&
                        (!entry.CourseOffering.AcademicYear.IsActive || x.CourseOffering.IsActive && x.CourseOffering.Subject.IsActive))
            .Include(x => x.CourseOffering).ThenInclude(x => x.Subject)
            .Include(x => x.StartTimePeriod)
            .ToList();
        var occupantsByPeriod = periods.ToDictionary(x => x.Id, _ => new List<ScheduleGridOccupant>());
        var batchesByEntryId = new Dictionary<Guid, string[]>();
        foreach (var scheduledEntry in sectionEntries)
        {
            if (!periodsByDay.TryGetValue(scheduledEntry.StartTimePeriod.Day, out var dayPeriods)) continue;
            var startIndex = dayPeriods.FindIndex(x => x.Id == scheduledEntry.StartTimePeriodId);
            if (scheduledEntry.Duration < 1 || startIndex < 0 || startIndex + scheduledEntry.Duration > dayPeriods.Count) continue;
            var occupiedPeriods = dayPeriods.Skip(startIndex).Take(scheduledEntry.Duration).ToList();
            if (occupiedPeriods.Any(x => x.IsBreak) ||
                occupiedPeriods.Zip(occupiedPeriods.Skip(1), (left, right) => right.PeriodNumber == left.PeriodNumber + 1).Any(x => !x))
                continue;

            var batchNames = ReadBatchNames(scheduledEntry.BatchNamesJson);
            batchesByEntryId[scheduledEntry.Id] = batchNames;
            var batchPrefix = scheduledEntry.SessionType == SessionType.Lab && batchNames.Length > 0
                ? $"{string.Join(", ", batchNames)} · "
                : string.Empty;
            var subjectName = string.IsNullOrWhiteSpace(scheduledEntry.CourseOffering.Subject.Name)
                ? scheduledEntry.CourseOffering.Subject.Code
                : $"{scheduledEntry.CourseOffering.Subject.Code} — {scheduledEntry.CourseOffering.Subject.Name}";
            var isCurrent = scheduledEntry.Id == entryId;
            var occupant = new ScheduleGridOccupant(scheduledEntry.Id,
                $"{(isCurrent ? "CURRENT · " : string.Empty)}{batchPrefix}{subjectName}", isCurrent,
                scheduledEntry.SessionType, batchNames);
            foreach (var period in occupiedPeriods)
                occupantsByPeriod[period.Id].Add(occupant);
        }

        var startOptions = new List<ScheduleTimeOption>();
        foreach (var day in days)
        {
            var dayPeriods = periodsByDay[day];
            for (var index = 0; index + entry.Duration <= dayPeriods.Count; index++)
            {
                var occupied = dayPeriods.Skip(index).Take(entry.Duration).ToList();
                if (occupied.Any(x => x.IsBreak) ||
                    occupied.Zip(occupied.Skip(1), (left, right) => right.PeriodNumber == left.PeriodNumber + 1).Any(x => !x))
                    continue;
                if (occupied[0].StartTime >= occupied[^1].EndTime) continue;

                var otherOccupants = occupied.SelectMany(period => occupantsByPeriod[period.Id])
                    .Where(x => !x.IsCurrent)
                    .DistinctBy(x => x.EntryId)
                    .ToList();
                var currentBatchNames = batchesByEntryId.GetValueOrDefault(entryId, ReadBatchNames(entry.BatchNamesJson));
                var conflicts = otherOccupants
                    .Where(x => HasSectionConflict(entry.SessionType, currentBatchNames, x.SessionType, x.BatchNames))
                    .Select(x => x.Label)
                    .ToList();
                var timeRange = MasterTimetableLayout.FormatTimeRange(occupied[0].StartTime, occupied[^1].EndTime);
                startOptions.Add(new ScheduleTimeOption(
                    occupied[0].Id,
                    day,
                    occupied[0].PeriodNumber,
                    entry.Duration,
                    timeRange,
                    $"{day} · {timeRange}",
                    otherOccupants.Select(x => x.Label).ToList(),
                    conflicts));
            }
        }

        var optionsByPeriod = startOptions.ToDictionary(x => x.PeriodId);
        var periodNumbers = periods.Select(x => x.PeriodNumber).Distinct().Order().ToList();
        var gridRows = periodNumbers.Select(periodNumber =>
        {
            var representative = days.Select(day => periodsByDay[day].FirstOrDefault(x => x.PeriodNumber == periodNumber))
                .FirstOrDefault(x => x is not null);
            var rowTime = representative is null
                ? string.Empty
                : representative.IsBreak
                    ? "Break"
                    : $"{periodNumber} · {MasterTimetableLayout.FormatTimeRange(representative.StartTime, representative.EndTime)}";
            var cells = days.Select(day =>
            {
                var period = periodsByDay[day].FirstOrDefault(x => x.PeriodNumber == periodNumber);
                if (period is null)
                    return new ScheduleGridCell(day, periodNumber, null, string.Empty, false, null, []);
                return new ScheduleGridCell(day, periodNumber, period.Id,
                    MasterTimetableLayout.FormatTimeRange(period.StartTime, period.EndTime), period.IsBreak,
                    optionsByPeriod.GetValueOrDefault(period.Id), occupantsByPeriod[period.Id].ToList());
            }).ToList();
            return new ScheduleGridRow(rowTime, cells);
        }).ToList();

        var rooms = db.Rooms.AsNoTracking()
            .Where(x => x.IsActive && x.SpaceType != PhysicalSpaceType.Cabin)
            .ToList()
            .Where(room => IsCompatibleRoom(room, entry.CourseOffering.Subject.RequiredRoomType, entry.SessionType))
            .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => new ScheduleRoomOption(x.Id, x.Name))
            .ToList();

        return new ScheduleEditOptions(entry.StartTimePeriodId, entry.RoomId, entry.Duration, startOptions, rooms, days, gridRows);
    }

    public bool SaveTimetableSchedule(Guid entryId, Guid startPeriodId, Guid roomId, out string message)
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            using var transaction = db.Database.BeginTransaction();
            var entry = db.TimetableEntries
                .Include(x => x.CourseOffering).ThenInclude(x => x.Subject)
                .Include(x => x.CourseOffering).ThenInclude(x => x.Section)
                .Include(x => x.CourseOffering).ThenInclude(x => x.AcademicYear)
                .SingleOrDefault(x => x.Id == entryId)
                ?? throw new InvalidOperationException("This timetable session is no longer available.");
            var startPeriod = db.TimePeriods.SingleOrDefault(x => x.Id == startPeriodId)
                ?? throw new InvalidOperationException("Choose a valid teaching time.");
            if (startPeriod.IsBreak) throw new InvalidOperationException("A session cannot start during a break.");

            var dayPeriods = db.TimePeriods.Where(x => x.Day == startPeriod.Day).OrderBy(x => x.PeriodNumber).ToList();
            var startIndex = dayPeriods.FindIndex(x => x.Id == startPeriodId);
            if (startIndex < 0 || startIndex + entry.Duration > dayPeriods.Count)
                throw new InvalidOperationException("The session does not fit in the selected day.");
            var occupied = dayPeriods.Skip(startIndex).Take(entry.Duration).ToList();
            if (occupied.Any(x => x.IsBreak) ||
                occupied.Zip(occupied.Skip(1), (left, right) => right.PeriodNumber == left.PeriodNumber + 1).Any(x => !x))
                throw new InvalidOperationException("The session must fit across consecutive teaching periods without crossing a break.");

            var room = db.Rooms.SingleOrDefault(x => x.Id == roomId && x.IsActive && x.SpaceType != PhysicalSpaceType.Cabin)
                ?? throw new InvalidOperationException("Choose an active teaching room.");
            if (!IsCompatibleRoom(room, entry.CourseOffering.Subject.RequiredRoomType, entry.SessionType))
                throw new InvalidOperationException("Choose a room compatible with this session type.");

            var occupiedIds = occupied.Select(period => period.Id).ToHashSet();
            var batchNames = ReadBatchNames(entry.BatchNamesJson);
            var otherEntries = db.TimetableEntries.AsNoTracking()
                .Where(other => other.Id != entry.Id && other.CourseOffering.SectionId == entry.CourseOffering.SectionId &&
                    other.CourseOffering.AcademicYearId == entry.CourseOffering.AcademicYearId &&
                    (!entry.CourseOffering.AcademicYear.IsActive || other.CourseOffering.IsActive && other.CourseOffering.Subject.IsActive) &&
                    other.StartTimePeriod.Day == startPeriod.Day)
                .ToList();
            foreach (var other in otherEntries)
            {
                var otherStart = dayPeriods.FindIndex(period => period.Id == other.StartTimePeriodId);
                if (otherStart >= 0 && dayPeriods.Skip(otherStart).Take(other.Duration).Any(period => occupiedIds.Contains(period.Id)) &&
                    HasSectionConflict(entry.SessionType, batchNames, other.SessionType, ReadBatchNames(other.BatchNamesJson)))
                    throw new InvalidOperationException("This time overlaps another session for the same division or lab batch.");
            }

            entry.StartTimePeriodId = startPeriodId;
            entry.RoomId = roomId;
            db.SaveChanges();
            transaction.Commit();
            RefreshSelectedTimetables();
            message = "Schedule saved. Faculty and room conflicts are highlighted in red.";
            return true;
        }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            message = exception.GetBaseException().Message;
            return false;
        }
    }

    private static bool IsCompatibleRoom(RoomEntity room, RoomType? requiredRoomType, SessionType sessionType) =>
        sessionType == SessionType.Lab
            ? room.IsLab && (requiredRoomType is null || room.Type == requiredRoomType)
            : !room.IsLab;

    private static bool HasSectionConflict(SessionType editedType, string[] editedBatches,
        SessionType occupiedType, string[] occupiedBatches)
    {
        if (editedType != SessionType.Lab || occupiedType != SessionType.Lab || editedBatches.Length == 0 || occupiedBatches.Length == 0)
            return true;
        return editedBatches.Intersect(occupiedBatches, StringComparer.CurrentCultureIgnoreCase).Any();
    }
}

public sealed record ScheduleTimeOption(Guid PeriodId, string Day, int StartPeriodNumber, int Duration,
    string TimeRange, string Label, IReadOnlyList<string> OccupiedSubjects, IReadOnlyList<string> ConflictingSubjects);
public sealed record ScheduleGridOccupant(Guid EntryId, string Label, bool IsCurrent, SessionType SessionType, string[] BatchNames);
public sealed record ScheduleGridCell(string Day, int PeriodNumber, Guid? PeriodId, string TimeRange, bool IsBreak,
    ScheduleTimeOption? Option, IReadOnlyList<ScheduleGridOccupant> Occupants);
public sealed record ScheduleGridRow(string TimeLabel, IReadOnlyList<ScheduleGridCell> Cells);
public sealed record ScheduleRoomOption(Guid RoomId, string Label);
public sealed record ScheduleEditOptions(
    Guid CurrentPeriodId,
    Guid CurrentRoomId,
    int Duration,
    IReadOnlyList<ScheduleTimeOption> TimeOptions,
    IReadOnlyList<ScheduleRoomOption> RoomOptions,
    IReadOnlyList<string> Days,
    IReadOnlyList<ScheduleGridRow> GridRows);

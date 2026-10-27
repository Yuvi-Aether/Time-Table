using Microsoft.EntityFrameworkCore;
using System.Text.Json;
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
            .SingleOrDefault(x => x.Id == entryId)
            ?? throw new InvalidOperationException("This timetable session is no longer available.");

        var periods = db.TimePeriods.AsNoTracking().ToList();
        var startOptions = new List<ScheduleTimeOption>();
        foreach (var dayGroup in periods.GroupBy(x => x.Day)
                     .OrderBy(x => MasterDayOrder.Contains(x.Key) ? Array.IndexOf(MasterDayOrder, x.Key) : int.MaxValue)
                     .ThenBy(x => x.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            var dayPeriods = dayGroup.OrderBy(x => x.PeriodNumber).ToList();
            for (var index = 0; index + entry.Duration <= dayPeriods.Count; index++)
            {
                var occupied = dayPeriods.Skip(index).Take(entry.Duration).ToList();
                if (occupied.Any(x => x.IsBreak) ||
                    occupied.Zip(occupied.Skip(1), (left, right) => right.PeriodNumber == left.PeriodNumber + 1).Any(x => !x))
                    continue;
                if (occupied[0].StartTime >= occupied[^1].EndTime) continue;

                startOptions.Add(new ScheduleTimeOption(
                    occupied[0].Id,
                    $"{occupied[0].Day} · {MasterTimetableLayout.FormatTimeRange(occupied[0].StartTime, occupied[^1].EndTime)}"));
            }
        }

        var requiredCapacity = GetRequiredRoomCapacity(db, entry);
        var rooms = db.Rooms.AsNoTracking()
            .Where(x => x.IsActive && x.SpaceType != PhysicalSpaceType.Cabin && x.Capacity >= requiredCapacity)
            .ToList()
            .Where(room => IsCompatibleRoom(room, entry.CourseOffering.Subject.RequiredRoomType, entry.SessionType))
            .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => new ScheduleRoomOption(x.Id, $"{x.Name} · capacity {x.Capacity}"))
            .ToList();

        return new ScheduleEditOptions(entry.StartTimePeriodId, entry.RoomId, startOptions, rooms);
    }

    public bool SaveTimetableSchedule(Guid entryId, Guid startPeriodId, Guid roomId, out string message)
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var entry = db.TimetableEntries
                .Include(x => x.CourseOffering).ThenInclude(x => x.Subject)
                .Include(x => x.CourseOffering).ThenInclude(x => x.Section)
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
            var requiredCapacity = GetRequiredRoomCapacity(db, entry);
            if (!IsCompatibleRoom(room, entry.CourseOffering.Subject.RequiredRoomType, entry.SessionType))
                throw new InvalidOperationException("Choose a room compatible with this session type.");
            if (room.Capacity < requiredCapacity)
                throw new InvalidOperationException($"{room.Name} is too small for this session.");

            entry.StartTimePeriodId = startPeriodId;
            entry.RoomId = roomId;
            db.SaveChanges();
            RefreshMasterTimetable();
            message = "Schedule saved. Faculty and room conflicts are highlighted in red.";
            return true;
        }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException)
        {
            message = exception.GetBaseException().Message;
            return false;
        }
    }

    private static int GetRequiredRoomCapacity(AppDbContext db, TimetableEntryEntity entry)
    {
        if (entry.SessionType != SessionType.Lab || string.IsNullOrWhiteSpace(entry.BatchNamesJson))
            return entry.CourseOffering.Section.Capacity;

        string[] names;
        try
        {
            names = JsonSerializer.Deserialize<string[]>(entry.BatchNamesJson) ?? [];
        }
        catch (JsonException)
        {
            return entry.CourseOffering.Section.Capacity;
        }
        var normalizedNames = names.Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(NormalizeBatchName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (normalizedNames.Count == 0) return entry.CourseOffering.Section.Capacity;

        var matchingBatches = db.LabBatches.AsNoTracking()
            .Where(x => x.SectionId == entry.CourseOffering.SectionId && x.IsActive)
            .ToList()
            .Where(x => normalizedNames.Contains(NormalizeBatchName(x.Name)))
            .ToList();
        if (matchingBatches.Select(x => NormalizeBatchName(x.Name)).Distinct(StringComparer.OrdinalIgnoreCase).Count() < normalizedNames.Count)
            return entry.CourseOffering.Section.Capacity;
        var batchCapacity = matchingBatches.Sum(x => x.Capacity);
        return batchCapacity > 0 ? batchCapacity : entry.CourseOffering.Section.Capacity;
    }

    private static string NormalizeBatchName(string name) =>
        name.StartsWith("Batch ", StringComparison.OrdinalIgnoreCase) ? name[6..].Trim() : name.Trim();

    private static bool IsCompatibleRoom(RoomEntity room, RoomType? requiredRoomType, SessionType sessionType) =>
        sessionType == SessionType.Lab
            ? room.IsLab && (requiredRoomType is null || room.Type == requiredRoomType)
            : !room.IsLab;
}

public sealed record ScheduleTimeOption(Guid PeriodId, string Label);
public sealed record ScheduleRoomOption(Guid RoomId, string Label);
public sealed record ScheduleEditOptions(
    Guid CurrentPeriodId,
    Guid CurrentRoomId,
    IReadOnlyList<ScheduleTimeOption> TimeOptions,
    IReadOnlyList<ScheduleRoomOption> RoomOptions);

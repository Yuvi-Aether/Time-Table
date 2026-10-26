using System.Collections.ObjectModel;
using Avalonia.Media;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using TimetableGenerator.Core;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public sealed partial class MainWindowViewModel
{
    private static readonly string[] MasterDayOrder = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];

    public ObservableCollection<string> DivisionHeaders { get; } = [];
    public ObservableCollection<MasterTimetableLine> MasterTimetableRows { get; } = [];
    public event EventHandler? ExportMasterTimetableRequested;
    private bool _hasScheduledSessions;
    public bool HasScheduledSessions
    {
        get => _hasScheduledSessions;
        private set
        {
            if (_hasScheduledSessions == value) return;
            _hasScheduledSessions = value;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(HasScheduledSessions)));
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsTimetableEmpty)));
        }
    }
    public bool IsTimetableEmpty => !HasScheduledSessions;

    public void RefreshMasterTimetable()
    {
        DivisionHeaders.Clear();
        MasterTimetableRows.Clear();
        HasScheduledSessions = false;
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var divisions = db.CourseOfferings.AsNoTracking()
                .Where(x => x.IsActive && x.Subject.IsActive && x.Section.IsActive && x.Section.Semester.IsActive && x.Section.Semester.Branch.IsActive)
                .Select(x => new MasterDivision(x.SectionId, x.Section.Name, x.Section.Semester.Branch.Code, x.Section.Semester.Number))
                .Distinct()
                .ToList()
                .OrderBy(x => x.Branch, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(x => x.Semester)
                .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            foreach (var division in divisions)
                DivisionHeaders.Add(division.DisplayName);
            var divisionNameById = divisions.ToDictionary(x => x.Id, x => x.DisplayName);

            var allPeriods = db.TimePeriods.AsNoTracking().ToList();
            var teachingPeriods = allPeriods.Where(x => !x.IsBreak)
                .OrderBy(x => MasterDayOrder.Contains(x.Day) ? Array.IndexOf(MasterDayOrder, x.Day) : int.MaxValue)
                .ThenBy(x => x.Day, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(x => x.PeriodNumber)
                .ToList();
            var displayPeriodNumberById = teachingPeriods.GroupBy(x => x.Day)
                .SelectMany(day => day.Select((period, index) => (period.Id, Number: index + 1)))
                .ToDictionary(x => x.Id, x => x.Number);
            var entries = db.TimetableEntries.AsNoTracking()
                .Where(x => x.CourseOffering.IsActive && x.CourseOffering.Subject.IsActive && x.CourseOffering.Section.IsActive)
                .Include(x => x.CourseOffering).ThenInclude(x => x.Subject)
                .Include(x => x.CourseOffering).ThenInclude(x => x.Section).ThenInclude(x => x.Semester).ThenInclude(x => x.Branch)
                .Include(x => x.Room)
                .Include(x => x.StartTimePeriod)
                .Include(x => x.FacultyOverride)
                .ToList();
            var conflicts = new FacultyAssignmentService(db).GetConflictingEntryIds();
            var sessionsByCell = new Dictionary<(Guid SectionId, Guid PeriodId), List<MasterTimetableSession>>();
            var periodsByDay = allPeriods.Where(x => !x.IsBreak).GroupBy(x => x.Day).ToDictionary(x => x.Key, x => x.OrderBy(p => p.PeriodNumber).ToList());

            foreach (var entry in entries)
            {
                if (!periodsByDay.TryGetValue(entry.StartTimePeriod.Day, out var dayPeriods)) continue;
                var startIndex = dayPeriods.FindIndex(x => x.Id == entry.StartTimePeriodId);
                if (startIndex < 0 || startIndex + entry.Duration > dayPeriods.Count) continue;
                var endPeriod = dayPeriods[startIndex + entry.Duration - 1];
                var isConflict = conflicts.Contains(entry.Id);
                var session = new MasterTimetableSession(
                    entry.Id,
                    entry.CourseOffering.SectionId,
                    divisionNameById.GetValueOrDefault(entry.CourseOffering.SectionId, entry.CourseOffering.Section.Name),
                    entry.CourseOffering.Section.Semester.Branch.Code,
                    entry.CourseOffering.Section.Semester.Number,
                    entry.CourseOffering.Subject.Code,
                    entry.StartTimePeriod.Day,
                    entry.StartTimePeriod.StartTime,
                    endPeriod.EndTime,
                    entry.Room.Name,
                    entry.FacultyOverrideId,
                    entry.FacultyOverride?.Name,
                    entry.IsLocked,
                    isConflict,
                    SubjectName: entry.CourseOffering.Subject.Name,
                    SessionType: entry.SessionType,
                    BatchNames: ReadBatchNames(entry.BatchNamesJson),
                    FacultyShortName: entry.FacultyOverride?.ShortName);

                for (var offset = 0; offset < entry.Duration; offset++)
                {
                    var period = dayPeriods[startIndex + offset];
                    var key = (entry.CourseOffering.SectionId, period.Id);
                    if (!sessionsByCell.TryGetValue(key, out var cellSessions))
                        sessionsByCell.Add(key, cellSessions = []);
                    if (cellSessions.All(x => x.EntryId != entry.Id)) cellSessions.Add(session with { IsContinuation = offset > 0 });
                }
            }

            string? previousDay = null;
            foreach (var period in teachingPeriods)
            {
                var cells = divisions.Select(division => new MasterTimetableCell(
                    division.DisplayName,
                    sessionsByCell.GetValueOrDefault((division.Id, period.Id), [])
                        .OrderBy(x => x.SubjectCode, StringComparer.CurrentCultureIgnoreCase)
                        .ThenBy(x => x.RoomName, StringComparer.CurrentCultureIgnoreCase)
                        .ToList())).ToList();
                MasterTimetableRows.Add(new MasterTimetableLine(
                    period.Day,
                    $"{displayPeriodNumberById[period.Id]} · {period.StartTime:HH:mm}–{period.EndTime:HH:mm}",
                    cells)
                {
                    DayLabel = string.Equals(previousDay, period.Day, StringComparison.OrdinalIgnoreCase) ? string.Empty : period.Day
                });
                previousDay = period.Day;
            }

            var sessionCount = entries.Count;
            HasScheduledSessions = sessionCount > 0;
            if (sessionCount > 0)
            {
                Status = "MASTER TIMETABLE READY";
                var semesters = string.Join(", ", divisions.Select(x => x.Semester).Distinct().Order());
                Summary = $"{sessionCount} scheduled sessions across {divisions.Count} active divisions (semesters {semesters}). Faculty assignments are optional; select any subject and room cell to assign or change faculty.";
            }
        }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException)
        {
            Status = "TIMETABLE COULD NOT LOAD";
            Summary = exception.GetBaseException().Message;
        }
    }

    public IReadOnlyList<FacultyAssignmentOption> GetEligibleFaculty(Guid entryId)
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        return new FacultyAssignmentService(db).GetEligibleFaculty(entryId);
    }

    public bool SaveFacultyAssignment(Guid entryId, Guid? facultyId, out string message)
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            new FacultyAssignmentService(db).AssignFaculty(entryId, facultyId);
            RefreshMasterTimetable();
            message = "Faculty assignment saved.";
            return true;
        }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException)
        {
            message = exception.GetBaseException().Message;
            return false;
        }
    }

    public byte[] CreateMasterTimetableWorkbook() => MasterTimetableWorkbook.Generate(DivisionHeaders.ToList(), MasterTimetableRows.ToList());

    public void RequestMasterTimetableExport() => ExportMasterTimetableRequested?.Invoke(this, EventArgs.Empty);

    public void ReportMasterTimetableExportError(string message)
    {
        Status = "EXPORT FAILED";
        Summary = message;
    }

    public void ReportFacultyAssignmentError(string message)
    {
        Status = "FACULTY LIST UNAVAILABLE";
        Summary = message;
    }

    private static string[] ReadBatchNames(string? batchNamesJson)
    {
        if (string.IsNullOrWhiteSpace(batchNamesJson)) return [];
        try
        {
            return JsonSerializer.Deserialize<string[]>(batchNamesJson)?
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)
                .ToArray() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private sealed record MasterDivision(Guid Id, string Name, string Branch, int Semester)
    {
        public string DisplayName
        {
            get
            {
                var numericBranch = Branch.All(char.IsDigit);
                var prefix = $"{Branch}{Semester}";
                if (Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    if (!numericBranch) return Name;
                    var division = Name[prefix.Length..].Trim(' ', '-', '_');
                    return $"{Branch} · Sem {Semester}{(division.Length == 0 ? string.Empty : $" · {division}")}";
                }
                var suffix = Name.StartsWith(Branch, StringComparison.OrdinalIgnoreCase)
                    ? Name[Branch.Length..].Trim(' ', '-', '_')
                    : Name.StartsWith("Division", StringComparison.OrdinalIgnoreCase)
                        ? Name[8..].Trim(' ', '-', '_')
                        : Name.StartsWith("Div", StringComparison.OrdinalIgnoreCase)
                            ? Name[3..].Trim(' ', '-', '_')
                            : Name;
                if (numericBranch) return $"{Branch} · Sem {Semester}{(suffix.Length == 0 ? string.Empty : $" · {suffix}")}";
                return $"{Branch}{Semester}{suffix}";
            }
        }
    }
}

public sealed record MasterTimetableLine(string Day, string TimeSlot, IReadOnlyList<MasterTimetableCell> Cells)
{
    public string DayLabel { get; init; } = Day;
}

public sealed class MasterTimetableCell(string division, IReadOnlyList<MasterTimetableSession> sessions)
{
    private static readonly IBrush NormalBackground = new SolidColorBrush(Color.Parse("#F4F6F8"));
    private static readonly IBrush ConflictBackground = new SolidColorBrush(Color.Parse("#FDE2E2"));
    private static readonly IBrush NormalBorder = new SolidColorBrush(Color.Parse("#CBD5E1"));
    private static readonly IBrush ConflictBorder = new SolidColorBrush(Color.Parse("#B42318"));

    public string Division { get; } = division;
    public IReadOnlyList<MasterTimetableSession> Sessions { get; } = sessions;
    public bool IsEmpty => Sessions.Count == 0;
    public bool HasConflict => Sessions.Any(x => x.IsConflict);
    public IBrush Background => HasConflict ? ConflictBackground : NormalBackground;
    public IBrush BorderBrush => HasConflict ? ConflictBorder : NormalBorder;
}

public sealed record MasterTimetableSession(
    Guid EntryId,
    Guid SectionId,
    string Division,
    string Branch,
    int Semester,
    string SubjectCode,
    string Day,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string RoomName,
    Guid? FacultyId,
    string? FacultyName,
    bool IsLocked,
    bool IsConflict,
    bool IsContinuation = false,
    string SubjectName = "",
    SessionType SessionType = TimetableGenerator.Core.SessionType.Lecture,
    IReadOnlyList<string>? BatchNames = null,
    string? FacultyShortName = null)
{
    private static readonly HashSet<string> FacultyTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Dr", "Prof", "Mr", "Mrs", "Ms", "Miss", "Shri", "Smt"
    };

    public IReadOnlyList<string> LabBatchNames => BatchNames ?? [];
    public bool IsLab => SessionType == TimetableGenerator.Core.SessionType.Lab;
    public bool IsNotLab => !IsLab;
    public bool HasLabBatchNames => SessionType == SessionType.Lab && LabBatchNames.Count > 0;
    public string BatchLabel => HasLabBatchNames ? $"Batch: {string.Join(", ", LabBatchNames)}" : string.Empty;
    public bool HasFaculty => !string.IsNullOrWhiteSpace(FacultyName);
    public string FacultyDisplay => HasFaculty ? $"Faculty: {FacultyName}" : string.Empty;
    public string LabBatchDisplay => string.Join(", ", LabBatchNames);
    public string LabSubjectDisplay => string.IsNullOrWhiteSpace(SubjectName) ? SubjectCode : $"{SubjectName} ({SubjectCode})";
    public string FacultyInitials => !HasFaculty
        ? "Unassigned"
        : !string.IsNullOrWhiteSpace(FacultyShortName) ? FacultyShortName.Trim() : CreateFacultyInitials(FacultyName!);
    public string LabFacultyDisplay => FacultyInitials;
    public string LabDisplay => string.Join(" - ", new[] { LabBatchDisplay, LabSubjectDisplay, LabFacultyDisplay, RoomName }
        .Where(value => !string.IsNullOrWhiteSpace(value)));
    public string AssignmentContext => $"{Division} · {SubjectCode} — {SubjectName} · {Day} {StartTime:HH:mm}–{EndTime:HH:mm} · {RoomName}";
    public string CellNote => IsContinuation ? "Continued" : IsLocked ? "Locked placement" : string.Empty;
    public IBrush SessionBackground => IsConflict ? new SolidColorBrush(Color.Parse("#FDE2E2")) : new SolidColorBrush(Color.Parse("#FFFFFF"));
    public IBrush SessionBorderBrush => IsConflict ? new SolidColorBrush(Color.Parse("#B42318")) : new SolidColorBrush(Color.Parse("#CBD5E1"));

    private static string CreateFacultyInitials(string name)
    {
        var initials = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(token => token.Trim('.', ',', ';', ':', '(', ')'))
            .Where(token => token.Length > 0 && !FacultyTitles.Contains(token))
            .Select(token => char.ToUpperInvariant(token[0]));
        return string.Concat(initials);
    }
}

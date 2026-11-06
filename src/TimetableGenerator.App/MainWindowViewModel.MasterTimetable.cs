using System.Collections.ObjectModel;
using System.Globalization;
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
    public event EventHandler? MasterTimetableChanged;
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
                .Select(x => new MasterDivision(x.SectionId, x.Section.Name, x.Section.Semester.Branch.Code,
                    x.Section.Semester.Number, x.Section.Semester.Branch.Department != null
                        ? x.Section.Semester.Branch.Department.Code
                        : null, x.Section.Semester.Branch.Name))
                .Distinct()
                .ToList()
                .OrderBy(x => x.Semester)
                .ThenBy(x => x.DisplayBranch, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            foreach (var division in divisions)
                DivisionHeaders.Add(division.DisplayName);
            var divisionNameById = divisions.ToDictionary(x => x.Id, x => x.DisplayName);

            var allPeriods = db.TimePeriods.AsNoTracking().ToList();
            var orderedPeriods = allPeriods
                .OrderBy(x => MasterDayOrder.Contains(x.Day) ? Array.IndexOf(MasterDayOrder, x.Day) : int.MaxValue)
                .ThenBy(x => x.Day, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(x => x.PeriodNumber)
                .ToList();
            var teachingPeriods = orderedPeriods.Where(x => !x.IsBreak).ToList();
            var displayPeriodNumberById = teachingPeriods.GroupBy(x => x.Day)
                .SelectMany(day => day.Select((period, index) => (period.Id, Number: index + 1)))
                .ToDictionary(x => x.Id, x => x.Number);
            var entries = db.TimetableEntries.AsNoTracking()
                .Where(x => x.CourseOffering.IsActive && x.CourseOffering.Subject.IsActive && x.CourseOffering.Section.IsActive)
                .Include(x => x.CourseOffering).ThenInclude(x => x.Subject)
                .Include(x => x.CourseOffering).ThenInclude(x => x.Section).ThenInclude(x => x.Semester).ThenInclude(x => x.Branch).ThenInclude(x => x.Department)
                .Include(x => x.Room)
                .Include(x => x.StartTimePeriod)
                .Include(x => x.FacultyOverride)
                .ToList();
            var facultyConflicts = new FacultyAssignmentService(db).GetConflictingEntryIds();
            var roomConflicts = new RoomConflictService(db).GetConflictingEntryIds();
            var sessionsByCell = new Dictionary<(Guid SectionId, Guid PeriodId), List<MasterTimetableSession>>();
            var periodsByDay = allPeriods.Where(x => !x.IsBreak).GroupBy(x => x.Day).ToDictionary(x => x.Key, x => x.OrderBy(p => p.PeriodNumber).ToList());

            foreach (var entry in entries)
            {
                if (!periodsByDay.TryGetValue(entry.StartTimePeriod.Day, out var dayPeriods)) continue;
                var startIndex = dayPeriods.FindIndex(x => x.Id == entry.StartTimePeriodId);
                if (startIndex < 0 || startIndex + entry.Duration > dayPeriods.Count) continue;
                var endPeriod = dayPeriods[startIndex + entry.Duration - 1];
                var isConflict = facultyConflicts.Contains(entry.Id);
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
                    SubjectShortForm: entry.CourseOffering.Subject.ShortForm,
                    SessionType: entry.SessionType,
                    BatchNames: ReadBatchNames(entry.BatchNamesJson),
                    FacultyShortName: entry.FacultyOverride?.ShortName)
                {
                    IsRoomConflict = roomConflicts.Contains(entry.Id)
                };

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
            foreach (var period in orderedPeriods)
            {
                var cells = divisions.Select(division => new MasterTimetableCell(
                    division.DisplayName,
                    period.IsBreak ? [] : MasterTimetableLayout.OrderSessions(
                        sessionsByCell.GetValueOrDefault((division.Id, period.Id), [])).ToList())).ToList();
                MasterTimetableRows.Add(new MasterTimetableLine(
                    period.Day,
                    period.IsBreak
                        ? MasterTimetableLayout.FormatTimeRange(period.StartTime, period.EndTime)
                        : $"{displayPeriodNumberById[period.Id]} · {MasterTimetableLayout.FormatTimeRange(period.StartTime, period.EndTime)}",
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
                Summary = $"{sessionCount} scheduled sessions across {divisions.Count} active divisions (semesters {semesters}). Faculty is assigned automatically where possible; select any subject and room cell to change or clear an assignment.";
            }
        }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException)
        {
            Status = "TIMETABLE COULD NOT LOAD";
            Summary = exception.GetBaseException().Message;
        }

        RefreshFacultyLoad();
        MasterTimetableChanged?.Invoke(this, EventArgs.Empty);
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

    public byte[] CreateMasterTimetableWorkbook()
    {
        RefreshFacultyLoad();
        if (FacultyLoadMessage.StartsWith("Could not load faculty hours:", StringComparison.Ordinal))
            throw new InvalidOperationException(FacultyLoadMessage);
        return MasterTimetableWorkbook.Generate(DivisionHeaders.ToList(), MasterTimetableRows.ToList(), FacultyLoadRows.ToList());
    }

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

    public void ReportScheduleEditError(string message)
    {
        Status = "SCHEDULE EDIT FAILED";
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

    private sealed record MasterDivision(Guid Id, string Name, string Branch, int Semester,
        string? DepartmentCode = null, string? BranchName = null)
    {
        public string DisplayBranch
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(BranchName))
                {
                    var singleWordName = BranchName.Trim();
                    if (singleWordName.Length is >= 2 and <= 6 && singleWordName.All(char.IsLetter))
                        return singleWordName.ToUpperInvariant();

                    var closingParenthesis = BranchName.LastIndexOf(')');
                    var openingParenthesis = closingParenthesis > 0 ? BranchName.LastIndexOf('(', closingParenthesis) : -1;
                    if (openingParenthesis >= 0)
                    {
                        var abbreviation = BranchName[(openingParenthesis + 1)..closingParenthesis].Trim();
                        if (abbreviation.Length is >= 2 and <= 6 && abbreviation.All(char.IsLetter) && abbreviation.Any(char.IsUpper))
                            return abbreviation.ToUpperInvariant();
                    }

                    var firstWord = BranchName.Split([' ', '-', '_', '/', '(', ')'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                    if (firstWord is { Length: >= 2 and <= 6 } && firstWord.All(char.IsLetter) &&
                        firstWord.All(character => !char.IsLetter(character) || char.IsUpper(character)))
                        return firstWord.ToUpperInvariant();

                    var words = BranchName.Split([' ', '-', '_', '/', '(', ')'], StringSplitOptions.RemoveEmptyEntries)
                        .Where(word => !word.Equals("and", StringComparison.OrdinalIgnoreCase) &&
                                       !word.Equals("of", StringComparison.OrdinalIgnoreCase) &&
                                       !word.Equals("the", StringComparison.OrdinalIgnoreCase) &&
                                       !word.Equals("department", StringComparison.OrdinalIgnoreCase) &&
                                       !word.Equals("branch", StringComparison.OrdinalIgnoreCase) &&
                                       !word.Equals("program", StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    var initials = string.Concat(words.Where(word => word.Any(char.IsLetter))
                        .Select(word => word.First(char.IsLetter))).ToUpperInvariant();
                    if (initials.Length >= 2) return initials;
                }
                if (!string.IsNullOrWhiteSpace(DepartmentCode)) return DepartmentCode.Trim();
                return Branch;
            }
        }

        public string DisplayName
        {
            get
            {
                var division = Name.Trim();
                division = RemovePrefix(division, Branch);
                if (!string.Equals(DisplayBranch, Branch, StringComparison.OrdinalIgnoreCase))
                    division = RemovePrefix(division, DisplayBranch);
                division = RemovePrefix(division, $"S{Semester}");
                division = RemovePrefix(division, Semester.ToString(CultureInfo.InvariantCulture));
                division = RemovePrefix(division, "Division");
                division = RemovePrefix(division, "Div");

                return $"{DisplayBranch} · Sem {Semester}{(division.Length == 0 ? string.Empty : $" · {division}")}";
            }
        }

        private static string RemovePrefix(string value, string prefix) =>
            value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? value[prefix.Length..].Trim(' ', '-', '_')
                : value;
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
    public bool HasConflict => Sessions.Any(x => x.HasConflict);
    public IBrush Background => HasConflict ? ConflictBackground : NormalBackground;
    public IBrush BorderBrush => HasConflict ? ConflictBorder : NormalBorder;

}

public static class MasterTimetableLayout
{
    public static int[,] CreateVerticalRowSpans(IReadOnlyList<MasterTimetableLine> rows)
    {
        var columnCount = rows.Count == 0 ? 0 : rows.Max(x => x.Cells.Count);
        var spans = new int[rows.Count, columnCount];
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        for (var columnIndex = 0; columnIndex < columnCount; columnIndex++)
            spans[rowIndex, columnIndex] = 1;

        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        for (var columnIndex = 0; columnIndex < rows[rowIndex].Cells.Count; columnIndex++)
        {
            var span = FindContinuedLabSpan(rows, rowIndex, columnIndex);
            if (span < 2) continue;
            spans[rowIndex, columnIndex] = span;
            for (var offset = 1; offset < span; offset++) spans[rowIndex + offset, columnIndex] = 0;
        }

        return spans;
    }

    public static int[] CreateTimeRowSpans(IReadOnlyList<MasterTimetableLine> rows, int[,] cellRowSpans)
    {
        var spans = Enumerable.Repeat(1, rows.Count).ToArray();
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var columnCount = rows[rowIndex].Cells.Count;
            var mergedSpan = 0;
            var safeToMerge = true;
            for (var columnIndex = 0; columnIndex < columnCount; columnIndex++)
            {
                var cell = rows[rowIndex].Cells[columnIndex];
                if (cell.IsEmpty) continue;
                var cellSpan = cellRowSpans[rowIndex, columnIndex];
                if (cellSpan < 2 || (mergedSpan > 0 && mergedSpan != cellSpan))
                {
                    safeToMerge = false;
                    break;
                }
                mergedSpan = cellSpan;
            }

            if (!safeToMerge || mergedSpan < 2 || rowIndex + mergedSpan > rows.Count) continue;
            var startDay = rows[rowIndex].Day;
            for (var offset = 1; offset < mergedSpan && safeToMerge; offset++)
            {
                var continuationRow = rowIndex + offset;
                if (!string.Equals(rows[continuationRow].Day, startDay, StringComparison.OrdinalIgnoreCase))
                {
                    safeToMerge = false;
                    break;
                }
                for (var columnIndex = 0; columnIndex < rows[continuationRow].Cells.Count; columnIndex++)
                {
                    var continuationCell = rows[continuationRow].Cells[columnIndex];
                    if (continuationCell.IsEmpty) continue;
                    var startEntryIds = rows[rowIndex].Cells[columnIndex].Sessions.Select(x => x.EntryId).ToHashSet();
                    if (cellRowSpans[continuationRow, columnIndex] != 0 ||
                        continuationCell.Sessions.Any(x => !startEntryIds.Contains(x.EntryId)))
                    {
                        safeToMerge = false;
                        break;
                    }
                }
            }

            if (!safeToMerge) continue;
            spans[rowIndex] = mergedSpan;
            for (var offset = 1; offset < mergedSpan; offset++) spans[rowIndex + offset] = 0;
            rowIndex += mergedSpan - 1;
        }

        return spans;
    }

    public static string CombineTimeSlots(string startSlot, string endSlot)
    {
        static string GetRange(string slot)
        {
            var separator = slot.IndexOf('·');
            return separator < 0 ? slot.Trim() : slot[(separator + 1)..].Trim();
        }

        var startParts = GetRange(startSlot).Split('–', StringSplitOptions.TrimEntries);
        var endParts = GetRange(endSlot).Split('–', StringSplitOptions.TrimEntries);
        return startParts.Length > 0 && endParts.Length > 1
            ? $"{startParts[0]}–{endParts[^1]}"
            : $"{GetRange(startSlot)} – {GetRange(endSlot)}";
    }

    public static string FormatTimeRange(TimeOnly start, TimeOnly end) =>
        $"{start.ToString("h:mm tt", CultureInfo.InvariantCulture)}–{end.ToString("h:mm tt", CultureInfo.InvariantCulture)}";

    public static IOrderedEnumerable<MasterTimetableSession> OrderSessions(IEnumerable<MasterTimetableSession> sessions) =>
        sessions.OrderBy(session => session.IsLab ? 0 : 1)
            .ThenBy(session => session.IsLab ? BatchSortKey(session).Number : int.MaxValue)
            .ThenBy(session => session.IsLab ? BatchSortKey(session).Prefix : string.Empty, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(session => session.SubjectCode, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(session => session.RoomName, StringComparer.CurrentCultureIgnoreCase);

    private static (int Number, string Prefix) BatchSortKey(MasterTimetableSession session)
    {
        var batchKeys = session.LabBatchNames.Select(name =>
        {
            var trimmed = name.Trim();
            var digits = new string(trimmed.Where(char.IsDigit).ToArray());
            var number = int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : int.MaxValue;
            var prefix = new string(trimmed.TakeWhile(character => !char.IsDigit(character)).Where(char.IsLetter).ToArray());
            return (Number: number, Prefix: prefix);
        }).OrderBy(key => key.Number)
            .ThenBy(key => key.Prefix, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        return batchKeys.Count == 0 ? (int.MaxValue, string.Empty) : batchKeys[0];
    }

    private static int FindContinuedLabSpan(IReadOnlyList<MasterTimetableLine> rows, int rowIndex, int columnIndex)
    {
        var startRow = rows[rowIndex];
        var startSessions = startRow.Cells[columnIndex].Sessions;
        if (startSessions.Count == 0 || startSessions.Any(x => !x.IsLab || x.IsContinuation)) return 1;

        var entryIds = startSessions.Select(x => x.EntryId).ToHashSet();
        var endRow = rowIndex;
        foreach (var entryId in entryIds)
        {
            var lastContinuation = rowIndex;
            for (var candidate = rowIndex + 1; candidate < rows.Count &&
                string.Equals(rows[candidate].Day, startRow.Day, StringComparison.OrdinalIgnoreCase); candidate++)
            {
                if (columnIndex >= rows[candidate].Cells.Count) break;
                var continuation = rows[candidate].Cells[columnIndex].Sessions.FirstOrDefault(x => x.EntryId == entryId);
                if (continuation is null || !continuation.IsContinuation) break;
                lastContinuation = candidate;
            }

            if (lastContinuation == rowIndex) return 1;
            if (endRow != rowIndex && endRow != lastContinuation) return 1;
            endRow = lastContinuation;
        }

        for (var candidate = rowIndex; candidate <= endRow; candidate++)
        {
            if (!string.Equals(rows[candidate].Day, startRow.Day, StringComparison.OrdinalIgnoreCase) ||
                columnIndex >= rows[candidate].Cells.Count) return 1;
            var candidateSessions = rows[candidate].Cells[columnIndex].Sessions;
            if (candidateSessions.Count != entryIds.Count || candidateSessions.Any(x => !entryIds.Contains(x.EntryId) ||
                x.IsContinuation != (candidate != rowIndex))) return 1;
        }

        return endRow - rowIndex + 1;
    }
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
    string? FacultyShortName = null,
    string SubjectShortForm = "")
{
    public bool DisplayFacultyName { get; init; } = true;
    public string DivisionName { get; init; } = string.Empty;
    public bool DisplayAcademicContext { get; init; }
    private static readonly HashSet<string> FacultyTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Dr", "Prof", "Mr", "Mrs", "Ms", "Miss", "Shri", "Smt"
    };

    public IReadOnlyList<string> LabBatchNames => BatchNames ?? [];
    public bool IsLab => SessionType == TimetableGenerator.Core.SessionType.Lab;
    public bool IsNotLab => !IsLab;
    public bool IsRoomConflict { get; init; }
    public bool HasConflict => IsConflict || IsRoomConflict;
    public bool HasLabBatchNames => SessionType == SessionType.Lab && LabBatchNames.Count > 0;
    public string BatchLabel => HasLabBatchNames ? $"Batch: {LabBatchDisplay}" : string.Empty;
    public bool HasFaculty => DisplayFacultyName && !string.IsNullOrWhiteSpace(FacultyName);
    public string FacultyDisplay => !DisplayFacultyName ? string.Empty : HasFaculty ? $"Faculty: {FacultyName}" : string.Empty;
    public string LabBatchDisplay => string.Join(", ", LabBatchNames.Select(StripBatchPrefix));
    public string SubjectDisplay => string.IsNullOrWhiteSpace(SubjectShortForm)
        ? string.IsNullOrWhiteSpace(SubjectName) ? SubjectCode : $"{SubjectName} ({SubjectCode})"
        : $"{SubjectShortForm.Trim()} ({SubjectCode})";
    public string LabSubjectDisplay => SubjectDisplay;
    public string LectureSubjectDisplay => SubjectDisplay;
    public string AcademicContextDisplay => $"{Branch} · Sem {Semester} · {DivisionName}";
    public string FacultyInitials => !DisplayFacultyName ? string.Empty : !HasFaculty
        ? (IsLab ? "N.A." : "Unassigned")
        : !string.IsNullOrWhiteSpace(FacultyShortName) ? FacultyShortName.Trim() : CreateFacultyInitials(FacultyName!);
    public string LabFacultyDisplay => FacultyInitials;
    public string LabDisplay => string.Join(" - ", new[] { LabBatchDisplay, LabSubjectDisplay, LabFacultyDisplay, RoomName }
        .Where(value => !string.IsNullOrWhiteSpace(value)));
    public string LectureDisplay => string.Join(" - ", new[]
    {
        DisplayAcademicContext ? AcademicContextDisplay : string.Empty,
        LectureSubjectDisplay,
        DisplayFacultyName ? FacultyInitials : string.Empty,
        RoomName
    }.Where(value => !string.IsNullOrWhiteSpace(value)));
    public string AssignmentContext => $"{Division} · {SubjectCode} — {SubjectName} · {Day} {MasterTimetableLayout.FormatTimeRange(StartTime, EndTime)} · {RoomName}" +
        (IsConflict ? " · Faculty conflict" : string.Empty) + (IsRoomConflict ? " · Room conflict" : string.Empty);
    public string CellNote => IsContinuation ? "Continued" : IsLocked ? "Locked placement" : string.Empty;
    public IBrush SessionBackground => HasConflict ? new SolidColorBrush(Color.Parse("#FDE2E2")) : new SolidColorBrush(Color.Parse("#FFFFFF"));
    public IBrush SessionBorderBrush => HasConflict ? new SolidColorBrush(Color.Parse("#B42318")) : new SolidColorBrush(Color.Parse("#CBD5E1"));

    private static string CreateFacultyInitials(string name)
    {
        var initials = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(token => token.Trim('.', ',', ';', ':', '(', ')'))
            .Where(token => token.Length > 0 && !FacultyTitles.Contains(token))
            .Select(token => char.ToUpperInvariant(token[0]));
        return string.Concat(initials);
    }

    private static string StripBatchPrefix(string name) =>
        name.StartsWith("Batch ", StringComparison.OrdinalIgnoreCase) ? name[6..].Trim() : name;
}

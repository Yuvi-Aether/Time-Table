using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Core;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public sealed partial class MainWindowViewModel
{
    private static readonly string[] IndividualTimetableDayOrder = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];
    private TimetableViewOption? _selectedClassTimetableOption;
    private TimetableViewOption? _selectedLabTimetableOption;
    private TimetableViewOption? _selectedFacultyTimetableOption;
    private string _classTimetableMessage = "Refresh to show classes from the saved master timetable.";
    private string _labTimetableMessage = "Refresh to show lab rooms from the saved master timetable.";
    private string _facultyTimetableMessage = "Refresh to show faculty schedules from the saved master timetable.";

    public ObservableCollection<TimetableViewOption> ClassTimetableOptions { get; } = [];
    public ObservableCollection<TimetableViewOption> LabTimetableOptions { get; } = [];
    public ObservableCollection<TimetableViewOption> FacultyTimetableOptions { get; } = [];
    public ObservableCollection<MasterTimetableLine> ClassTimetableRows { get; } = [];
    public ObservableCollection<MasterTimetableLine> LabTimetableRows { get; } = [];
    public ObservableCollection<MasterTimetableLine> FacultyTimetableRows { get; } = [];
    public ObservableCollection<FacultyTimetableWorkloadRow> FacultyTimetableWorkloadRows { get; } = [];

    public ICommand RefreshClassTimetableCommand { get; private set; } = null!;
    public ICommand RefreshLabTimetableCommand { get; private set; } = null!;
    public ICommand RefreshFacultyTimetableCommand { get; private set; } = null!;
    public event EventHandler? TimetableViewsExportRequested;
    public event EventHandler? FacultyTimetableExportRequested;

    public TimetableViewOption? SelectedClassTimetableOption
    {
        get => _selectedClassTimetableOption;
        set => Set(ref _selectedClassTimetableOption, value);
    }

    public TimetableViewOption? SelectedLabTimetableOption
    {
        get => _selectedLabTimetableOption;
        set => Set(ref _selectedLabTimetableOption, value);
    }

    public TimetableViewOption? SelectedFacultyTimetableOption
    {
        get => _selectedFacultyTimetableOption;
        set => Set(ref _selectedFacultyTimetableOption, value);
    }

    public string ClassTimetableMessage { get => _classTimetableMessage; private set => Set(ref _classTimetableMessage, value); }
    public string LabTimetableMessage { get => _labTimetableMessage; private set => Set(ref _labTimetableMessage, value); }
    public string FacultyTimetableMessage { get => _facultyTimetableMessage; private set => Set(ref _facultyTimetableMessage, value); }
    public event EventHandler? IndividualTimetablesChanged;

    private void InitializeIndividualTimetables()
    {
        RefreshClassTimetableCommand = new DelegateCommand(RefreshClassTimetable);
        RefreshLabTimetableCommand = new DelegateCommand(RefreshLabTimetable);
        RefreshFacultyTimetableCommand = new DelegateCommand(RefreshFacultyTimetable);
        RefreshIndividualTimetables();
    }

    public void RefreshIndividualTimetables()
    {
        RefreshClassTimetable();
        RefreshLabTimetable();
        RefreshFacultyTimetable();
    }

    public byte[] CreateClassAndLabTimetableWorkbook()
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var entries = LoadIndividualTimetableEntries(db);
        var periods = LoadPeriods(db);
        var (facultyConflicts, roomConflicts) = LoadIndividualTimetableConflicts(db);
        var archived = SelectedTimetableAcademicYear?.IsActive == false;

        var offerings = TimetableOfferings(db);
        if (archived)
        {
            var savedSections = entries.Select(x => x.CourseOffering.SectionId).Distinct().ToArray();
            offerings = offerings.Where(x => savedSections.Contains(x.SectionId));
        }
        var classOptions = offerings
            .Select(x => new
            {
                x.SectionId,
                BranchCode = x.Section.Semester.Branch.Code,
                DepartmentCode = x.Section.Semester.Branch.Department != null
                    ? x.Section.Semester.Branch.Department.Code
                    : null,
                BranchName = x.Section.Semester.Branch.Name,
                Semester = x.Section.Semester.Number,
                Section = x.Section.Name
            })
            .ToList()
            .DistinctBy(x => x.SectionId)
            .OrderBy(x => string.IsNullOrWhiteSpace(x.DepartmentCode) ? x.BranchCode : x.DepartmentCode,
                StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x => x.Semester)
            .ThenBy(x => x.Section, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => new TimetableViewOption(x.SectionId,
                new MasterDivision(x.SectionId, x.Section, x.BranchCode, x.Semester, x.DepartmentCode, x.BranchName).DisplayName))
            .ToList();
        var classSchedules = classOptions.Select(option => new TimetableViewSchedule(option.Label,
            BuildTimetableRows(entries.Where(x => x.CourseOffering.SectionId == option.Id).ToList(), option.Label,
                periods, facultyConflicts, roomConflicts))).ToList();

        var labEntries = entries.Where(x => x.SessionType == SessionType.Lab).ToList();
        var rooms = db.Rooms.AsNoTracking();
        if (archived)
        {
            var savedLabs = labEntries.Select(x => x.RoomId).Distinct().ToArray();
            rooms = rooms.Where(x => savedLabs.Contains(x.Id));
        }
        else
            rooms = rooms.Where(x => x.IsActive && x.SpaceType == PhysicalSpaceType.Lab);
        var labRooms = rooms.Include(x => x.Building).ToList()
            .OrderBy(x => x.Building.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var labSchedules = labRooms.Select(room =>
        {
            var label = $"{room.Building.Name} · {room.Name}";
            return new TimetableViewSchedule(label,
                BuildTimetableRows(labEntries.Where(x => x.RoomId == room.Id).ToList(), label,
                    periods, facultyConflicts, roomConflicts));
        }).ToList();

        return TimetableViewsWorkbook.GenerateClassAndLabTimetables(classSchedules, labSchedules);
    }

    public byte[] CreateFacultyTimetableWorkbook(string instituteName)
    {
        var year = SelectedTimetableAcademicYear
            ?? throw new InvalidOperationException("Select an academic year before exporting faculty timetables.");
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var entries = LoadIndividualTimetableEntries(db);
        var periods = LoadPeriods(db);
        var (facultyConflicts, roomConflicts) = LoadIndividualTimetableConflicts(db);
        var semesters = db.Semesters.AsNoTracking().Where(x => x.AcademicYearId == year.Id);
        if (year.IsActive)
            semesters = semesters.Where(x => x.IsActive && x.Branch.IsActive);
        else
        {
            var savedSemesters = entries.Select(x => x.CourseOffering.Section.SemesterId).Distinct().ToArray();
            semesters = semesters.Where(x => savedSemesters.Contains(x.Id));
        }
        var reportSemesters = semesters
            .Include(x => x.Branch)
            .ToList()
            .OrderBy(x => x.Branch.Code, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x => x.Number)
            .Select(x => new FacultyTimetableSemester(
                x.Branch.Code,
                x.Name,
                x.Number,
                x.TermStartDate,
                x.TermEndDate))
            .ToList();

        var facultyQuery = IndividualTimetableFaculty(db, entries);
        if (year.IsActive) facultyQuery = facultyQuery.Where(x => x.IsActive);
        var faculty = facultyQuery.OrderBy(x => x.EmployeeCode).ToList();
        if (faculty.Count == 0)
            throw new InvalidOperationException(year.IsActive
                ? "There are no active faculty members to export."
                : "There are no saved faculty assignments for this academic year.");

        var reportPeriods = periods.Where(x => !x.IsBreak)
            .Select(period => (period.StartTime, period.EndTime))
            .Distinct()
            .OrderBy(period => period.StartTime).ThenBy(period => period.EndTime)
            .Select((period, index) => new FacultyTimetableTimePeriod(index + 1, period.StartTime, period.EndTime))
            .ToList();

        var schedules = faculty.Select(member =>
        {
            var assigned = entries.Where(x => x.FacultyOverrideId == member.Id).ToList();
            var departmentsAndBranches = assigned
                .Select(x =>
                {
                    var branch = x.CourseOffering.Section.Semester.Branch;
                    var departmentName = branch.Department?.Name;
                    return string.IsNullOrWhiteSpace(departmentName)
                        ? branch.Name
                        : $"{departmentName} / {branch.Name}";
                })
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            return new FacultyTimetableReportSchedule(
                member.Name,
                string.Join(", ", departmentsAndBranches),
                reportSemesters,
                reportPeriods,
                BuildTimetableRows(assigned, member.Name, periods, facultyConflicts, roomConflicts, facultyTimetableView: true),
                BuildFacultyTimetableWorkload(assigned));
        }).ToList();

        return TimetableViewsWorkbook.GenerateFacultyTimetable(
            instituteName,
            year.Name,
            schedules);
    }

    public void RequestFacultyTimetableExport() => FacultyTimetableExportRequested?.Invoke(this, EventArgs.Empty);

    public void RequestTimetableViewsExport() => TimetableViewsExportRequested?.Invoke(this, EventArgs.Empty);

    public void ReportTimetableViewsExportError(string message)
    {
        ClassTimetableMessage = message;
        LabTimetableMessage = message;
        FacultyTimetableMessage = message;
    }

    public void ReportFacultyTimetableExportError(string message) => FacultyTimetableMessage = message;

    public void RefreshClassTimetable()
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var entries = LoadIndividualTimetableEntries(db);
            var selectedId = SelectedClassTimetableOption?.Id;
            ClassTimetableOptions.Clear();
            foreach (var group in entries.GroupBy(x => x.CourseOffering.SectionId)
                         .OrderBy(x => x.First().CourseOffering.Section.Semester.Branch.Code, StringComparer.CurrentCultureIgnoreCase)
                         .ThenBy(x => x.First().CourseOffering.Section.Semester.Number)
                         .ThenBy(x => x.First().CourseOffering.Section.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var section = group.First().CourseOffering.Section;
                var branch = section.Semester.Branch;
                ClassTimetableOptions.Add(new TimetableViewOption(section.Id,
                    new MasterDivision(section.Id, section.Name, branch.Code, section.Semester.Number,
                        branch.Department?.Code, branch.Name).DisplayName));
            }
            SelectedClassTimetableOption = ClassTimetableOptions.FirstOrDefault(x => x.Id == selectedId) ?? ClassTimetableOptions.FirstOrDefault();
            var periods = LoadPeriods(db);
            var (facultyConflicts, roomConflicts) = LoadIndividualTimetableConflicts(db);
            var filtered = SelectedClassTimetableOption is null
                ? []
                : entries.Where(x => x.CourseOffering.SectionId == SelectedClassTimetableOption.Id).ToList();
            ReplaceRows(ClassTimetableRows, BuildTimetableRows(filtered, SelectedClassTimetableOption?.Label ?? "Class",
                periods, facultyConflicts, roomConflicts));
            ClassTimetableMessage = SelectedClassTimetableOption is null
                ? "No class sessions are saved in the master timetable."
                : $"Showing {filtered.Count} saved session(s) for {SelectedClassTimetableOption.Label}.";
            IndividualTimetablesChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception)
        {
            ClassTimetableRows.Clear();
            ClassTimetableMessage = $"Could not refresh the class timetable: {exception.GetBaseException().Message}";
            IndividualTimetablesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void RefreshLabTimetable()
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var entries = LoadIndividualTimetableEntries(db).Where(x => x.SessionType == SessionType.Lab).ToList();
            var selectedId = SelectedLabTimetableOption?.Id;
            LabTimetableOptions.Clear();
            foreach (var group in entries.GroupBy(x => x.RoomId).OrderBy(x => x.First().Room.Building.Name, StringComparer.CurrentCultureIgnoreCase)
                         .ThenBy(x => x.First().Room.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var room = group.First().Room;
                LabTimetableOptions.Add(new TimetableViewOption(room.Id, $"{room.Building.Name} · {room.Name}"));
            }
            SelectedLabTimetableOption = LabTimetableOptions.FirstOrDefault(x => x.Id == selectedId) ?? LabTimetableOptions.FirstOrDefault();
            var periods = LoadPeriods(db);
            var (facultyConflicts, roomConflicts) = LoadIndividualTimetableConflicts(db);
            var filtered = SelectedLabTimetableOption is null
                ? []
                : entries.Where(x => x.RoomId == SelectedLabTimetableOption.Id).ToList();
            ReplaceRows(LabTimetableRows, BuildTimetableRows(filtered, SelectedLabTimetableOption?.Label ?? "Lab room",
                periods, facultyConflicts, roomConflicts));
            LabTimetableMessage = SelectedLabTimetableOption is null
                ? "No lab sessions are saved in the master timetable."
                : $"Showing {filtered.Count} saved session(s) in {SelectedLabTimetableOption.Label}.";
            IndividualTimetablesChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception)
        {
            LabTimetableRows.Clear();
            LabTimetableMessage = $"Could not refresh the lab timetable: {exception.GetBaseException().Message}";
            IndividualTimetablesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void RefreshFacultyTimetable()
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var entries = LoadIndividualTimetableEntries(db);
            var selectedId = SelectedFacultyTimetableOption?.Id;
            FacultyTimetableOptions.Clear();
            foreach (var faculty in IndividualTimetableFaculty(db, entries).OrderBy(x => x.EmployeeCode).ToList())
                FacultyTimetableOptions.Add(new TimetableViewOption(faculty.Id, $"{faculty.EmployeeCode} · {faculty.Name}"));
            SelectedFacultyTimetableOption = FacultyTimetableOptions.FirstOrDefault(x => x.Id == selectedId) ?? FacultyTimetableOptions.FirstOrDefault();
            var periods = LoadPeriods(db);
            var (facultyConflicts, roomConflicts) = LoadIndividualTimetableConflicts(db);
            var filtered = SelectedFacultyTimetableOption is null
                ? []
                : entries.Where(x => x.FacultyOverrideId == SelectedFacultyTimetableOption.Id).ToList();
            ReplaceRows(FacultyTimetableRows, BuildTimetableRows(filtered, SelectedFacultyTimetableOption?.Label ?? "Faculty",
                periods, facultyConflicts, roomConflicts, facultyTimetableView: true));
            RefreshFacultyTimetableWorkload(filtered);
            FacultyTimetableMessage = SelectedFacultyTimetableOption is null
                ? "No faculty members are available."
                : filtered.Count == 0
                    ? "No sessions are assigned in the saved master timetable."
                    : $"Showing {filtered.Count} saved session(s).";
            IndividualTimetablesChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception)
        {
            FacultyTimetableRows.Clear();
            FacultyTimetableWorkloadRows.Clear();
            FacultyTimetableMessage = $"Could not refresh the faculty timetable: {exception.GetBaseException().Message}";
            IndividualTimetablesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void RefreshFacultyTimetableWorkload(IEnumerable<TimetableEntryEntity> source)
    {
        var rows = BuildFacultyTimetableWorkload(source);
        FacultyTimetableWorkloadRows.Clear();
        foreach (var row in rows) FacultyTimetableWorkloadRows.Add(row);
    }

    private static List<FacultyTimetableWorkloadRow> BuildFacultyTimetableWorkload(IEnumerable<TimetableEntryEntity> source)
    {
        var uniqueEntries = source
            .GroupBy(x => new FacultyTimetableWorkloadDeduplicationKey(
                x.RoomId,
                x.StartTimePeriodId,
                x.Duration,
                x.CourseOffering.SubjectId,
                x.SessionType == SessionType.Lab && x.Room.AllowCombinedLab ? null : x.Id))
            .Select(group => group.First())
            .ToList();
        var rows = uniqueEntries
            .GroupBy(x => x.CourseOffering.SubjectId)
            .OrderBy(group => group.First().CourseOffering.Subject.Code, StringComparer.CurrentCultureIgnoreCase)
            .Select(group =>
            {
                var subject = group.First().CourseOffering.Subject;
                var subjectLabel = string.IsNullOrWhiteSpace(subject.ShortForm) ? subject.Name : subject.ShortForm;
                return new FacultyTimetableWorkloadRow(
                    $"{subject.Code} · {subjectLabel}",
                    group.Where(x => x.SessionType == SessionType.Lecture).Sum(x => x.Duration),
                    group.Where(x => x.SessionType == SessionType.Lab).Sum(x => x.Duration),
                    group.Where(x => x.SessionType == SessionType.Tutorial).Sum(x => x.Duration));
            })
            .ToList();

        rows.Add(new FacultyTimetableWorkloadRow(
            "Total",
            rows.Sum(x => x.LectureHours),
            rows.Sum(x => x.LabHours),
            rows.Sum(x => x.TutorialHours)));
        return rows;
    }

    private List<TimetableEntryEntity> LoadIndividualTimetableEntries(AppDbContext db) => TimetableEntriesForSelectedYear(db)
        .Include(x => x.CourseOffering).ThenInclude(x => x.Subject)
        .Include(x => x.CourseOffering).ThenInclude(x => x.Section).ThenInclude(x => x.Semester).ThenInclude(x => x.Branch).ThenInclude(x => x.Department)
        .Include(x => x.Room).ThenInclude(x => x.Building)
        .Include(x => x.StartTimePeriod)
        .Include(x => x.FacultyOverride)
        .ToList();

    private IQueryable<FacultyEntity> IndividualTimetableFaculty(AppDbContext db, IReadOnlyList<TimetableEntryEntity> entries)
    {
        var faculty = db.Faculty.AsNoTracking();
        if (SelectedTimetableAcademicYear?.IsActive != false) return faculty;

        var savedFaculty = entries.Select(x => x.FacultyOverrideId).OfType<Guid>().Distinct().ToArray();
        return faculty.Where(x => savedFaculty.Contains(x.Id));
    }

    private (IReadOnlySet<Guid> Faculty, IReadOnlySet<Guid> Room) LoadIndividualTimetableConflicts(AppDbContext db)
    {
        if (SelectedTimetableAcademicYear is not { } year)
        {
            var empty = new HashSet<Guid>();
            return (empty, empty);
        }

        return (new FacultyAssignmentService(db).GetConflictingEntryIds(year.Id, includeInactive: !year.IsActive),
            new RoomConflictService(db).GetConflictingEntryIds(year.Id, includeInactive: !year.IsActive));
    }

    private static List<TimePeriodEntity> LoadPeriods(AppDbContext db) => db.TimePeriods.AsNoTracking().ToList()
        .OrderBy(x => IndividualTimetableDayOrder.Contains(x.Day) ? Array.IndexOf(IndividualTimetableDayOrder, x.Day) : int.MaxValue)
        .ThenBy(x => x.Day, StringComparer.CurrentCultureIgnoreCase)
        .ThenBy(x => x.PeriodNumber)
        .ToList();

    private static List<MasterTimetableLine> BuildTimetableRows(IEnumerable<TimetableEntryEntity> source, string columnLabel,
        List<TimePeriodEntity> allPeriods, IReadOnlySet<Guid> facultyConflicts, IReadOnlySet<Guid> roomConflicts,
        bool facultyTimetableView = false)
    {
        var teachingPeriods = allPeriods.Where(x => !x.IsBreak).ToList();
        var displayPeriodNumberById = teachingPeriods.GroupBy(x => x.Day)
            .SelectMany(day => day.Select((period, index) => (period.Id, Number: index + 1)))
            .ToDictionary(x => x.Id, x => x.Number);
        var periodsByDay = teachingPeriods.GroupBy(x => x.Day, StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => x.OrderBy(period => period.PeriodNumber).ToList(), StringComparer.Ordinal);
        var sessionsByPeriod = new Dictionary<Guid, List<MasterTimetableSession>>();

        foreach (var entry in source)
        {
            if (!periodsByDay.TryGetValue(entry.StartTimePeriod.Day, out var dayPeriods)) continue;
            var startIndex = dayPeriods.FindIndex(x => x.Id == entry.StartTimePeriodId);
            if (startIndex < 0 || startIndex + entry.Duration > dayPeriods.Count) continue;
            var section = entry.CourseOffering.Section;
            var branch = section.Semester.Branch;
            var division = new MasterDivision(section.Id, section.Name, branch.Code, section.Semester.Number,
                branch.Department?.Code, branch.Name);
            var endPeriod = dayPeriods[startIndex + entry.Duration - 1];
            var session = new MasterTimetableSession(
                entry.Id,
                section.Id,
                division.DisplayName,
                branch.Code,
                section.Semester.Number,
                entry.CourseOffering.Subject.Code,
                entry.StartTimePeriod.Day,
                entry.StartTimePeriod.StartTime,
                endPeriod.EndTime,
                entry.Room.Name,
                entry.FacultyOverrideId,
                entry.FacultyOverride?.Name,
                entry.IsLocked,
                facultyConflicts.Contains(entry.Id),
                SubjectName: entry.CourseOffering.Subject.Name,
                SubjectShortForm: entry.CourseOffering.Subject.ShortForm,
                SessionType: entry.SessionType,
                BatchNames: ReadBatchNames(entry.BatchNamesJson),
                FacultyShortName: entry.FacultyOverride?.ShortName)
            {
                IsRoomConflict = roomConflicts.Contains(entry.Id),
                DivisionName = section.DisplayName,
                DisplayFacultyName = !facultyTimetableView,
                DisplayAcademicContext = facultyTimetableView
            };

            for (var offset = 0; offset < entry.Duration; offset++)
            {
                var periodId = dayPeriods[startIndex + offset].Id;
                if (!sessionsByPeriod.TryGetValue(periodId, out var sessions))
                    sessionsByPeriod.Add(periodId, sessions = []);
                if (sessions.All(x => x.EntryId != entry.Id)) sessions.Add(session with { IsContinuation = offset > 0 });
            }
        }

        string? previousDay = null;
        var rows = new List<MasterTimetableLine>(allPeriods.Count);
        foreach (var period in allPeriods)
        {
            var sessions = period.IsBreak ? [] : MasterTimetableLayout.OrderSessions(
                sessionsByPeriod.GetValueOrDefault(period.Id, [])).ToList();
            var timeSlot = period.IsBreak
                ? MasterTimetableLayout.FormatTimeRange(period.StartTime, period.EndTime)
                : $"{displayPeriodNumberById[period.Id]} · {MasterTimetableLayout.FormatTimeRange(period.StartTime, period.EndTime)}";
            rows.Add(new MasterTimetableLine(period.Day, timeSlot, [new MasterTimetableCell(columnLabel, sessions)])
            {
                DayLabel = string.Equals(previousDay, period.Day, StringComparison.OrdinalIgnoreCase) ? string.Empty : period.Day
            });
            previousDay = period.Day;
        }
        return rows;
    }

    private static void ReplaceRows(ObservableCollection<MasterTimetableLine> target, IEnumerable<MasterTimetableLine> rows)
    {
        target.Clear();
        foreach (var row in rows) target.Add(row);
    }
}

public sealed record TimetableViewOption(Guid Id, string Label);

public sealed record FacultyTimetableWorkloadRow(string Subject, int LectureHours, int LabHours, int TutorialHours)
{
    public int TotalHours => LectureHours + LabHours + TutorialHours;
}

internal readonly record struct FacultyTimetableWorkloadDeduplicationKey(Guid RoomId, Guid StartTimePeriodId,
    int Duration, Guid SubjectId, Guid? EntryId);

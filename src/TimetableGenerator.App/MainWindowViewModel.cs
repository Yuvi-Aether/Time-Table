using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Data.Sqlite;
using TimetableGenerator.Solver;
using TimetableGenerator.Data;
using Microsoft.EntityFrameworkCore;

namespace TimetableGenerator.App;

public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private readonly string _databasePath;
    private string _status = "Ready — load the included demo configuration to test the solver.";
    private string _summary = "No timetable has been generated yet.";
    private string _employeeCode = string.Empty;
    private string _facultyName = string.Empty;
    private string _facultyShortName = string.Empty;
    private string _minimumHours = "0";
    private string _targetHours = "18";
    private string _maximumHours = "24";
    private string _facultyMessage = "Enter a faculty member, then select Save faculty.";
    private FacultyEntity? _selectedFaculty;
    private FacultyDirectoryRow? _selectedFacultyRow;
    private CabinOption? _selectedCabin;
    public ObservableCollection<DaySchedule> Days { get; } = [];
    public ObservableCollection<FacultyEntity> Faculty { get; } = [];
    public ObservableCollection<FacultyDirectoryRow> FacultyDirectory { get; } = [];
    public ObservableCollection<SubjectEntity> AvailableFacultySubjects { get; } = [];
    public ObservableCollection<FacultySubjectEntity> AssignedFacultySubjects { get; } = [];
    public ObservableCollection<SubjectEntity> SelectedAvailableSubjects { get; } = [];
    public ObservableCollection<FacultySubjectEntity> SelectedAssignedSubjects { get; } = [];
    public ObservableCollection<CabinOption> CabinOptions { get; } = [];
    public ICommand GenerateCommand { get; }
    public ICommand SaveFacultyCommand { get; }
    public ICommand ToggleFacultyActiveCommand { get; }
    public ICommand DeleteFacultyCommand { get; }
    public ICommand AddFacultySubjectCommand { get; }
    public ICommand RemoveFacultySubjectCommand { get; }
    public string Status { get => _status; private set => Set(ref _status, value); }
    public string Summary { get => _summary; private set => Set(ref _summary, value); }
    public string EmployeeCode { get => _employeeCode; set => Set(ref _employeeCode, value); }
    public string FacultyName { get => _facultyName; set => Set(ref _facultyName, value); }
    public string FacultyShortName { get => _facultyShortName; set => Set(ref _facultyShortName, value); }
    public CabinOption? SelectedCabin { get => _selectedCabin; set => Set(ref _selectedCabin, value); }
    public FacultyDirectoryRow? SelectedFacultyRow
    {
        get => _selectedFacultyRow;
        set
        {
            Set(ref _selectedFacultyRow, value);
            SelectedFaculty = value?.Faculty;
        }
    }
    public string MinimumHours { get => _minimumHours; set => Set(ref _minimumHours, value); }
    public string TargetHours { get => _targetHours; set => Set(ref _targetHours, value); }
    public string MaximumHours { get => _maximumHours; set => Set(ref _maximumHours, value); }
    public string FacultyMessage { get => _facultyMessage; private set => Set(ref _facultyMessage, value); }
    public FacultyEntity? SelectedFaculty
    {
        get => _selectedFaculty;
        set
        {
            Set(ref _selectedFaculty, value);
            var matchingRow = value == null ? null : FacultyDirectory.FirstOrDefault(x => x.Id == value.Id);
            if (!ReferenceEquals(_selectedFacultyRow, matchingRow))
            {
                _selectedFacultyRow = matchingRow;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedFacultyRow)));
            }
            if (value != null)
            {
                EmployeeCode = value.EmployeeCode;
                FacultyName = value.Name;
                FacultyShortName = value.ShortName ?? string.Empty;
                RefreshCabins(value.CabinRoomId);
                SelectedCabin = value.CabinRoomId is Guid cabinId
                    ? CabinOptions.FirstOrDefault(x => x.RoomId == cabinId)
                    : null;
                MinimumHours = value.MinimumWeeklyHours.ToString(CultureInfo.InvariantCulture);
                TargetHours = value.TargetWeeklyHours.ToString(CultureInfo.InvariantCulture);
                MaximumHours = value.MaximumWeeklyHours.ToString(CultureInfo.InvariantCulture);
                FacultyMessage = value.CabinRoomId is Guid assignedId && SelectedCabin?.RoomId != assignedId
                    ? "The previous cabin is no longer an active cabin. Choose an active cabin before saving."
                    : value.CabinRoomId == null
                        ? "This faculty member has no cabin. Select an active cabin before saving."
                        : "Editing selected faculty. Select one or more global subjects to assign them.";
            }
            else
            {
                RefreshCabins(null);
            }
            RefreshFacultySubjects();
        }
    }
    public event EventHandler? SubjectSelectionsReset;

    public MainWindowViewModel(string? databasePath = null)
    {
        _databasePath = databasePath ?? ProjectDatabase.DefaultDatabasePath;
        GenerateCommand = new DelegateCommand(Generate);
        SaveFacultyCommand = new DelegateCommand(SaveFaculty);
        ToggleFacultyActiveCommand = new DelegateCommand(ToggleFacultyActive);
        DeleteFacultyCommand = new DelegateCommand(DeleteFaculty);
        AddFacultySubjectCommand = new DelegateCommand(AddFacultySubject);
        RemoveFacultySubjectCommand = new DelegateCommand(RemoveFacultySubject);
        RefreshFaculty();
    }

    private void RefreshFaculty()
    {
        ProjectDatabase.InitializeAsync(_databasePath).GetAwaiter().GetResult();
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var assignedCabinNames = db.Rooms.AsNoTracking()
            .Where(x => x.IsActive && x.SpaceType == PhysicalSpaceType.Cabin)
            .ToDictionary(x => x.Id, x => x.Name);
        var facultyMembers = db.Faculty.AsNoTracking().OrderBy(x => x.Name).ToList();
        Faculty.Clear();
        FacultyDirectory.Clear();
        foreach (var faculty in facultyMembers)
        {
            Faculty.Add(faculty);
            var cabinName = faculty.CabinRoomId is Guid cabinId && assignedCabinNames.TryGetValue(cabinId, out var name)
                ? name
                : "—";
            FacultyDirectory.Add(new FacultyDirectoryRow(faculty, cabinName));
        }
        RefreshCabins(SelectedCabin?.RoomId);
    }

    private void RefreshCabins(Guid? preferredRoomId)
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var assignedByOthers = db.Faculty.AsNoTracking()
                .Where(x => x.CabinRoomId != null && (SelectedFaculty == null || x.Id != SelectedFaculty.Id))
                .GroupBy(x => x.CabinRoomId!.Value)
                .Select(x => new { RoomId = x.Key, AssignmentCount = x.Count() })
                .ToDictionary(x => x.RoomId, x => x.AssignmentCount);
            var activeCabins = db.Rooms.AsNoTracking().Include(x => x.Building)
                .Where(x => x.IsActive && x.SpaceType == PhysicalSpaceType.Cabin)
                .OrderBy(x => x.Building.Name).ThenBy(x => x.Name)
                .Select(x => new { x.Id, x.Name, x.Capacity, BuildingName = x.Building.Name })
                .ToList()
                .Where(x => !assignedByOthers.TryGetValue(x.Id, out var assignmentCount) || assignmentCount < x.Capacity)
                .DistinctBy(x => x.Id)
                .ToList();

            CabinOptions.Clear();
            foreach (var room in activeCabins)
                CabinOptions.Add(new CabinOption(room.Id, room.Name));
            SelectedCabin = preferredRoomId is Guid id
                ? CabinOptions.FirstOrDefault(x => x.RoomId == id)
                : null;
            if (preferredRoomId != null && SelectedCabin == null)
                FacultyMessage = "The selected cabin is no longer available. Choose an active, unassigned cabin.";
            else if (SelectedFaculty?.CabinRoomId != null && SelectedCabin == null)
                FacultyMessage = "The assigned cabin is no longer active or no longer a cabin. Select an available cabin before saving.";
        }
        catch (Exception exception) when (exception is DbUpdateException or SqliteException or InvalidOperationException)
        {
            FacultyMessage = $"Could not load cabins: {exception.GetBaseException().Message}";
        }
    }

    public void RefreshFacultyCabinData()
    {
        RefreshCabins(SelectedCabin?.RoomId);
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var assignedCabins = db.Faculty.AsNoTracking()
            .ToDictionary(x => x.Id, x => x.CabinRoomId);
        var activeCabinNames = db.Rooms.AsNoTracking()
            .Where(x => x.IsActive && x.SpaceType == PhysicalSpaceType.Cabin)
            .ToDictionary(x => x.Id, x => x.Name);
        foreach (var row in FacultyDirectory)
        {
            assignedCabins.TryGetValue(row.Id, out var assignedCabinId);
            row.Faculty.CabinRoomId = assignedCabinId;
            var cabinName = assignedCabinId is Guid id && activeCabinNames.TryGetValue(id, out var name)
                ? name
                : "—";
            row.UpdateDesignatedCabin(cabinName);
        }
    }

    public void SetAvailableSubjectSelection(IEnumerable<SubjectEntity> subjects)
    {
        SelectedAvailableSubjects.Clear();
        foreach (var subject in subjects.DistinctBy(x => x.Id)) SelectedAvailableSubjects.Add(subject);
    }

    public void SetAssignedSubjectSelection(IEnumerable<FacultySubjectEntity> subjects)
    {
        SelectedAssignedSubjects.Clear();
        foreach (var subject in subjects.DistinctBy(x => x.SubjectId)) SelectedAssignedSubjects.Add(subject);
    }

    private void SaveFaculty()
    {
        if (string.IsNullOrWhiteSpace(EmployeeCode) || string.IsNullOrWhiteSpace(FacultyName))
        {
            FacultyMessage = "Faculty ID and full name are required.";
            return;
        }
        if (!int.TryParse(MinimumHours, out var minimum) || !int.TryParse(TargetHours, out var target) || !int.TryParse(MaximumHours, out var maximum) || minimum < 0 || minimum > target || target > maximum)
        {
            FacultyMessage = "Use whole numbers where 0 ≤ minimum ≤ target ≤ maximum.";
            return;
        }
        if (SelectedCabin == null)
        {
            FacultyMessage = "Select an active cabin before saving this faculty member.";
            return;
        }
        var cabinRoomId = SelectedCabin.RoomId;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var cabin = db.Rooms.AsNoTracking()
            .Where(x => x.Id == cabinRoomId && x.IsActive && x.SpaceType == PhysicalSpaceType.Cabin)
            .Select(x => new { x.Id, x.Capacity })
            .FirstOrDefault();
        if (cabin == null)
        {
            FacultyMessage = "The selected cabin is no longer active or is not a cabin. Refresh the cabin list and choose an active cabin.";
            return;
        }
        var assignmentCount = db.Faculty.Count(x => x.CabinRoomId == cabinRoomId && (SelectedFaculty == null || x.Id != SelectedFaculty.Id));
        if (assignmentCount >= cabin.Capacity)
        {
            RefreshFacultyCabinData();
            FacultyMessage = "This cabin has reached its faculty capacity. Select another available cabin.";
            return;
        }
        if (db.Faculty.Any(x => x.EmployeeCode == EmployeeCode.Trim() && (SelectedFaculty == null || x.Id != SelectedFaculty.Id)))
        {
            FacultyMessage = $"Faculty code {EmployeeCode.Trim()} already exists.";
            return;
        }
        if (SelectedFaculty == null)
        {
            db.Faculty.Add(new FacultyEntity { EmployeeCode = EmployeeCode.Trim(), Name = FacultyName.Trim(), ShortName = string.IsNullOrWhiteSpace(FacultyShortName) ? null : FacultyShortName.Trim(), CabinRoomId = cabinRoomId, MinimumWeeklyHours = minimum, TargetWeeklyHours = target, MaximumWeeklyHours = maximum, IsActive = true });
        }
        else
        {
            var faculty = db.Faculty.First(x => x.Id == SelectedFaculty.Id);
            faculty.EmployeeCode = EmployeeCode.Trim();
            faculty.Name = FacultyName.Trim();
            faculty.ShortName = string.IsNullOrWhiteSpace(FacultyShortName) ? null : FacultyShortName.Trim();
            faculty.CabinRoomId = cabinRoomId;
            faculty.MinimumWeeklyHours = minimum;
            faculty.TargetWeeklyHours = target;
            faculty.MaximumWeeklyHours = maximum;
        }
        try
        {
            db.SaveChanges();
            FacultyMessage = $"Saved {FacultyName.Trim()}.";
            EmployeeCode = FacultyName = FacultyShortName = string.Empty;
            SelectedCabin = null;
            SelectedFaculty = null;
            RefreshFaculty();
        }
        catch (Exception exception) when (exception is DbUpdateException or SqliteException or InvalidOperationException)
        {
            FacultyMessage = $"Could not save faculty: {exception.GetBaseException().Message}";
        }
    }

    private void RefreshFacultySubjects()
    {
        AvailableFacultySubjects.Clear();
        AssignedFacultySubjects.Clear();
        SelectedAvailableSubjects.Clear();
        SelectedAssignedSubjects.Clear();
        SubjectSelectionsReset?.Invoke(this, EventArgs.Empty);
        if (SelectedFaculty == null) return;

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var assigned = db.FacultySubjects.AsNoTracking().Include(x => x.Subject)
            .Where(x => x.FacultyId == SelectedFaculty.Id)
            .OrderBy(x => x.Subject.Code)
            .ToList();
        foreach (var assignment in assigned) AssignedFacultySubjects.Add(assignment);
        var assignedIds = assigned.Select(x => x.SubjectId).ToHashSet();
        foreach (var subject in db.Subjects.AsNoTracking().OrderBy(x => x.Code).ToList().Where(x => !assignedIds.Contains(x.Id)))
            AvailableFacultySubjects.Add(subject);
    }

    private void ToggleFacultyActive()
    {
        if (SelectedFaculty == null) { FacultyMessage = "Select a faculty member to toggle."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var faculty = db.Faculty.FirstOrDefault(x => x.Id == SelectedFaculty.Id);
        if (faculty == null) return;
        faculty.IsActive = !faculty.IsActive;
        db.SaveChanges();
        FacultyMessage = faculty.IsActive ? "Activated." : "Deactivated.";
        SelectedFaculty = null;
        RefreshFaculty();
    }

    private void DeleteFaculty()
    {
        if (SelectedFaculty == null) { FacultyMessage = "Select a faculty member to delete."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var faculty = db.Faculty.FirstOrDefault(x => x.Id == SelectedFaculty.Id);
        if (faculty == null) return;
        if (db.CourseOfferings.Any(x => x.FacultyId == faculty.Id))
        {
            FacultyMessage = "Cannot delete a faculty member that is used by course offerings.";
            return;
        }
        db.FacultySubjects.RemoveRange(db.FacultySubjects.Where(x => x.FacultyId == faculty.Id));
        db.Faculty.Remove(faculty);
        db.SaveChanges();
        FacultyMessage = "Deleted.";
        SelectedFaculty = null;
        RefreshFaculty();
    }

    private void AddFacultySubject()
    {
        if (SelectedFaculty == null || SelectedAvailableSubjects.Count == 0)
        {
            FacultyMessage = "Select a faculty member and one or more available global subjects.";
            return;
        }
        var facultyId = SelectedFaculty.Id;
        var subjectIds = SelectedAvailableSubjects.Select(x => x.Id).Distinct().ToArray();
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var alreadyAssigned = db.FacultySubjects.Where(x => x.FacultyId == facultyId && subjectIds.Contains(x.SubjectId))
                .Select(x => x.SubjectId).ToHashSet();
            var subjectsToAdd = db.Subjects.AsNoTracking().Where(x => subjectIds.Contains(x.Id) && !alreadyAssigned.Contains(x.Id)).ToList();
            foreach (var subject in subjectsToAdd)
                db.FacultySubjects.Add(new FacultySubjectEntity { FacultyId = facultyId, SubjectId = subject.Id });
            db.SaveChanges();
            FacultyMessage = subjectsToAdd.Count == 0
                ? "The selected subjects are already assigned or no longer available."
                : $"Assigned {subjectsToAdd.Count} subject(s).";
            RefreshFacultySubjects();
        }
        catch (Exception exception) when (exception is DbUpdateException or SqliteException or InvalidOperationException)
        {
            FacultyMessage = $"Could not assign subjects: {exception.GetBaseException().Message}";
        }
    }

    private void RemoveFacultySubject()
    {
        if (SelectedFaculty == null || SelectedAssignedSubjects.Count == 0)
        {
            FacultyMessage = "Select one or more assigned subjects to remove.";
            return;
        }
        var facultyId = SelectedFaculty.Id;
        var subjectIds = SelectedAssignedSubjects.Select(x => x.SubjectId).Distinct().ToArray();
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var assignments = db.FacultySubjects
                .Where(x => x.FacultyId == facultyId && subjectIds.Contains(x.SubjectId)).ToList();
            db.FacultySubjects.RemoveRange(assignments);
            db.SaveChanges();
            FacultyMessage = $"Removed {assignments.Count} subject assignment(s).";
            RefreshFacultySubjects();
        }
        catch (Exception exception) when (exception is DbUpdateException or SqliteException or InvalidOperationException)
        {
            FacultyMessage = $"Could not remove subject assignments: {exception.GetBaseException().Message}";
        }
    }

    private void Generate()
    {
        Status = "Generating timetable…";
        Days.Clear();
        TimetableGenerator.Core.TimetableProblem problem;
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            problem = new PersistedTimetableProblemFactory(db).Create();
        }
        catch (InvalidOperationException exception)
        {
            Status = "SETUP REQUIRED";
            Summary = exception.Message;
            return;
        }
        var result = TimetableSolver.Solve(problem);
        Status = result.Status.ToString().ToUpperInvariant();
        Summary = result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible
            ? $"{result.Entries.Count} sessions • {result.Validation.Issues.Count(x => x.IsError)} errors • score {result.ObjectiveValue:F0}"
            : string.Join(Environment.NewLine, result.Diagnostics);
        if (result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible)
        {
            foreach (var day in DayOrder)
            {
                var periodCells = Enumerable.Range(1, 6).Select(period =>
                {
                    var entries = result.Entries.Where(x => x.StartPeriod.Day == day && x.StartPeriod.PeriodNumber == period).ToList();
                    var content = entries.Count == 0 ? "Free" : string.Join(Environment.NewLine, entries.Select(x => $"{x.Section.Name} • {x.Subject.Code}\n{x.Faculty.Name} • {x.Room.Name}"));
                    return new PeriodCell($"Period {period}", content);
                });
                Days.Add(new DaySchedule(day, periodCells.ToList()));
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null) { field = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName)); }
    private sealed class DelegateCommand(Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter)
        {
            return true;
        }


        public void Execute(object? parameter)
        {
            execute();
        }

    }

    private static readonly string[] DayOrder = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday"];
}

public sealed record DaySchedule(string Name, IReadOnlyList<PeriodCell> Periods);
public sealed record PeriodCell(string Label, string Content);
public sealed record CabinOption(Guid RoomId, string Label);

public sealed class FacultyDirectoryRow(FacultyEntity faculty, string designatedCabin) : INotifyPropertyChanged
{
    private string _designatedCabin = designatedCabin;

    public FacultyEntity Faculty { get; } = faculty;
    public Guid Id => Faculty.Id;
    public string EmployeeCode => Faculty.EmployeeCode;
    public string Name => Faculty.Name;
    public string? ShortName => Faculty.ShortName;
    public int MinimumWeeklyHours => Faculty.MinimumWeeklyHours;
    public int TargetWeeklyHours => Faculty.TargetWeeklyHours;
    public int MaximumWeeklyHours => Faculty.MaximumWeeklyHours;
    public bool IsActive => Faculty.IsActive;
    public string DesignatedCabin => _designatedCabin;

    public event PropertyChangedEventHandler? PropertyChanged;

    public void UpdateDesignatedCabin(string value)
    {
        if (_designatedCabin == value) return;
        _designatedCabin = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DesignatedCabin)));
    }
}

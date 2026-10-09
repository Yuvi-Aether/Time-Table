using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using TimetableGenerator.Solver;
using TimetableGenerator.Data;
using Microsoft.EntityFrameworkCore;

namespace TimetableGenerator.App;

public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private string _status = "Ready — load the included demo configuration to test the solver.";
    private string _summary = "No timetable has been generated yet.";
    private string _employeeCode = string.Empty;
    private string _facultyName = string.Empty;
    private string _facultyShortName = string.Empty;
    private string _cabinRoomId = string.Empty;
    private string _minimumHours = "0";
    private string _targetHours = "18";
    private string _maximumHours = "24";
    private string _facultyMessage = "Enter a faculty member, then select Save faculty.";
    private FacultyEntity? _selectedFaculty;
    private SubjectEntity? _selectedAvailableSubject;
    private FacultySubjectEntity? _selectedAssignedSubject;
    public ObservableCollection<DaySchedule> Days { get; } = [];
    public ObservableCollection<FacultyEntity> Faculty { get; } = [];
    public ObservableCollection<SubjectEntity> AvailableFacultySubjects { get; } = [];
    public ObservableCollection<FacultySubjectEntity> AssignedFacultySubjects { get; } = [];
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
    public string CabinRoomId { get => _cabinRoomId; set => Set(ref _cabinRoomId, value); }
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
            if (value != null)
            {
                EmployeeCode = value.EmployeeCode;
                FacultyName = value.Name;
                FacultyShortName = value.ShortName ?? string.Empty;
                CabinRoomId = value.CabinRoomId?.ToString("D") ?? string.Empty;
                MinimumHours = value.MinimumWeeklyHours.ToString(CultureInfo.InvariantCulture);
                TargetHours = value.TargetWeeklyHours.ToString(CultureInfo.InvariantCulture);
                MaximumHours = value.MaximumWeeklyHours.ToString(CultureInfo.InvariantCulture);
                FacultyMessage = "Editing selected faculty. Select a global subject to assign it.";
            }
            RefreshFacultySubjects();
        }
    }
    public SubjectEntity? SelectedAvailableSubject { get => _selectedAvailableSubject; set => Set(ref _selectedAvailableSubject, value); }
    public FacultySubjectEntity? SelectedAssignedSubject { get => _selectedAssignedSubject; set => Set(ref _selectedAssignedSubject, value); }

    public MainWindowViewModel()
    {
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
        ProjectDatabase.InitializeAsync(ProjectDatabase.DefaultDatabasePath).GetAwaiter().GetResult();
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(ProjectDatabase.DefaultDatabasePath));
        Faculty.Clear();
        foreach (var faculty in db.Faculty.AsNoTracking().OrderBy(x => x.Name)) Faculty.Add(faculty);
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
        Guid? cabinRoomId = null;
        var parsedCabinRoomId = Guid.Empty;
        if (!string.IsNullOrWhiteSpace(CabinRoomId) && !Guid.TryParse(CabinRoomId.Trim(), out parsedCabinRoomId))
        {
            FacultyMessage = "Cabin/Office room ID must be a valid ID.";
            return;
        }
        if (!string.IsNullOrWhiteSpace(CabinRoomId)) cabinRoomId = parsedCabinRoomId;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(ProjectDatabase.DefaultDatabasePath));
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
        db.SaveChanges();
        FacultyMessage = $"Saved {FacultyName.Trim()}.";
        EmployeeCode = FacultyName = FacultyShortName = CabinRoomId = string.Empty;
        SelectedFaculty = null;
        RefreshFaculty();
    }

    private void RefreshFacultySubjects()
    {
        AvailableFacultySubjects.Clear();
        AssignedFacultySubjects.Clear();
        SelectedAvailableSubject = null;
        SelectedAssignedSubject = null;
        if (SelectedFaculty == null) return;

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(ProjectDatabase.DefaultDatabasePath));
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
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(ProjectDatabase.DefaultDatabasePath));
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
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(ProjectDatabase.DefaultDatabasePath));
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
        if (SelectedFaculty == null || SelectedAvailableSubject == null)
        {
            FacultyMessage = "Select a faculty member and an available global subject.";
            return;
        }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(ProjectDatabase.DefaultDatabasePath));
        if (db.FacultySubjects.Any(x => x.FacultyId == SelectedFaculty.Id && x.SubjectId == SelectedAvailableSubject.Id))
        {
            FacultyMessage = "This subject is already assigned to the selected faculty member.";
            return;
        }
        db.FacultySubjects.Add(new FacultySubjectEntity { FacultyId = SelectedFaculty.Id, SubjectId = SelectedAvailableSubject.Id });
        db.SaveChanges();
        FacultyMessage = $"Assigned '{SelectedAvailableSubject.Code}'.";
        RefreshFacultySubjects();
    }

    private void RemoveFacultySubject()
    {
        if (SelectedFaculty == null || SelectedAssignedSubject == null)
        {
            FacultyMessage = "Select an assigned subject to remove.";
            return;
        }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(ProjectDatabase.DefaultDatabasePath));
        var assignment = db.FacultySubjects.FirstOrDefault(x => x.FacultyId == SelectedFaculty.Id && x.SubjectId == SelectedAssignedSubject.SubjectId);
        if (assignment == null) return;
        db.FacultySubjects.Remove(assignment);
        db.SaveChanges();
        FacultyMessage = "Removed subject assignment.";
        RefreshFacultySubjects();
    }

    private void Generate()
    {
        Status = "Generating timetable…";
        Days.Clear();
        TimetableGenerator.Core.TimetableProblem problem;
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(ProjectDatabase.DefaultDatabasePath));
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

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using TimetableGenerator.Solver;
using TimetableGenerator.Data;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace TimetableGenerator.App;

public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private string _status = "Ready — load the included demo configuration to test the solver.";
    private string _summary = "No timetable has been generated yet.";
    private string _employeeCode = string.Empty;
    private string _facultyName = string.Empty;
    private string _minimumHours = "0";
    private string _targetHours = "18";
    private string _maximumHours = "24";
    private string _facultyMessage = "Enter a faculty member, then select Save faculty.";
    private FacultyDirectoryRow? _selectedFaculty;
    public ObservableCollection<DaySchedule> Days { get; } = [];
    public ObservableCollection<FacultyDirectoryRow> Faculty { get; } = [];
    public ObservableCollection<SubjectChoice> AvailableSubjects { get; } = [];
    public ICommand GenerateCommand { get; }
    public ICommand SaveFacultyCommand { get; }
    public FacultyDirectoryRow? SelectedFaculty { get => _selectedFaculty; set { Set(ref _selectedFaculty, value); LoadSelectedFaculty(); } }
    public string Status { get => _status; private set => Set(ref _status, value); }
    public string Summary { get => _summary; private set => Set(ref _summary, value); }
    public string EmployeeCode { get => _employeeCode; set => Set(ref _employeeCode, value); }
    public string FacultyName { get => _facultyName; set => Set(ref _facultyName, value); }
    public string MinimumHours { get => _minimumHours; set => Set(ref _minimumHours, value); }
    public string TargetHours { get => _targetHours; set => Set(ref _targetHours, value); }
    public string MaximumHours { get => _maximumHours; set => Set(ref _maximumHours, value); }
    public string FacultyMessage { get => _facultyMessage; private set => Set(ref _facultyMessage, value); }

    public MainWindowViewModel()
    {
        GenerateCommand = new DelegateCommand(Generate);
        SaveFacultyCommand = new DelegateCommand(SaveFaculty);
        LoadFaculty();
    }

    private void LoadFaculty()
    {
        ProjectDatabase.InitializeAsync(ProjectDatabase.DefaultDatabasePath).GetAwaiter().GetResult();
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(ProjectDatabase.DefaultDatabasePath));
        AvailableSubjects.Clear();
        foreach (var subject in db.Subjects.AsNoTracking().OrderBy(x => x.Code))
            AvailableSubjects.Add(new SubjectChoice(subject.Id, subject.Code, subject.Name));
        Faculty.Clear();
        foreach (var faculty in db.Faculty.AsNoTracking().Include(x => x.Subjects).ThenInclude(x => x.Subject).OrderBy(x => x.Name))
            Faculty.Add(new FacultyDirectoryRow(faculty.Id, faculty.EmployeeCode, faculty.Name, faculty.MinimumWeeklyHours, faculty.TargetWeeklyHours, faculty.MaximumWeeklyHours,
                string.Join(", ", faculty.Subjects.OrderBy(x => x.Subject.Code).Select(x => x.Subject.Code))));
    }

    private void LoadSelectedFaculty()
    {
        if (SelectedFaculty == null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(ProjectDatabase.DefaultDatabasePath));
        var faculty = db.Faculty.Include(x => x.Subjects).FirstOrDefault(x => x.Id == SelectedFaculty.Id);
        if (faculty == null) return;
        EmployeeCode = faculty.EmployeeCode; FacultyName = faculty.Name;
        MinimumHours = faculty.MinimumWeeklyHours.ToString(CultureInfo.InvariantCulture);
TargetHours = faculty.TargetWeeklyHours.ToString(CultureInfo.InvariantCulture);
MaximumHours = faculty.MaximumWeeklyHours.ToString(CultureInfo.InvariantCulture);
        var selectedIds = faculty.Subjects.Select(x => x.SubjectId).ToHashSet();
        foreach (var subject in AvailableSubjects) subject.IsSelected = selectedIds.Contains(subject.Id);
        FacultyMessage = "Editing selected faculty member.";
    }

    private void SaveFaculty()
    {
        if (string.IsNullOrWhiteSpace(EmployeeCode) || string.IsNullOrWhiteSpace(FacultyName))
        {
            FacultyMessage = "Employee code and full name are required.";
            return;
        }
        if (!int.TryParse(MinimumHours, out var minimum) || !int.TryParse(TargetHours, out var target) || !int.TryParse(MaximumHours, out var maximum) || minimum < 0 || minimum > target || target > maximum)
        {
            FacultyMessage = "Use whole numbers where 0 ≤ minimum ≤ target ≤ maximum.";
            return;
        }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(ProjectDatabase.DefaultDatabasePath));
        if (db.Faculty.Any(x => x.EmployeeCode == EmployeeCode.Trim() && (SelectedFaculty == null || x.Id != SelectedFaculty.Id)))
        {
            FacultyMessage = $"Faculty code {EmployeeCode.Trim()} already exists.";
            return;
        }
        var faculty = SelectedFaculty == null
            ? new FacultyEntity { EmployeeCode = EmployeeCode.Trim(), Name = FacultyName.Trim(), MinimumWeeklyHours = minimum, TargetWeeklyHours = target, MaximumWeeklyHours = maximum }
            : db.Faculty.Include(x => x.Subjects).First(x => x.Id == SelectedFaculty.Id);
        faculty.EmployeeCode = EmployeeCode.Trim(); faculty.Name = FacultyName.Trim();
        faculty.MinimumWeeklyHours = minimum; faculty.TargetWeeklyHours = target; faculty.MaximumWeeklyHours = maximum;
        faculty.Subjects.Clear();
        foreach (var subject in AvailableSubjects.Where(x => x.IsSelected).GroupBy(x => x.Id).Select(x => x.First()))
            faculty.Subjects.Add(new FacultySubjectEntity { Faculty = faculty, SubjectId = subject.Id });
        if (SelectedFaculty == null) db.Faculty.Add(faculty);
        db.SaveChanges();
        FacultyMessage = $"Saved {FacultyName.Trim()}.";
        EmployeeCode = FacultyName = string.Empty;
        _selectedFaculty = null;
        LoadFaculty();
    }

    private void Generate()
    {
        Status = "Generating the demo timetable…";
        Days.Clear();
        var result = TimetableSolver.Solve(DemoProblemFactory.Create());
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
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }

    private static readonly string[] DayOrder = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday"];
}

public sealed record DaySchedule(string Name, IReadOnlyList<PeriodCell> Periods);
public sealed record PeriodCell(string Label, string Content);
public sealed record FacultyDirectoryRow(Guid Id, string EmployeeCode, string Name, int MinimumWeeklyHours, int TargetWeeklyHours, int MaximumWeeklyHours, string Subjects);

public sealed class SubjectChoice(Guid id, string code, string name) : INotifyPropertyChanged
{
    private bool _isSelected;
    public Guid Id { get; } = id;
    public string Code { get; } = code;
    public string Name { get; } = name;
    public bool IsSelected { get => _isSelected; set { _isSelected = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}

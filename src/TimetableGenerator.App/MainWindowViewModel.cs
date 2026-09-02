using System.Collections.ObjectModel;
using System.ComponentModel;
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
    private string _minimumHours = "0";
    private string _targetHours = "18";
    private string _maximumHours = "24";
    private string _facultyMessage = "Enter a faculty member, then select Save faculty.";
    public ObservableCollection<DaySchedule> Days { get; } = [];
    public ObservableCollection<FacultyEntity> Faculty { get; } = [];
    public ICommand GenerateCommand { get; }
    public ICommand SaveFacultyCommand { get; }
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
        Faculty.Clear();
        foreach (var faculty in db.Faculty.AsNoTracking().OrderBy(x => x.Name)) Faculty.Add(faculty);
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
        if (db.Faculty.Any(x => x.EmployeeCode == EmployeeCode.Trim()))
        {
            FacultyMessage = $"Faculty code {EmployeeCode.Trim()} already exists.";
            return;
        }
        db.Faculty.Add(new FacultyEntity { EmployeeCode = EmployeeCode.Trim(), Name = FacultyName.Trim(), MinimumWeeklyHours = minimum, TargetWeeklyHours = target, MaximumWeeklyHours = maximum });
        db.SaveChanges();
        FacultyMessage = $"Saved {FacultyName.Trim()}.";
        EmployeeCode = FacultyName = string.Empty;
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

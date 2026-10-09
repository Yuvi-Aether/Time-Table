using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public sealed class ProgramSemesterSubjectViewModel : INotifyPropertyChanged
{
    private readonly string _databasePath;
    private DepartmentEntity? _selectedDepartment;
    private BranchEntity? _selectedProgram;
    private SemesterEntity? _selectedSemester;
    private SubjectEntity? _selectedAvailableSubject;
    private ProgramSemesterSubjectEntity? _selectedAssignedSubject;
    private string _message = "Select a branch and semester to manage its global subjects.";

    public ObservableCollection<DepartmentEntity> Departments { get; } = [];
    public ObservableCollection<BranchEntity> Programs { get; } = [];
    public ObservableCollection<SemesterEntity> Semesters { get; } = [];
    public ObservableCollection<SubjectEntity> AvailableSubjects { get; } = [];
    public ObservableCollection<ProgramSemesterSubjectEntity> AssignedSubjects { get; } = [];
    public ICommand AddCommand { get; }
    public ICommand RemoveCommand { get; }

    public DepartmentEntity? SelectedDepartment
    {
        get => _selectedDepartment;
        set { Set(ref _selectedDepartment, value); LoadBranches(); }
    }
    public BranchEntity? SelectedProgram
    {
        get => _selectedProgram;
        set
        {
            Set(ref _selectedProgram, value);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasSelectedBranch)));
            LoadSemesters();
        }
    }
    public BranchEntity? SelectedBranch { get => SelectedProgram; set => SelectedProgram = value; }
    public bool HasSelectedBranch => SelectedProgram != null;
    public SemesterEntity? SelectedSemester
    {
        get => _selectedSemester;
        set { Set(ref _selectedSemester, value); RefreshSubjects(); }
    }
    public SubjectEntity? SelectedAvailableSubject { get => _selectedAvailableSubject; set => Set(ref _selectedAvailableSubject, value); }
    public ProgramSemesterSubjectEntity? SelectedAssignedSubject { get => _selectedAssignedSubject; set => Set(ref _selectedAssignedSubject, value); }
    public string Message { get => _message; set => Set(ref _message, value); }

    public ProgramSemesterSubjectViewModel(string? databasePath = null)
    {
        _databasePath = databasePath ?? ProjectDatabase.DefaultDatabasePath;
        AddCommand = new DelegateCommand(Add);
        RemoveCommand = new DelegateCommand(Remove);
        ProjectDatabase.InitializeAsync(_databasePath).GetAwaiter().GetResult();
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var department in db.Departments.AsNoTracking().OrderBy(x => x.Name)) Departments.Add(department);
    }

    private void LoadBranches()
    {
        Programs.Clear();
        Semesters.Clear();
        AvailableSubjects.Clear();
        AssignedSubjects.Clear();
        SelectedProgram = null;
        if (SelectedDepartment == null)
        {
            Message = "Select a department, then a branch and semester.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var branch in db.Branches.AsNoTracking()
                     .Where(x => x.DepartmentId == SelectedDepartment.Id)
                     .OrderBy(x => x.Name))
            Programs.Add(branch);
        Message = "Select a branch for the selected department.";
    }

    private void LoadSemesters()
    {
        Semesters.Clear(); AvailableSubjects.Clear(); AssignedSubjects.Clear();
        SelectedSemester = null;
        if (SelectedProgram == null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var semester in db.Semesters.AsNoTracking().Where(x => x.BranchId == SelectedProgram.Id).OrderBy(x => x.Number)) Semesters.Add(semester);
        Message = "Select a semester for the selected branch.";
    }

    private void RefreshSubjects()
    {
        AvailableSubjects.Clear(); AssignedSubjects.Clear();
        SelectedAvailableSubject = null; SelectedAssignedSubject = null;
        if (SelectedProgram == null || SelectedSemester == null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (!db.Semesters.Any(x => x.Id == SelectedSemester.Id && x.BranchId == SelectedProgram.Id))
        {
            Message = "The selected semester does not belong to the selected branch.";
            return;
        }
        var assigned = db.ProgramSemesterSubjects.AsNoTracking().Include(x => x.Subject)
            .Where(x => x.BranchId == SelectedProgram.Id && x.SemesterId == SelectedSemester.Id).OrderBy(x => x.Subject.Code).ToList();
        foreach (var mapping in assigned) AssignedSubjects.Add(mapping);
        var assignedIds = assigned.Select(x => x.SubjectId).ToHashSet();
        foreach (var subject in db.Subjects.AsNoTracking().OrderBy(x => x.Code).ToList()
                     .Where(x => GetOfficialSemesterNumber(x.Code) == SelectedSemester.Number && !assignedIds.Contains(x.Id)))
            AvailableSubjects.Add(subject);
        Message = "Select an available global subject to map it to this branch and semester.";
    }

    private static int? GetOfficialSemesterNumber(string code)
    {
        if (code.Length < 4 || !code.StartsWith("BE", StringComparison.OrdinalIgnoreCase)) return null;
        return int.TryParse(code.AsSpan(2, 2), out var semesterNumber) ? semesterNumber : null;
    }

    private void Add()
    {
        if (SelectedProgram == null || SelectedSemester == null || SelectedAvailableSubject == null)
        {
            Message = "Select a branch, semester, and global subject.";
            return;
        }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (!db.Semesters.Any(x => x.Id == SelectedSemester.Id && x.BranchId == SelectedProgram.Id))
        {
            Message = "The selected semester does not belong to the selected branch.";
            return;
        }
        if (db.ProgramSemesterSubjects.Any(x => x.BranchId == SelectedProgram.Id && x.SemesterId == SelectedSemester.Id && x.SubjectId == SelectedAvailableSubject.Id))
        {
            Message = "This subject is already assigned to the selected branch and semester.";
            return;
        }
        db.ProgramSemesterSubjects.Add(new ProgramSemesterSubjectEntity { BranchId = SelectedProgram.Id, SemesterId = SelectedSemester.Id, SubjectId = SelectedAvailableSubject.Id });
        db.SaveChanges();
        Message = $"Assigned '{SelectedAvailableSubject.Code}'.";
        RefreshSubjects();
    }

    private void Remove()
    {
        if (SelectedAssignedSubject == null) { Message = "Select an assigned subject to remove."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var mapping = db.ProgramSemesterSubjects.FirstOrDefault(x =>
            x.Id == SelectedAssignedSubject.Id &&
            x.BranchId == SelectedProgram!.Id &&
            x.SemesterId == SelectedSemester!.Id);
        if (mapping == null) return;
        db.ProgramSemesterSubjects.Remove(mapping);
        db.SaveChanges();
        Message = "Removed assignment.";
        RefreshSubjects();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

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
}

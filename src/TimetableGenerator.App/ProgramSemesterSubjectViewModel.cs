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
    private BranchEntity? _selectedProgram;
    private SemesterEntity? _selectedSemester;
    private SubjectEntity? _selectedAvailableSubject;
    private ProgramSemesterSubjectEntity? _selectedAssignedSubject;
    private string _message = "Select a program and semester to manage its global subjects.";

    public ObservableCollection<BranchEntity> Programs { get; } = [];
    public ObservableCollection<SemesterEntity> Semesters { get; } = [];
    public ObservableCollection<SubjectEntity> AvailableSubjects { get; } = [];
    public ObservableCollection<ProgramSemesterSubjectEntity> AssignedSubjects { get; } = [];
    public ICommand AddCommand { get; }
    public ICommand RemoveCommand { get; }

    public BranchEntity? SelectedProgram
    {
        get => _selectedProgram;
        set { Set(ref _selectedProgram, value); LoadSemesters(); }
    }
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
        foreach (var program in db.Branches.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name)) Programs.Add(program);
    }

    private void LoadSemesters()
    {
        Semesters.Clear(); AvailableSubjects.Clear(); AssignedSubjects.Clear();
        SelectedSemester = null;
        if (SelectedProgram == null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var semester in db.Semesters.AsNoTracking().Where(x => x.BranchId == SelectedProgram.Id && x.IsActive).OrderBy(x => x.Number)) Semesters.Add(semester);
        Message = "Select a semester for the selected program.";
    }

    private void RefreshSubjects()
    {
        AvailableSubjects.Clear(); AssignedSubjects.Clear();
        SelectedAvailableSubject = null; SelectedAssignedSubject = null;
        if (SelectedProgram == null || SelectedSemester == null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (!db.Semesters.Any(x => x.Id == SelectedSemester.Id && x.BranchId == SelectedProgram.Id))
        {
            Message = "The selected semester does not belong to the selected program.";
            return;
        }
        var assigned = db.ProgramSemesterSubjects.AsNoTracking().Include(x => x.Subject)
            .Where(x => x.BranchId == SelectedProgram.Id && x.SemesterId == SelectedSemester.Id).OrderBy(x => x.Subject.Code).ToList();
        foreach (var mapping in assigned) AssignedSubjects.Add(mapping);
        var assignedIds = assigned.Select(x => x.SubjectId).ToHashSet();
        foreach (var subject in db.Subjects.AsNoTracking().Where(x => x.IsActive && !assignedIds.Contains(x.Id)).OrderBy(x => x.Code)) AvailableSubjects.Add(subject);
        Message = "Select a global subject and add it to this program and semester.";
    }

    private void Add()
    {
        if (SelectedProgram == null || SelectedSemester == null || SelectedAvailableSubject == null)
        {
            Message = "Select a program, semester, and global subject.";
            return;
        }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (!db.Semesters.Any(x => x.Id == SelectedSemester.Id && x.BranchId == SelectedProgram.Id))
        {
            Message = "The selected semester does not belong to the selected program.";
            return;
        }
        if (db.ProgramSemesterSubjects.Any(x => x.BranchId == SelectedProgram.Id && x.SemesterId == SelectedSemester.Id && x.SubjectId == SelectedAvailableSubject.Id))
        {
            Message = "This subject is already assigned to the selected program and semester.";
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
        var mapping = db.ProgramSemesterSubjects.FirstOrDefault(x => x.Id == SelectedAssignedSubject.Id);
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
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }
}

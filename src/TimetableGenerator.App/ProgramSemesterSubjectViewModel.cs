using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public sealed class ProgramSemesterSubjectViewModel : INotifyPropertyChanged
{
    private readonly string _databasePath;
    private DepartmentEntity? _selectedDepartment;
    private BranchEntity? _selectedProgram;
    private SemesterEntity? _selectedSemester;
    private string _message = "Select a branch and semester to manage its global subjects.";

    public ObservableCollection<DepartmentEntity> Departments { get; } = [];
    public ObservableCollection<BranchEntity> Programs { get; } = [];
    public ObservableCollection<SemesterEntity> Semesters { get; } = [];
    public ObservableCollection<SubjectEntity> AvailableSubjects { get; } = [];
    public ObservableCollection<ProgramSemesterSubjectEntity> AssignedSubjects { get; } = [];
    public ObservableCollection<SubjectEntity> SelectedAvailableSubjects { get; } = [];
    public ObservableCollection<ProgramSemesterSubjectEntity> SelectedAssignedSubjects { get; } = [];
    public ICommand AddCommand { get; }
    public ICommand AddAllAvailableCommand { get; }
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
    public string Message { get => _message; set => Set(ref _message, value); }
    public event EventHandler? SubjectSelectionsReset;

    public ProgramSemesterSubjectViewModel(string? databasePath = null)
    {
        _databasePath = databasePath ?? ProjectDatabase.DefaultDatabasePath;
        AddCommand = new DelegateCommand(Add);
        AddAllAvailableCommand = new DelegateCommand(AddAllAvailable);
        RemoveCommand = new DelegateCommand(Remove);
        ProjectDatabase.InitializeAsync(_databasePath).GetAwaiter().GetResult();
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var department in db.Departments.AsNoTracking().OrderBy(x => x.Name)) Departments.Add(department);
    }

    private void LoadBranches()
    {
        ResetSubjectSelections();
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
        ResetSubjectSelections();
        Semesters.Clear(); AvailableSubjects.Clear(); AssignedSubjects.Clear();
        SelectedSemester = null;
        if (SelectedProgram == null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var semester in db.Semesters.AsNoTracking().Where(x => x.BranchId == SelectedProgram.Id).OrderBy(x => x.Number)) Semesters.Add(semester);
        Message = "Select a semester for the selected branch.";
    }

    private void RefreshSubjects()
    {
        ResetSubjectSelections();
        AvailableSubjects.Clear(); AssignedSubjects.Clear();
        if (SelectedProgram == null || SelectedSemester == null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (!db.Semesters.Any(x => x.Id == SelectedSemester.Id && x.BranchId == SelectedProgram.Id))
        {
            Message = "The selected semester does not belong to the selected branch.";
            return;
        }
        var assigned = db.ProgramSemesterSubjects.AsNoTracking().Include(x => x.Subject)
            .Where(x => x.BranchId == SelectedProgram.Id && x.SemesterId == SelectedSemester.Id && x.Subject.IsActive)
            .OrderBy(x => x.Subject.Code).ToList();
        foreach (var mapping in assigned) AssignedSubjects.Add(mapping);
        var assignedIds = assigned.Select(x => x.SubjectId).ToHashSet();
        foreach (var subject in db.Subjects.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Code).ToList()
                     .Where(x => (x.OfficialSemesterNumber ?? GetOfficialSemesterNumber(x.Code)) == SelectedSemester.Number && !assignedIds.Contains(x.Id)))
            AvailableSubjects.Add(subject);
        Message = "Select an available global subject to map it to this branch and semester.";
    }

    private static int? GetOfficialSemesterNumber(string code)
    {
        if (code.Length < 4 || !code.StartsWith("BE", StringComparison.OrdinalIgnoreCase)) return null;
        return int.TryParse(code.AsSpan(2, 2), out var semesterNumber) ? semesterNumber : null;
    }

    public void SetAvailableSubjectSelection(IEnumerable<SubjectEntity> subjects)
    {
        SelectedAvailableSubjects.Clear();
        foreach (var subject in subjects.DistinctBy(x => x.Id))
            SelectedAvailableSubjects.Add(subject);
    }

    public void SetAssignedSubjectSelection(IEnumerable<ProgramSemesterSubjectEntity> mappings)
    {
        SelectedAssignedSubjects.Clear();
        foreach (var mapping in mappings.DistinctBy(x => x.Id))
            SelectedAssignedSubjects.Add(mapping);
    }

    private void ResetSubjectSelections()
    {
        SelectedAvailableSubjects.Clear();
        SelectedAssignedSubjects.Clear();
        SubjectSelectionsReset?.Invoke(this, EventArgs.Empty);
    }

    private void Add()
    {
        try
        {
            AddSelectedSubjects();
        }
        catch (Exception exception)
        {
            var rootCause = exception;
            while (rootCause.InnerException != null) rootCause = rootCause.InnerException;
            Message = $"Could not add subjects: {rootCause.Message}";
        }
    }

    private void AddSelectedSubjects()
    {
        if (SelectedProgram == null || SelectedSemester == null)
        {
            Message = "Select a branch and semester before adding subjects.";
            return;
        }
        var subjectIds = SelectedAvailableSubjects.Select(x => x.Id).Distinct().ToArray();
        if (subjectIds.Length == 0)
        {
            Message = "Select one or more available subjects to add.";
            return;
        }
        var branchId = SelectedProgram.Id;
        var semesterId = SelectedSemester.Id;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (!db.Semesters.Any(x => x.Id == semesterId && x.BranchId == branchId))
        {
            Message = "The selected semester does not belong to the selected branch.";
            return;
        }
        // Load IDs before comparing. SQLite's translation of Contains over a Guid
        // collection can miss valid rows when the database contains mixed-case Guid
        // text values (as can happen in projects populated by different importers).
        var existingIds = db.ProgramSemesterSubjects
            .Where(x => x.BranchId == branchId && x.SemesterId == semesterId)
            .Select(x => x.SubjectId)
            .ToHashSet();
        var currentSubjectIds = db.Subjects.AsNoTracking().Where(x => x.IsActive)
            .Select(x => x.Id)
            .ToHashSet();
        var subjectsToAdd = subjectIds
            .Where(x => currentSubjectIds.Contains(x) && !existingIds.Contains(x))
            .Distinct()
            .ToList();
        foreach (var subjectId in subjectsToAdd)
            db.ProgramSemesterSubjects.Add(new ProgramSemesterSubjectEntity
            {
                BranchId = branchId,
                SemesterId = semesterId,
                SubjectId = subjectId
            });
        db.SaveChanges();
        var addedCount = subjectsToAdd.Count;
        RefreshSubjects();
        Message = addedCount == 0
            ? "The selected subjects are already assigned or no longer available."
            : $"Added {addedCount} subject(s) to the selected branch and semester.";
    }

    private void AddAllAvailable()
    {
        if (SelectedProgram == null || SelectedSemester == null)
        {
            Message = "Select a branch and semester before adding subjects.";
            return;
        }
        SetAvailableSubjectSelection(AvailableSubjects.ToList());
        Add();
    }

    private void Remove()
    {
        if (SelectedProgram == null || SelectedSemester == null)
        {
            Message = "Select a branch and semester before removing subjects.";
            return;
        }
        var mappingIds = SelectedAssignedSubjects.Select(x => x.Id).Distinct().ToArray();
        if (mappingIds.Length == 0)
        {
            Message = "Select one or more assigned subjects to remove.";
            return;
        }
        var branchId = SelectedProgram.Id;
        var semesterId = SelectedSemester.Id;
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            using var transaction = db.Database.BeginTransaction();
            var mappings = db.ProgramSemesterSubjects
                .Where(x => mappingIds.Contains(x.Id) && x.BranchId == branchId && x.SemesterId == semesterId)
                .ToList();
            var subjectIds = mappings.Select(x => x.SubjectId).ToArray();
            var offerings = db.CourseOfferings.Where(x => x.Section.SemesterId == semesterId &&
                x.AcademicYearId == SelectedSemester.AcademicYearId && subjectIds.Contains(x.SubjectId)).ToList();
            foreach (var offering in offerings) offering.IsActive = false;
            db.ProgramSemesterSubjects.RemoveRange(mappings);
            db.SaveChanges();
            transaction.Commit();
            RefreshSubjects();
            Message = mappings.Count == 0
                ? "The selected assignments are no longer present."
                : $"Removed {mappings.Count} subject assignment(s) and retired their course assignments.";
        }
        catch (Exception exception) when (exception is DbUpdateException or SqliteException)
        {
            Message = $"Could not remove curriculum subjects: {exception.GetBaseException().Message}";
        }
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

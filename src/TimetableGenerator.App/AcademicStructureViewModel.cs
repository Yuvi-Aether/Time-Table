using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public sealed class AcademicStructureViewModel : INotifyPropertyChanged
{
    private readonly string _databasePath;

    // Academic Years
    private string _academicYearName = string.Empty;
    private string _academicYearMessage = string.Empty;
    private AcademicYearEntity? _selectedAcademicYear;
    public ObservableCollection<AcademicYearEntity> AcademicYears { get; } = [];
    public ICommand AddAcademicYearCommand { get; }
    public ICommand ToggleAcademicYearActiveCommand { get; }
    public ICommand DeleteAcademicYearCommand { get; }

    // Departments
    private string _departmentName = string.Empty;
    private string _departmentCode = string.Empty;
    private string _departmentMessage = string.Empty;
    private DepartmentEntity? _selectedDepartment;
    public ObservableCollection<DepartmentEntity> Departments { get; } = [];
    public ICommand AddDepartmentCommand { get; }
    public ICommand ToggleDepartmentActiveCommand { get; }
    public ICommand DeleteDepartmentCommand { get; }

    // Programs are stored as BranchEntity for backward-compatible persistence.
    private string _programName = string.Empty;
    private string _programCode = string.Empty;
    private string _programMessage = string.Empty;
    private BranchEntity? _selectedProgram;
    public ObservableCollection<BranchEntity> Programs { get; } = [];
    public ICommand AddProgramCommand { get; }
    public ICommand ToggleProgramActiveCommand { get; }
    public ICommand DeleteProgramCommand { get; }

    // Semesters
    private string _semesterName = string.Empty;
    private int _semesterNumber = 1;
    private string _semesterMessage = string.Empty;
    private BranchEntity? _selectedSemesterBranch;
    private AcademicYearEntity? _selectedSemesterYear;
    private SemesterEntity? _selectedSemester;
    public ObservableCollection<SemesterEntity> Semesters { get; } = [];
    public ObservableCollection<BranchEntity> SemesterBranchList { get; } = [];
    public ObservableCollection<AcademicYearEntity> SemesterYearList { get; } = [];
    public ICommand AddSemesterCommand { get; }
    public ICommand ToggleSemesterActiveCommand { get; }
    public ICommand DeleteSemesterCommand { get; }

    // Sections
    private string _sectionName = string.Empty;
    private int _sectionCapacity = 30;
    private string _sectionMessage = string.Empty;
    private SemesterEntity? _selectedSectionSemester;
    private SectionEntity? _selectedSection;
    public ObservableCollection<SectionEntity> Sections { get; } = [];
    public ObservableCollection<SemesterEntity> SectionSemesterList { get; } = [];
    public ICommand AddSectionCommand { get; }
    public ICommand ToggleSectionActiveCommand { get; }
    public ICommand DeleteSectionCommand { get; }

    // Lab Batches
    private string _labBatchName = string.Empty;
    private int _labBatchCapacity = 25;
    private string _labBatchMessage = string.Empty;
    private SectionEntity? _selectedLabBatchSection;
    private LabBatchEntity? _selectedLabBatch;
    public ObservableCollection<LabBatchEntity> LabBatches { get; } = [];
    public ObservableCollection<SectionEntity> LabBatchSectionList { get; } = [];
    public ICommand AddLabBatchCommand { get; }
    public ICommand ToggleLabBatchActiveCommand { get; }
    public ICommand DeleteLabBatchCommand { get; }

    // Properties
    public string AcademicYearName { get => _academicYearName; set => Set(ref _academicYearName, value); }
    public string AcademicYearMessage { get => _academicYearMessage; set => Set(ref _academicYearMessage, value); }
    public AcademicYearEntity? SelectedAcademicYear { get => _selectedAcademicYear; set { Set(ref _selectedAcademicYear, value); RefreshDependents(); } }

    public string DepartmentName { get => _departmentName; set => Set(ref _departmentName, value); }
    public string DepartmentCode { get => _departmentCode; set => Set(ref _departmentCode, value); }
    public string DepartmentMessage { get => _departmentMessage; set => Set(ref _departmentMessage, value); }
    public DepartmentEntity? SelectedDepartment { get => _selectedDepartment; set { Set(ref _selectedDepartment, value); RefreshDependents(); } }

    public string ProgramName { get => _programName; set => Set(ref _programName, value); }
    public string ProgramCode { get => _programCode; set => Set(ref _programCode, value); }
    public string ProgramMessage { get => _programMessage; set => Set(ref _programMessage, value); }
    public BranchEntity? SelectedProgram { get => _selectedProgram; set => Set(ref _selectedProgram, value); }

    public string SemesterName { get => _semesterName; set => Set(ref _semesterName, value); }
    public int SemesterNumber { get => _semesterNumber; set => Set(ref _semesterNumber, value); }
    public string SemesterMessage { get => _semesterMessage; set => Set(ref _semesterMessage, value); }
    public BranchEntity? SelectedSemesterBranch { get => _selectedSemesterBranch; set { Set(ref _selectedSemesterBranch, value); RefreshDependents(); } }
    public AcademicYearEntity? SelectedSemesterYear { get => _selectedSemesterYear; set => Set(ref _selectedSemesterYear, value); }
    public SemesterEntity? SelectedSemester { get => _selectedSemester; set => Set(ref _selectedSemester, value); }

    public string SectionName { get => _sectionName; set => Set(ref _sectionName, value); }
    public int SectionCapacity { get => _sectionCapacity; set => Set(ref _sectionCapacity, value); }
    public string SectionMessage { get => _sectionMessage; set => Set(ref _sectionMessage, value); }
    public SemesterEntity? SelectedSectionSemester { get => _selectedSectionSemester; set { Set(ref _selectedSectionSemester, value); RefreshDependents(); } }
    public SectionEntity? SelectedSection { get => _selectedSection; set => Set(ref _selectedSection, value); }

    public string LabBatchName { get => _labBatchName; set => Set(ref _labBatchName, value); }
    public int LabBatchCapacity { get => _labBatchCapacity; set => Set(ref _labBatchCapacity, value); }
    public string LabBatchMessage { get => _labBatchMessage; set => Set(ref _labBatchMessage, value); }
    public SectionEntity? SelectedLabBatchSection { get => _selectedLabBatchSection; set => Set(ref _selectedLabBatchSection, value); }
    public LabBatchEntity? SelectedLabBatch { get => _selectedLabBatch; set => Set(ref _selectedLabBatch, value); }

    public AcademicStructureViewModel(string? databasePath = null)
    {
        _databasePath = databasePath ?? ProjectDatabase.DefaultDatabasePath;

        // Academic Year Commands
        AddAcademicYearCommand = new DelegateCommand(AddAcademicYear);
        ToggleAcademicYearActiveCommand = new DelegateCommand(ToggleAcademicYearActive);
        DeleteAcademicYearCommand = new DelegateCommand(DeleteAcademicYear);

        // Department Commands
        AddDepartmentCommand = new DelegateCommand(AddDepartment);
        ToggleDepartmentActiveCommand = new DelegateCommand(ToggleDepartmentActive);
        DeleteDepartmentCommand = new DelegateCommand(DeleteDepartment);

        // Program Commands
        AddProgramCommand = new DelegateCommand(AddProgram);
        ToggleProgramActiveCommand = new DelegateCommand(ToggleProgramActive);
        DeleteProgramCommand = new DelegateCommand(DeleteProgram);

        // Semester Commands
        AddSemesterCommand = new DelegateCommand(AddSemester);
        ToggleSemesterActiveCommand = new DelegateCommand(ToggleSemesterActive);
        DeleteSemesterCommand = new DelegateCommand(DeleteSemester);

        // Section Commands
        AddSectionCommand = new DelegateCommand(AddSection);
        ToggleSectionActiveCommand = new DelegateCommand(ToggleSectionActive);
        DeleteSectionCommand = new DelegateCommand(DeleteSection);

        AddLabBatchCommand = new DelegateCommand(AddLabBatch);
        ToggleLabBatchActiveCommand = new DelegateCommand(ToggleLabBatchActive);
        DeleteLabBatchCommand = new DelegateCommand(DeleteLabBatch);

        LoadAllData();
    }

    private void LoadAllData()
    {
        ProjectDatabase.InitializeAsync(_databasePath).GetAwaiter().GetResult();
        RefreshAllLists();
    }

    private void RefreshAllLists()
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));

        AcademicYears.Clear();
        foreach (var year in db.AcademicYears.AsNoTracking().OrderBy(x => x.Name))
            AcademicYears.Add(year);

        Departments.Clear();
        foreach (var dept in db.Departments.AsNoTracking().OrderBy(x => x.Name))
            Departments.Add(dept);

        Programs.Clear();
        foreach (var branch in db.Branches.AsNoTracking().Include(x => x.Department).OrderBy(x => x.Name))
            Programs.Add(branch);

        SemesterYearList.Clear();
        foreach (var year in db.AcademicYears.AsNoTracking().OrderBy(x => x.Name))
            SemesterYearList.Add(year);

        SemesterBranchList.Clear();
        foreach (var branch in db.Branches.AsNoTracking().Include(x => x.Department).OrderBy(x => x.Name))
            SemesterBranchList.Add(branch);

        Semesters.Clear();
        foreach (var sem in db.Semesters.AsNoTracking().Include(x => x.Branch).Include(x => x.AcademicYear).OrderBy(x => x.Name))
            Semesters.Add(sem);

        SectionSemesterList.Clear();
        foreach (var sem in db.Semesters.AsNoTracking().Include(x => x.Branch).Include(x => x.AcademicYear).OrderBy(x => x.Name))
            SectionSemesterList.Add(sem);

        Sections.Clear();
        foreach (var section in db.Sections.AsNoTracking().Include(x => x.Semester).OrderBy(x => x.Name))
            Sections.Add(section);

        LabBatchSectionList.Clear();
        foreach (var section in db.Sections.AsNoTracking().Include(x => x.Semester).OrderBy(x => x.Name))
            LabBatchSectionList.Add(section);

        LabBatches.Clear();
        foreach (var batch in db.LabBatches.AsNoTracking().Include(x => x.Section).OrderBy(x => x.Section.Name).ThenBy(x => x.Name))
            LabBatches.Add(batch);
    }

    private void RefreshDependents()
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));

        if (SelectedSemesterBranch != null)
        {
            SectionSemesterList.Clear();
            foreach (var sem in db.Semesters.AsNoTracking().Where(x => x.BranchId == SelectedSemesterBranch.Id).Include(x => x.AcademicYear).OrderBy(x => x.Name))
                SectionSemesterList.Add(sem);
        }
    }

    // Academic Year Methods
    private void AddAcademicYear()
    {
        if (string.IsNullOrWhiteSpace(AcademicYearName))
        {
            AcademicYearMessage = "Academic year name is required.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (db.AcademicYears.Any(x => x.Name == AcademicYearName.Trim()))
        {
            AcademicYearMessage = $"Academic year '{AcademicYearName}' already exists.";
            return;
        }

        db.AcademicYears.Add(new AcademicYearEntity { Name = AcademicYearName.Trim(), IsActive = false });
        db.SaveChanges();
        AcademicYearMessage = $"Added '{AcademicYearName}'.";
        AcademicYearName = string.Empty;
        RefreshAllLists();
    }

    private void ToggleAcademicYearActive()
    {
        if (SelectedAcademicYear == null)
        {
            AcademicYearMessage = "Select an academic year to toggle.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var year = db.AcademicYears.FirstOrDefault(x => x.Id == SelectedAcademicYear.Id);
        if (year != null)
        {
            year.IsActive = !year.IsActive;
            db.SaveChanges();
            RefreshAllLists();
            AcademicYearMessage = year.IsActive ? "Activated." : "Deactivated.";
        }
    }

    private void DeleteAcademicYear()
    {
        if (SelectedAcademicYear == null)
        {
            AcademicYearMessage = "Select an academic year to delete.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var year = db.AcademicYears.FirstOrDefault(x => x.Id == SelectedAcademicYear.Id);
        if (year != null)
        {
            db.AcademicYears.Remove(year);
            db.SaveChanges();
            RefreshAllLists();
            AcademicYearMessage = "Deleted.";
        }
    }

    // Department Methods
    private void AddDepartment()
    {
        if (string.IsNullOrWhiteSpace(DepartmentName) || string.IsNullOrWhiteSpace(DepartmentCode))
        {
            DepartmentMessage = "Department name and code are required.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (db.Departments.Any(x => x.Code == DepartmentCode.Trim()))
        {
            DepartmentMessage = $"Department code '{DepartmentCode}' already exists.";
            return;
        }

        db.Departments.Add(new DepartmentEntity { Name = DepartmentName.Trim(), Code = DepartmentCode.Trim() });
        db.SaveChanges();
        DepartmentMessage = $"Added '{DepartmentName}'.";
        DepartmentName = DepartmentCode = string.Empty;
        RefreshAllLists();
    }

    private void ToggleDepartmentActive()
    {
        if (SelectedDepartment == null)
        {
            DepartmentMessage = "Select a department to toggle.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var dept = db.Departments.FirstOrDefault(x => x.Id == SelectedDepartment.Id);
        if (dept != null)
        {
            DepartmentMessage = "Departments do not have active/inactive status.";
        }
    }

    private void DeleteDepartment()
    {
        if (SelectedDepartment == null)
        {
            DepartmentMessage = "Select a department to delete.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var dept = db.Departments.FirstOrDefault(x => x.Id == SelectedDepartment.Id);
        if (dept != null)
        {
            if (db.Branches.Any(x => x.DepartmentId == dept.Id))
            {
                DepartmentMessage = "Cannot delete a department with branches.";
                return;
            }

            db.Departments.Remove(dept);
            db.SaveChanges();
            RefreshAllLists();
            DepartmentMessage = "Deleted.";
        }
    }

    // Program Methods
    private void AddProgram()
    {
        if (string.IsNullOrWhiteSpace(ProgramName) || string.IsNullOrWhiteSpace(ProgramCode))
        {
            ProgramMessage = "Program name and code are required.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (db.Branches.Any(x => x.Code == ProgramCode.Trim()))
        {
            ProgramMessage = $"Program code '{ProgramCode}' already exists.";
            return;
        }
        db.Branches.Add(new BranchEntity 
        { 
            Name = ProgramName.Trim(), 
            Code = ProgramCode.Trim(),
            IsActive = true
        });
        db.SaveChanges();
        ProgramMessage = $"Added '{ProgramName}'.";
        ProgramName = ProgramCode = string.Empty;
        RefreshAllLists();
    }

    private void ToggleProgramActive()
    {
        if (SelectedProgram == null)
        {
            ProgramMessage = "Select a program to toggle.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var branch = db.Branches.FirstOrDefault(x => x.Id == SelectedProgram.Id);
        if (branch != null)
        {
            branch.IsActive = !branch.IsActive;
            db.SaveChanges();
            RefreshAllLists();
            ProgramMessage = branch.IsActive ? "Activated." : "Deactivated.";
        }
    }

    private void DeleteProgram()
    {
        if (SelectedProgram == null)
        {
            ProgramMessage = "Select a program to delete.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var branch = db.Branches.FirstOrDefault(x => x.Id == SelectedProgram.Id);
        if (branch != null)
        {
            if (db.Semesters.Any(x => x.BranchId == branch.Id))
            {
                ProgramMessage = "Cannot delete a program with semesters.";
                return;
            }

            db.Branches.Remove(branch);
            db.SaveChanges();
            RefreshAllLists();
            ProgramMessage = "Deleted.";
        }
    }

    // Semester Methods
    private void AddSemester()
    {
        if (string.IsNullOrWhiteSpace(SemesterName))
        {
            SemesterMessage = "Semester name is required.";
            return;
        }

        if (SemesterNumber < 1 || SemesterNumber > 8)
        {
            SemesterMessage = "Semester number must be between 1 and 8.";
            return;
        }

        if (SelectedSemesterBranch == null || SelectedSemesterYear == null)
        {
            SemesterMessage = "Select a program and academic year for the semester.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        db.Semesters.Add(new SemesterEntity
        {
            Name = SemesterName.Trim(),
            Number = SemesterNumber,
            BranchId = SelectedSemesterBranch.Id,
            AcademicYearId = SelectedSemesterYear.Id,
            IsActive = true
        });
        db.SaveChanges();
        SemesterMessage = $"Added '{SemesterName}'.";
        SemesterName = string.Empty;
        SemesterNumber = 1;
        SelectedSemesterBranch = null;
        SelectedSemesterYear = null;
        RefreshAllLists();
    }

    private void ToggleSemesterActive()
    {
        if (SelectedSemester == null)
        {
            SemesterMessage = "Select a semester to toggle.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var sem = db.Semesters.FirstOrDefault(x => x.Id == SelectedSemester.Id);
        if (sem != null)
        {
            sem.IsActive = !sem.IsActive;
            db.SaveChanges();
            RefreshAllLists();
            SemesterMessage = sem.IsActive ? "Activated." : "Deactivated.";
        }
    }

    private void DeleteSemester()
    {
        if (SelectedSemester == null)
        {
            SemesterMessage = "Select a semester to delete.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var sem = db.Semesters.FirstOrDefault(x => x.Id == SelectedSemester.Id);
        if (sem != null)
        {
            if (db.Sections.Any(x => x.SemesterId == sem.Id))
            {
                SemesterMessage = "Cannot delete a semester with sections.";
                return;
            }

            db.Semesters.Remove(sem);
            db.SaveChanges();
            RefreshAllLists();
            SemesterMessage = "Deleted.";
        }
    }

    // Section Methods
    private void AddSection()
    {
        if (string.IsNullOrWhiteSpace(SectionName))
        {
            SectionMessage = "Section name is required.";
            return;
        }

        if (SectionCapacity <= 0)
        {
            SectionMessage = "Section capacity must be greater than 0.";
            return;
        }

        if (SelectedSectionSemester == null)
        {
            SectionMessage = "Select a semester for the section.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (db.Sections.Any(x => x.SemesterId == SelectedSectionSemester.Id && x.Name == SectionName.Trim()))
        {
            SectionMessage = $"Section '{SectionName}' already exists in this semester.";
            return;
        }

        db.Sections.Add(new SectionEntity
        {
            Name = SectionName.Trim(),
            SemesterId = SelectedSectionSemester.Id,
            Capacity = SectionCapacity,
            IsActive = true
        });
        db.SaveChanges();
        SectionMessage = $"Added '{SectionName}'.";
        SectionName = string.Empty;
        SectionCapacity = 30;
        SelectedSectionSemester = null;
        RefreshAllLists();
    }

    private void ToggleSectionActive()
    {
        if (SelectedSection == null)
        {
            SectionMessage = "Select a section to toggle.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var section = db.Sections.FirstOrDefault(x => x.Id == SelectedSection.Id);
        if (section != null)
        {
            section.IsActive = !section.IsActive;
            db.SaveChanges();
            RefreshAllLists();
            SectionMessage = section.IsActive ? "Activated." : "Deactivated.";
        }
    }

    private void DeleteSection()
    {
        if (SelectedSection == null)
        {
            SectionMessage = "Select a section to delete.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var section = db.Sections.FirstOrDefault(x => x.Id == SelectedSection.Id);
        if (section != null)
        {
            if (db.LabBatches.Any(x => x.SectionId == section.Id))
            {
                SectionMessage = "Cannot delete a class section with lab batches.";
                return;
            }
            if (db.CourseOfferings.Any(x => x.SectionId == section.Id))
            {
                SectionMessage = "Cannot delete a section with course offerings.";
                return;
            }

            db.Sections.Remove(section);
            db.SaveChanges();
            RefreshAllLists();
            SectionMessage = "Deleted.";
        }
    }

    // Lab Batch Methods
    private void AddLabBatch()
    {
        if (string.IsNullOrWhiteSpace(LabBatchName))
        {
            LabBatchMessage = "Lab batch name is required.";
            return;
        }
        if (LabBatchCapacity <= 0)
        {
            LabBatchMessage = "Lab batch capacity must be greater than 0.";
            return;
        }
        if (SelectedLabBatchSection == null)
        {
            LabBatchMessage = "Select a class section for the lab batch.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (db.LabBatches.Any(x => x.SectionId == SelectedLabBatchSection.Id && x.Name == LabBatchName.Trim()))
        {
            LabBatchMessage = $"Lab batch '{LabBatchName}' already exists in this class section.";
            return;
        }
        db.LabBatches.Add(new LabBatchEntity
        {
            Name = LabBatchName.Trim(),
            Capacity = LabBatchCapacity,
            SectionId = SelectedLabBatchSection.Id,
            IsActive = true
        });
        db.SaveChanges();
        LabBatchMessage = $"Added '{LabBatchName}'.";
        LabBatchName = string.Empty;
        LabBatchCapacity = 25;
        SelectedLabBatchSection = null;
        RefreshAllLists();
    }

    private void ToggleLabBatchActive()
    {
        if (SelectedLabBatch == null)
        {
            LabBatchMessage = "Select a lab batch to toggle.";
            return;
        }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var batch = db.LabBatches.FirstOrDefault(x => x.Id == SelectedLabBatch.Id);
        if (batch == null) return;
        batch.IsActive = !batch.IsActive;
        db.SaveChanges();
        RefreshAllLists();
        LabBatchMessage = batch.IsActive ? "Activated." : "Deactivated.";
    }

    private void DeleteLabBatch()
    {
        if (SelectedLabBatch == null)
        {
            LabBatchMessage = "Select a lab batch to delete.";
            return;
        }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var batch = db.LabBatches.FirstOrDefault(x => x.Id == SelectedLabBatch.Id);
        if (batch == null) return;
        db.LabBatches.Remove(batch);
        db.SaveChanges();
        RefreshAllLists();
        LabBatchMessage = "Deleted.";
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

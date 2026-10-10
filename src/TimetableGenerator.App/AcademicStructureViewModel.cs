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

    // Branches are stored as BranchEntity for backward-compatible persistence.
    private string _programName = string.Empty;
    private string _programCode = string.Empty;
    private string _programMessage = string.Empty;
    private BranchEntity? _selectedProgram;
    private DepartmentEntity? _selectedBranchDepartment;
    public ObservableCollection<BranchEntity> Programs { get; } = [];
    public ICommand AddProgramCommand { get; }
    public ICommand ToggleProgramActiveCommand { get; }
    public ICommand DeleteProgramCommand { get; }
    public ObservableCollection<DepartmentEntity> BranchDepartmentList { get; } = [];

    // Semesters
    private string _semesterName = string.Empty;
    private int _semesterNumber = 1;
    private string _semesterMessage = string.Empty;
    private BranchEntity? _selectedSemesterBranch;
    private DepartmentEntity? _selectedSemesterDepartment;
    private AcademicYearEntity? _selectedSemesterYear;
    private SemesterEntity? _selectedSemester;
    public ObservableCollection<SemesterEntity> Semesters { get; } = [];
    public ObservableCollection<BranchEntity> SemesterBranchList { get; } = [];
    public ObservableCollection<AcademicYearEntity> SemesterYearList { get; } = [];
    public ObservableCollection<DepartmentEntity> SemesterDepartmentList { get; } = [];
    public ICommand AddSemesterCommand { get; }
    public ICommand ToggleSemesterActiveCommand { get; }
    public ICommand DeleteSemesterCommand { get; }

    // Sections
    private string _sectionName = string.Empty;
    private int _sectionCapacity = 30;
    private string _sectionMessage = string.Empty;
    private SemesterEntity? _selectedSectionSemester;
    private DepartmentEntity? _selectedSectionDepartment;
    private BranchEntity? _selectedSectionBranch;
    private SectionEntity? _selectedSection;
    public ObservableCollection<SectionEntity> Sections { get; } = [];
    public ObservableCollection<SemesterEntity> SectionSemesterList { get; } = [];
    public ObservableCollection<DepartmentEntity> SectionDepartmentList { get; } = [];
    public ObservableCollection<BranchEntity> SectionBranchList { get; } = [];
    public ICommand AddSectionCommand { get; }
    public ICommand ToggleSectionActiveCommand { get; }
    public ICommand DeleteSectionCommand { get; }

    // Lab Batches
    private string _labBatchName = string.Empty;
    private int _labBatchCapacity = 25;
    private string _labBatchMessage = string.Empty;
    private SectionEntity? _selectedLabBatchSection;
    private DepartmentEntity? _selectedLabBatchDepartment;
    private BranchEntity? _selectedLabBatchBranch;
    private SemesterEntity? _selectedLabBatchSemester;
    private LabBatchEntity? _selectedLabBatch;
    public ObservableCollection<LabBatchEntity> LabBatches { get; } = [];
    public ObservableCollection<SectionEntity> LabBatchSectionList { get; } = [];
    public ObservableCollection<DepartmentEntity> LabBatchDepartmentList { get; } = [];
    public ObservableCollection<BranchEntity> LabBatchBranchList { get; } = [];
    public ObservableCollection<SemesterEntity> LabBatchSemesterList { get; } = [];
    public ICommand AddLabBatchCommand { get; }
    public ICommand ToggleLabBatchActiveCommand { get; }
    public ICommand DeleteLabBatchCommand { get; }

    private DepartmentEntity? _selectedStructureDepartment;
    private AcademicDivisionEntity? _selectedAcademicDivision;
    private AcademicBatchEntity? _selectedAcademicBatch;
    private string _divisionCountText = "1";
    private string _batchesPerDivisionText = "1";
    private string _newDivisionName = string.Empty;
    private string _newBatchName = string.Empty;
    private string _divisionEditName = string.Empty;
    private string _batchEditName = string.Empty;
    private string _academicStructureMessage = string.Empty;
    public ObservableCollection<AcademicDivisionEntity> AcademicDivisions { get; } = [];
    public ObservableCollection<AcademicBatchEntity> AcademicBatches { get; } = [];
    public ICommand GenerateAcademicStructureCommand { get; }
    public ICommand AddAcademicDivisionCommand { get; }
    public ICommand AddAcademicBatchCommand { get; }
    public ICommand SaveAcademicDivisionNameCommand { get; }
    public ICommand SaveAcademicBatchNameCommand { get; }
    public ICommand CancelAcademicStructureEntryCommand { get; }

    // Properties
    public string AcademicYearName { get => _academicYearName; set => Set(ref _academicYearName, value); }
    public string AcademicYearMessage { get => _academicYearMessage; set => Set(ref _academicYearMessage, value); }
    public AcademicYearEntity? SelectedAcademicYear { get => _selectedAcademicYear; set => Set(ref _selectedAcademicYear, value); }

    public string DepartmentName { get => _departmentName; set => Set(ref _departmentName, value); }
    public string DepartmentCode { get => _departmentCode; set => Set(ref _departmentCode, value); }
    public string DepartmentMessage { get => _departmentMessage; set => Set(ref _departmentMessage, value); }
    public DepartmentEntity? SelectedDepartment { get => _selectedDepartment; set => Set(ref _selectedDepartment, value); }

    public string ProgramName { get => _programName; set => Set(ref _programName, value); }
    public string ProgramCode { get => _programCode; set => Set(ref _programCode, value); }
    public string ProgramMessage { get => _programMessage; set => Set(ref _programMessage, value); }
    public BranchEntity? SelectedProgram { get => _selectedProgram; set => Set(ref _selectedProgram, value); }
    public DepartmentEntity? SelectedBranchDepartment { get => _selectedBranchDepartment; set => Set(ref _selectedBranchDepartment, value); }

    // UI aliases retain the established persistence/API names while presenting the real hierarchy.
    public string BranchName { get => ProgramName; set => ProgramName = value; }
    public string BranchCode { get => ProgramCode; set => ProgramCode = value; }
    public string BranchMessage { get => ProgramMessage; set => ProgramMessage = value; }
    public BranchEntity? SelectedBranch { get => SelectedProgram; set => SelectedProgram = value; }
    public ObservableCollection<BranchEntity> Branches => Programs;
    public ICommand AddBranchCommand => AddProgramCommand;
    public ICommand ToggleBranchActiveCommand => ToggleProgramActiveCommand;
    public ICommand DeleteBranchCommand => DeleteProgramCommand;

    public string SemesterName { get => _semesterName; set => Set(ref _semesterName, value); }
    public int SemesterNumber { get => _semesterNumber; set => Set(ref _semesterNumber, value); }
    public string SemesterMessage { get => _semesterMessage; set => Set(ref _semesterMessage, value); }
    public DepartmentEntity? SelectedSemesterDepartment { get => _selectedSemesterDepartment; set { Set(ref _selectedSemesterDepartment, value); LoadBranchesForDepartment(SemesterBranchList, value); SelectedSemesterBranch = null; } }
    public BranchEntity? SelectedSemesterBranch { get => _selectedSemesterBranch; set => Set(ref _selectedSemesterBranch, value); }
    public AcademicYearEntity? SelectedSemesterYear { get => _selectedSemesterYear; set => Set(ref _selectedSemesterYear, value); }
    public SemesterEntity? SelectedSemester { get => _selectedSemester; set => Set(ref _selectedSemester, value); }

    public string SectionName { get => _sectionName; set => Set(ref _sectionName, value); }
    public int SectionCapacity { get => _sectionCapacity; set => Set(ref _sectionCapacity, value); }
    public string SectionMessage { get => _sectionMessage; set => Set(ref _sectionMessage, value); }
    public DepartmentEntity? SelectedSectionDepartment { get => _selectedSectionDepartment; set { Set(ref _selectedSectionDepartment, value); LoadBranchesForDepartment(SectionBranchList, value); SelectedSectionBranch = null; } }
    public BranchEntity? SelectedSectionBranch { get => _selectedSectionBranch; set { Set(ref _selectedSectionBranch, value); LoadSemestersForBranch(SectionSemesterList, value); SelectedSectionSemester = null; } }
    public SemesterEntity? SelectedSectionSemester { get => _selectedSectionSemester; set => Set(ref _selectedSectionSemester, value); }
    public SectionEntity? SelectedSection { get => _selectedSection; set => Set(ref _selectedSection, value); }
    public void SelectSection(Guid id)
    {
        var section = Sections.FirstOrDefault(x => x.Id == id);
        if (section == null) return;
        var semester = Semesters.FirstOrDefault(x => x.Id == section.SemesterId);
        var branch = semester == null ? null : Programs.FirstOrDefault(x => x.Id == semester.BranchId);
        var department = branch?.DepartmentId is Guid departmentId ? Departments.FirstOrDefault(x => x.Id == departmentId) : null;
        SelectedSectionDepartment = department;
        SelectedSectionBranch = branch;
        SelectedSectionSemester = semester;
        SelectedSection = section;
    }

    public string LabBatchName { get => _labBatchName; set => Set(ref _labBatchName, value); }
    public int LabBatchCapacity { get => _labBatchCapacity; set => Set(ref _labBatchCapacity, value); }
    public string LabBatchMessage { get => _labBatchMessage; set => Set(ref _labBatchMessage, value); }
    public DepartmentEntity? SelectedLabBatchDepartment { get => _selectedLabBatchDepartment; set { Set(ref _selectedLabBatchDepartment, value); LoadBranchesForDepartment(LabBatchBranchList, value); SelectedLabBatchBranch = null; } }
    public BranchEntity? SelectedLabBatchBranch { get => _selectedLabBatchBranch; set { Set(ref _selectedLabBatchBranch, value); LoadSemestersForBranch(LabBatchSemesterList, value); SelectedLabBatchSemester = null; } }
    public SemesterEntity? SelectedLabBatchSemester { get => _selectedLabBatchSemester; set { Set(ref _selectedLabBatchSemester, value); LoadSectionsForSemester(value); SelectedLabBatchSection = null; } }
    public SectionEntity? SelectedLabBatchSection { get => _selectedLabBatchSection; set => Set(ref _selectedLabBatchSection, value); }
    public LabBatchEntity? SelectedLabBatch { get => _selectedLabBatch; set => Set(ref _selectedLabBatch, value); }

    public DepartmentEntity? SelectedStructureDepartment { get => _selectedStructureDepartment; set { Set(ref _selectedStructureDepartment, value); LoadAcademicDivisions(); } }
    public AcademicDivisionEntity? SelectedAcademicDivision { get => _selectedAcademicDivision; set { Set(ref _selectedAcademicDivision, value); DivisionEditName = value?.Name ?? string.Empty; LoadAcademicBatches(); } }
    public AcademicBatchEntity? SelectedAcademicBatch { get => _selectedAcademicBatch; set { Set(ref _selectedAcademicBatch, value); BatchEditName = value?.Name ?? string.Empty; } }
    public string DivisionCountText { get => _divisionCountText; set => Set(ref _divisionCountText, value); }
    public string BatchesPerDivisionText { get => _batchesPerDivisionText; set => Set(ref _batchesPerDivisionText, value); }
    public string NewDivisionName { get => _newDivisionName; set => Set(ref _newDivisionName, value); }
    public string NewBatchName { get => _newBatchName; set => Set(ref _newBatchName, value); }
    public string DivisionEditName { get => _divisionEditName; set => Set(ref _divisionEditName, value); }
    public string BatchEditName { get => _batchEditName; set => Set(ref _batchEditName, value); }
    public string AcademicStructureMessage { get => _academicStructureMessage; set => Set(ref _academicStructureMessage, value); }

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
        GenerateAcademicStructureCommand = new DelegateCommand(GenerateAcademicStructure);
        AddAcademicDivisionCommand = new DelegateCommand(AddAcademicDivision);
        AddAcademicBatchCommand = new DelegateCommand(AddAcademicBatch);
        SaveAcademicDivisionNameCommand = new DelegateCommand(SaveAcademicDivisionName);
        SaveAcademicBatchNameCommand = new DelegateCommand(SaveAcademicBatchName);
        CancelAcademicStructureEntryCommand = new DelegateCommand(CancelAcademicStructureEntry);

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

        CopyDepartments(BranchDepartmentList);
        CopyDepartments(SemesterDepartmentList);
        CopyDepartments(SectionDepartmentList);
        CopyDepartments(LabBatchDepartmentList);

        Programs.Clear();
        foreach (var branch in db.Branches.AsNoTracking().Include(x => x.Department).OrderBy(x => x.Name))
            Programs.Add(branch);

        SemesterYearList.Clear();
        foreach (var year in db.AcademicYears.AsNoTracking().OrderBy(x => x.Name))
            SemesterYearList.Add(year);

        SemesterBranchList.Clear();

        Semesters.Clear();
        foreach (var sem in db.Semesters.AsNoTracking().Include(x => x.Branch).ThenInclude(x => x.Department).Include(x => x.AcademicYear).OrderBy(x => x.Name))
            Semesters.Add(sem);

        SectionSemesterList.Clear();

        Sections.Clear();
        foreach (var section in db.Sections.AsNoTracking().Include(x => x.Semester).ThenInclude(x => x.Branch).ThenInclude(x => x.Department).OrderBy(x => x.Name))
            Sections.Add(section);

        LabBatchSectionList.Clear();
        LabBatchSectionList.Clear();

        LabBatches.Clear();
        foreach (var batch in db.LabBatches.AsNoTracking().Include(x => x.Section).ThenInclude(x => x.Semester).ThenInclude(x => x.Branch).ThenInclude(x => x.Department).OrderBy(x => x.Section.Name).ThenBy(x => x.Name))
            LabBatches.Add(batch);
    }

    private void CopyDepartments(ObservableCollection<DepartmentEntity> destination)
    {
        destination.Clear();
        foreach (var department in Departments) destination.Add(department);
    }

    private void LoadAcademicDivisions()
    {
        AcademicDivisions.Clear();
        AcademicBatches.Clear();
        SelectedAcademicDivision = null;
        if (SelectedStructureDepartment is null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var division in db.AcademicDivisions.AsNoTracking().Include(x => x.Batches).Where(x => x.DepartmentId == SelectedStructureDepartment.Id).OrderBy(x => x.Name))
            AcademicDivisions.Add(division);
    }

    private void LoadAcademicBatches()
    {
        AcademicBatches.Clear();
        if (SelectedAcademicDivision is null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var batch in db.AcademicBatches.AsNoTracking().Where(x => x.DivisionId == SelectedAcademicDivision.Id).OrderBy(x => x.Name))
            AcademicBatches.Add(batch);
    }

    private void GenerateAcademicStructure()
    {
        if (SelectedStructureDepartment is null) { AcademicStructureMessage = "Select a department first."; return; }
        if (!int.TryParse(DivisionCountText, out var divisionCount) || divisionCount <= 0 ||
            !int.TryParse(BatchesPerDivisionText, out var batchCount) || batchCount <= 0)
        { AcademicStructureMessage = "Division and batch counts must be positive whole numbers."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (db.AcademicDivisions.Any(x => x.DepartmentId == SelectedStructureDepartment.Id))
        { AcademicStructureMessage = "This department already has divisions. Add or edit them below to avoid duplicates."; return; }
        using var transaction = db.Database.BeginTransaction();
        for (var i = 0; i < divisionCount; i++)
        {
            var suffix = ToLetters(i);
            var division = new AcademicDivisionEntity { DepartmentId = SelectedStructureDepartment.Id, Name = $"Division {suffix}" };
            db.AcademicDivisions.Add(division);
            for (var j = 1; j <= batchCount; j++)
                db.AcademicBatches.Add(new AcademicBatchEntity { DivisionId = division.Id, Name = $"Batch {suffix}{j}" });
        }
        db.SaveChanges();
        transaction.Commit();
        AcademicStructureMessage = $"Created {divisionCount} divisions and {divisionCount * batchCount} batches for {SelectedStructureDepartment.Name}.";
        LoadAcademicDivisions();
        SelectedAcademicDivision = AcademicDivisions.FirstOrDefault();
    }

    private static string ToLetters(int zeroBased)
    {
        var label = string.Empty;
        for (var value = zeroBased + 1; value > 0; value = (value - 1) / 26)
            label = (char)('A' + (value - 1) % 26) + label;
        return label;
    }

    private void AddAcademicDivision()
    {
        if (SelectedStructureDepartment is null) { AcademicStructureMessage = "Select a department first."; return; }
        var name = NewDivisionName.Trim();
        if (name.Length == 0) { AcademicStructureMessage = "Division name is required."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (db.AcademicDivisions.Any(x => x.DepartmentId == SelectedStructureDepartment.Id && x.Name == name))
        { AcademicStructureMessage = "A division with that name already exists in this department."; return; }
        var division = new AcademicDivisionEntity { DepartmentId = SelectedStructureDepartment.Id, Name = name };
        db.AcademicDivisions.Add(division);
        db.SaveChanges();
        NewDivisionName = string.Empty;
        AcademicStructureMessage = $"Added {name}.";
        LoadAcademicDivisions();
        SelectedAcademicDivision = AcademicDivisions.FirstOrDefault(x => x.Id == division.Id);
    }

    private void AddAcademicBatch()
    {
        if (SelectedAcademicDivision is null) { AcademicStructureMessage = "Select a division first."; return; }
        var name = NewBatchName.Trim();
        if (name.Length == 0) { AcademicStructureMessage = "Batch name is required."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (db.AcademicBatches.Any(x => x.DivisionId == SelectedAcademicDivision.Id && x.Name == name))
        { AcademicStructureMessage = "A batch with that name already exists in this division."; return; }
        var batch = new AcademicBatchEntity { DivisionId = SelectedAcademicDivision.Id, Name = name };
        db.AcademicBatches.Add(batch);
        db.SaveChanges();
        SelectedAcademicDivision.Batches.Add(batch);
        NewBatchName = string.Empty;
        AcademicStructureMessage = $"Added {name} to {SelectedAcademicDivision.Name}.";
        LoadAcademicBatches();
    }

    private void SaveAcademicDivisionName()
    {
        if (SelectedAcademicDivision is null) { AcademicStructureMessage = "Select a division to rename."; return; }
        var name = DivisionEditName.Trim();
        if (name.Length == 0) { AcademicStructureMessage = "Division name is required."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var division = db.AcademicDivisions.FirstOrDefault(x => x.Id == SelectedAcademicDivision.Id);
        if (division is null) { AcademicStructureMessage = "Division no longer exists. Reload and try again."; return; }
        if (db.AcademicDivisions.Any(x => x.DepartmentId == division.DepartmentId && x.Id != division.Id && x.Name == name))
        { AcademicStructureMessage = "A division with that name already exists in this department."; return; }
        division.Name = name;
        db.SaveChanges();
        AcademicStructureMessage = "Division renamed.";
        LoadAcademicDivisions();
        SelectedAcademicDivision = AcademicDivisions.FirstOrDefault(x => x.Id == division.Id);
    }

    private void SaveAcademicBatchName()
    {
        if (SelectedAcademicBatch is null) { AcademicStructureMessage = "Select a batch to rename."; return; }
        var name = BatchEditName.Trim();
        if (name.Length == 0) { AcademicStructureMessage = "Batch name is required."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var batch = db.AcademicBatches.FirstOrDefault(x => x.Id == SelectedAcademicBatch.Id);
        if (batch is null) { AcademicStructureMessage = "Batch no longer exists. Reload and try again."; return; }
        if (db.AcademicBatches.Any(x => x.DivisionId == batch.DivisionId && x.Id != batch.Id && x.Name == name))
        { AcademicStructureMessage = "A batch with that name already exists in this division."; return; }
        batch.Name = name;
        db.SaveChanges();
        AcademicStructureMessage = "Batch renamed.";
        LoadAcademicBatches();
        SelectedAcademicBatch = AcademicBatches.FirstOrDefault(x => x.Id == batch.Id);
    }

    public void DeleteSelectedAcademicDivision()
    {
        if (SelectedAcademicDivision is null) { AcademicStructureMessage = "Select a division to delete."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var division = db.AcademicDivisions.FirstOrDefault(x => x.Id == SelectedAcademicDivision.Id);
        if (division is null) { AcademicStructureMessage = "Division no longer exists."; return; }
        if (db.AcademicBatches.Any(x => x.DivisionId == division.Id))
        { AcademicStructureMessage = "Remove this division’s batches before deleting the division."; return; }
        db.AcademicDivisions.Remove(division);
        db.SaveChanges();
        AcademicStructureMessage = "Division deleted.";
        LoadAcademicDivisions();
    }

    public void DeleteSelectedAcademicBatch()
    {
        if (SelectedAcademicBatch is null) { AcademicStructureMessage = "Select a batch to delete."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var batch = db.AcademicBatches.FirstOrDefault(x => x.Id == SelectedAcademicBatch.Id);
        if (batch is null) { AcademicStructureMessage = "Batch no longer exists."; return; }
        db.AcademicBatches.Remove(batch);
        db.SaveChanges();
        SelectedAcademicDivision?.Batches.RemoveAll(x => x.Id == batch.Id);
        AcademicStructureMessage = "Batch deleted.";
        LoadAcademicBatches();
    }

    private void CancelAcademicStructureEntry()
    {
        NewDivisionName = string.Empty;
        NewBatchName = string.Empty;
        AcademicStructureMessage = string.Empty;
    }

    private void LoadBranchesForDepartment(ObservableCollection<BranchEntity> destination, DepartmentEntity? department)
    {
        destination.Clear();
        if (department == null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var branch in db.Branches.AsNoTracking().Where(x => x.DepartmentId == department.Id).OrderBy(x => x.Name)) destination.Add(branch);
    }

    private void LoadSemestersForBranch(ObservableCollection<SemesterEntity> destination, BranchEntity? branch)
    {
        destination.Clear();
        if (branch == null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var semester in db.Semesters.AsNoTracking().Where(x => x.BranchId == branch.Id).OrderBy(x => x.Number)) destination.Add(semester);
    }

    private void LoadSectionsForSemester(SemesterEntity? semester)
    {
        LabBatchSectionList.Clear();
        if (semester == null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var section in db.Sections.AsNoTracking().Where(x => x.SemesterId == semester.Id).OrderBy(x => x.Name)) LabBatchSectionList.Add(section);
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
            ProgramMessage = "Branch name and code are required.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (db.Branches.Any(x => x.Code == ProgramCode.Trim()))
        {
            ProgramMessage = $"Branch code '{ProgramCode}' already exists.";
            return;
        }
        if (SelectedBranchDepartment == null)
        {
            ProgramMessage = "Select a department for the branch.";
            return;
        }
        db.Branches.Add(new BranchEntity 
        { 
            Name = ProgramName.Trim(), 
            Code = ProgramCode.Trim(),
            IsActive = true,
            DepartmentId = SelectedBranchDepartment.Id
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
            ProgramMessage = "Select a branch to toggle.";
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
            ProgramMessage = "Select a branch to delete.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var branch = db.Branches.FirstOrDefault(x => x.Id == SelectedProgram.Id);
        if (branch != null)
        {
            if (db.Semesters.Any(x => x.BranchId == branch.Id))
            {
                ProgramMessage = "Cannot delete a branch with semesters.";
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
            SemesterMessage = "Select a department, branch, and academic year for the semester.";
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

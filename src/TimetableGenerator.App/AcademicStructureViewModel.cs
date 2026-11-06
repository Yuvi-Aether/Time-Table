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
    private DateTimeOffset? _semesterStartDate;
    private DateTimeOffset? _semesterEndDate;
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

    private AcademicYearEntity? _selectedStructureYear;
    private SectionEntity? _selectedStructureDivision;
    private LabBatchEntity? _selectedStructureBatch;
    private string _divisionCountText = string.Empty;
    private string _batchesPerDivisionText = string.Empty;
    private string _structureNewDivisionName = string.Empty;
    private string _structureNewBatchName = string.Empty;
    private string _divisionEditName = string.Empty;
    private string _batchEditName = string.Empty;
    private string _academicStructureMessage = string.Empty;
    public ObservableCollection<SectionEntity> StructureDivisions { get; } = [];
    public ObservableCollection<LabBatchEntity> StructureBatches { get; } = [];
    public ObservableCollection<DepartmentEntity> StructureDepartmentList { get; } = [];
    public ObservableCollection<BranchEntity> StructureBranchList { get; } = [];
    public ObservableCollection<SemesterEntity> StructureSemesterList { get; } = [];
    public ObservableCollection<SectionEntity> SelectedStructureDivisions { get; } = [];
    public ObservableCollection<LabBatchEntity> SelectedStructureBatches { get; } = [];
    public ObservableCollection<SemesterEntity> SelectedSemesters { get; } = [];
    public ICommand GenerateAcademicStructureCommand { get; }
    public ICommand AddAcademicDivisionCommand { get; }
    public ICommand AddAcademicBatchCommand { get; }
    public ICommand SaveAcademicDivisionNameCommand { get; }
    public ICommand SaveAcademicBatchNameCommand { get; }
    public ICommand CancelAcademicStructureEntryCommand { get; }
    public ICommand ActivateSemesterCommand { get; }
    public ICommand DeactivateSemesterCommand { get; }
    public ICommand DeleteSelectedSemestersCommand { get; }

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
    public DateTimeOffset? SemesterStartDate { get => _semesterStartDate; set => Set(ref _semesterStartDate, value); }
    public DateTimeOffset? SemesterEndDate { get => _semesterEndDate; set => Set(ref _semesterEndDate, value); }
    public string SemesterMessage { get => _semesterMessage; set => Set(ref _semesterMessage, value); }
    public bool IsEditingSemester => SelectedSemester is not null;
    public string SemesterSaveButtonText => IsEditingSemester ? "Update selected semester" : "Save semester";
    public DepartmentEntity? SelectedSemesterDepartment { get => _selectedSemesterDepartment; set { Set(ref _selectedSemesterDepartment, value); LoadBranchesForDepartment(SemesterBranchList, value); SelectedSemesterBranch = null; } }
    public BranchEntity? SelectedSemesterBranch { get => _selectedSemesterBranch; set => Set(ref _selectedSemesterBranch, value); }
    public AcademicYearEntity? SelectedSemesterYear { get => _selectedSemesterYear; set => Set(ref _selectedSemesterYear, value); }
    public SemesterEntity? SelectedSemester
    {
        get => _selectedSemester;
        set
        {
            Set(ref _selectedSemester, value);
            Notify(nameof(IsEditingSemester));
            Notify(nameof(SemesterSaveButtonText));
            if (value is null)
            {
                SemesterName = string.Empty;
                SemesterNumber = 1;
                SemesterStartDate = null;
                SemesterEndDate = null;
                SelectedSemesterDepartment = null;
                SelectedSemesterBranch = null;
                SelectedSemesterYear = null;
                return;
            }

            SemesterName = value.Name;
            SemesterNumber = value.Number;
            SelectedSemesterDepartment = value.Branch.Department;
            SelectedSemesterBranch = SemesterBranchList.FirstOrDefault(x => x.Id == value.BranchId);
            SelectedSemesterYear = SemesterYearList.FirstOrDefault(x => x.Id == value.AcademicYearId);
            SemesterStartDate = value.TermStartDate is { } start
                ? new DateTimeOffset(DateTime.SpecifyKind(start, DateTimeKind.Unspecified))
                : null;
            SemesterEndDate = value.TermEndDate is { } end
                ? new DateTimeOffset(DateTime.SpecifyKind(end, DateTimeKind.Unspecified))
                : null;
            SemesterMessage = value.TermStartDate is null || value.TermEndDate is null
                ? $"Editing '{value.Name}'. Enter both term dates, then update this semester."
                : $"Editing '{value.Name}'. Make changes and update this semester.";
        }
    }

    public string SectionName { get => _sectionName; set => Set(ref _sectionName, value); }
    public string SectionMessage { get => _sectionMessage; set => Set(ref _sectionMessage, value); }
    public DepartmentEntity? SelectedSectionDepartment { get => _selectedSectionDepartment; set { Set(ref _selectedSectionDepartment, value); LoadBranchesForDepartment(SectionBranchList, value); SelectedSectionBranch = null; } }
    public BranchEntity? SelectedSectionBranch { get => _selectedSectionBranch; set { Set(ref _selectedSectionBranch, value); LoadStructureSemesters(); } }
    public SemesterEntity? SelectedSectionSemester { get => _selectedSectionSemester; set { Set(ref _selectedSectionSemester, value); LoadStructureDivisions(); } }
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
    public string LabBatchMessage { get => _labBatchMessage; set => Set(ref _labBatchMessage, value); }
    public DepartmentEntity? SelectedLabBatchDepartment { get => _selectedLabBatchDepartment; set { Set(ref _selectedLabBatchDepartment, value); LoadBranchesForDepartment(LabBatchBranchList, value); SelectedLabBatchBranch = null; } }
    public BranchEntity? SelectedLabBatchBranch { get => _selectedLabBatchBranch; set { Set(ref _selectedLabBatchBranch, value); LoadSemestersForBranch(LabBatchSemesterList, value); SelectedLabBatchSemester = null; } }
    public SemesterEntity? SelectedLabBatchSemester { get => _selectedLabBatchSemester; set { Set(ref _selectedLabBatchSemester, value); LoadSectionsForSemester(value); SelectedLabBatchSection = null; } }
    public SectionEntity? SelectedLabBatchSection { get => _selectedLabBatchSection; set => Set(ref _selectedLabBatchSection, value); }
    public LabBatchEntity? SelectedLabBatch { get => _selectedLabBatch; set => Set(ref _selectedLabBatch, value); }

    public AcademicYearEntity? SelectedStructureYear { get => _selectedStructureYear; set { Set(ref _selectedStructureYear, value); LoadStructureDepartments(); SelectedStructureDepartment = null; } }
    public DepartmentEntity? SelectedStructureDepartment { get => SelectedSectionDepartment; set { SelectedSectionDepartment = value; LoadStructureBranches(); SelectedStructureBranch = null; Notify(nameof(SelectedStructureDepartment)); } }
    public BranchEntity? SelectedStructureBranch { get => SelectedSectionBranch; set { SelectedSectionBranch = value; Notify(nameof(SelectedStructureBranch)); } }
    public SemesterEntity? SelectedStructureSemester { get => SelectedSectionSemester; set { SelectedSectionSemester = value; Notify(nameof(SelectedStructureSemester)); } }
    public SectionEntity? SelectedStructureDivision { get => _selectedStructureDivision; set { Set(ref _selectedStructureDivision, value); DivisionEditName = value?.DisplayName ?? string.Empty; LoadStructureBatches(); Notify(nameof(SelectedDivisionBatchSummary)); } }
    public LabBatchEntity? SelectedStructureBatch { get => _selectedStructureBatch; set { Set(ref _selectedStructureBatch, value); BatchEditName = value?.DisplayName ?? string.Empty; } }
    public string DivisionCountText { get => _divisionCountText; set => Set(ref _divisionCountText, value); }
    public string BatchesPerDivisionText { get => _batchesPerDivisionText; set => Set(ref _batchesPerDivisionText, value); }
    public string StructureNewDivisionName { get => _structureNewDivisionName; set => Set(ref _structureNewDivisionName, value); }
    public string StructureNewBatchName { get => _structureNewBatchName; set => Set(ref _structureNewBatchName, value); }
    public string DivisionEditName { get => _divisionEditName; set => Set(ref _divisionEditName, value); }
    public string BatchEditName { get => _batchEditName; set => Set(ref _batchEditName, value); }
    public string AcademicStructureMessage { get => _academicStructureMessage; set => Set(ref _academicStructureMessage, value); }
    public string SelectedDivisionBatchSummary => SelectedStructureDivision is null ? "Select a division to see its batches." : $"{StructureBatches.Count} batches in {SelectedStructureDivision.DisplayName}.";
    private void LoadStructureDepartments()
    {
        StructureDepartmentList.Clear();
        if (SelectedStructureYear is null) return;
        foreach (var department in Departments.OrderBy(x => x.Name)) StructureDepartmentList.Add(department);
    }

    private void LoadStructureBranches()
    {
        StructureBranchList.Clear();
        if (SelectedStructureYear is null || SelectedStructureDepartment is null) return;
        foreach (var branch in SectionBranchList.OrderBy(x => x.Name)) StructureBranchList.Add(branch);
    }

    public void SetSelectedSemesters(IEnumerable<SemesterEntity> semesters) => ReplaceSelection(SelectedSemesters, semesters);
    public void SetSelectedStructureDivisions(IEnumerable<SectionEntity> divisions) => ReplaceSelection(SelectedStructureDivisions, divisions);
    public void SetSelectedStructureBatches(IEnumerable<LabBatchEntity> batches) => ReplaceSelection(SelectedStructureBatches, batches);

    private static void ReplaceSelection<T>(ObservableCollection<T> destination, IEnumerable<T> selection)
    {
        destination.Clear();
        foreach (var item in selection) destination.Add(item);
    }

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
        DeleteSemesterCommand = new DelegateCommand(DeleteSelectedSemesters);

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
        ActivateSemesterCommand = new DelegateCommand(() => SetSelectedSemestersActive(true));
        DeactivateSemesterCommand = new DelegateCommand(() => SetSelectedSemestersActive(false));
        DeleteSelectedSemestersCommand = new DelegateCommand(DeleteSelectedSemesters);

        LoadAllData();
    }

    private void LoadAllData()
    {
        ProjectDatabase.InitializeAsync(_databasePath).GetAwaiter().GetResult();
        RefreshAllLists();
    }

    private void RefreshAllLists()
    {
        var structureYearId = SelectedStructureYear?.Id;
        var structureDepartmentId = SelectedStructureDepartment?.Id;
        var structureBranchId = SelectedStructureBranch?.Id;
        var structureSemesterId = SelectedStructureSemester?.Id;
        var structureDivisionId = SelectedStructureDivision?.Id;
        var structureBatchId = SelectedStructureBatch?.Id;
        var selectedSemesterId = SelectedSemester?.Id;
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
        SelectedSemester = selectedSemesterId.HasValue
            ? Semesters.FirstOrDefault(x => x.Id == selectedSemesterId.Value)
            : null;

        SectionSemesterList.Clear();

        Sections.Clear();
        foreach (var section in db.Sections.AsNoTracking().Include(x => x.Semester).ThenInclude(x => x.Branch).ThenInclude(x => x.Department).OrderBy(x => x.Name))
            Sections.Add(section);

        LabBatchSectionList.Clear();
        LabBatchSectionList.Clear();

        LabBatches.Clear();
        foreach (var batch in db.LabBatches.AsNoTracking().Include(x => x.Section).ThenInclude(x => x.Semester).ThenInclude(x => x.Branch).ThenInclude(x => x.Department).OrderBy(x => x.Section.Name).ThenBy(x => x.Name))
            LabBatches.Add(batch);

        if (structureYearId.HasValue) SelectedStructureYear = AcademicYears.FirstOrDefault(x => x.Id == structureYearId.Value);
        if (structureDepartmentId.HasValue) SelectedStructureDepartment = StructureDepartmentList.FirstOrDefault(x => x.Id == structureDepartmentId.Value);
        if (structureBranchId.HasValue) SelectedStructureBranch = StructureBranchList.FirstOrDefault(x => x.Id == structureBranchId.Value);
        if (structureSemesterId.HasValue) SelectedStructureSemester = StructureSemesterList.FirstOrDefault(x => x.Id == structureSemesterId.Value);
        if (structureDivisionId.HasValue) SelectedStructureDivision = StructureDivisions.FirstOrDefault(x => x.Id == structureDivisionId.Value);
        if (structureBatchId.HasValue) SelectedStructureBatch = StructureBatches.FirstOrDefault(x => x.Id == structureBatchId.Value);
    }

    private void CopyDepartments(ObservableCollection<DepartmentEntity> destination)
    {
        destination.Clear();
        foreach (var department in Departments) destination.Add(department);
    }

    private void LoadStructureSemesters()
    {
        SectionSemesterList.Clear();
        StructureSemesterList.Clear();
        StructureDivisions.Clear();
        StructureBatches.Clear();
        SelectedStructureDivisions.Clear();
        SelectedStructureBatches.Clear();
        SelectedSectionSemester = null;
        if (SelectedStructureYear is null || SelectedStructureDepartment is null || SelectedSectionBranch is null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var semesters = db.Semesters.AsNoTracking().Where(x => x.BranchId == SelectedSectionBranch.Id &&
            x.AcademicYearId == SelectedStructureYear.Id && x.Branch.DepartmentId == SelectedStructureDepartment.Id)
            .OrderBy(x => x.Number).ToList();
        foreach (var semester in semesters)
        {
            SectionSemesterList.Add(semester);
            StructureSemesterList.Add(semester);
        }
    }

    private void LoadStructureDivisions()
    {
        StructureDivisions.Clear();
        StructureBatches.Clear();
        SelectedStructureDivisions.Clear();
        SelectedStructureBatches.Clear();
        SelectedStructureDivision = null;
        if (SelectedSectionSemester is null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var division in db.Sections.AsNoTracking().Where(x => x.SemesterId == SelectedSectionSemester.Id).OrderBy(x => x.Name))
            StructureDivisions.Add(division);
    }

    private void LoadStructureBatches()
    {
        StructureBatches.Clear();
        SelectedStructureBatches.Clear();
        if (SelectedStructureDivision is null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var batch in db.LabBatches.AsNoTracking().Where(x => x.SectionId == SelectedStructureDivision.Id).OrderBy(x => x.Name))
            StructureBatches.Add(batch);
        Notify(nameof(SelectedDivisionBatchSummary));
    }

    private void GenerateAcademicStructure()
    {
        if (!HasCompleteStructureSelection()) return;
        var semester = SelectedSectionSemester!;
        if (!int.TryParse(DivisionCountText, out var divisionCount) || divisionCount <= 0 ||
            !int.TryParse(BatchesPerDivisionText, out var batchCount) || batchCount <= 0)
        { AcademicStructureMessage = "Division and batch counts must be positive whole numbers."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (db.Sections.Any(x => x.SemesterId == semester.Id))
        { AcademicStructureMessage = "This semester already has divisions. Add or edit them below to avoid duplicates."; return; }
        using var transaction = db.Database.BeginTransaction();
        for (var i = 0; i < divisionCount; i++)
        {
            var suffix = ToLetters(i);
            var division = new SectionEntity { SemesterId = semester.Id, Name = suffix };
            db.Sections.Add(division);
            for (var j = 1; j <= batchCount; j++)
                db.LabBatches.Add(new LabBatchEntity { SectionId = division.Id, Name = $"{suffix}{j}" });
        }
        db.SaveChanges();
        transaction.Commit();
        AcademicStructureMessage = $"Created {divisionCount} divisions and {divisionCount * batchCount} batches for {semester.Name}.";
        LoadStructureDivisions();
        SelectedStructureDivision = StructureDivisions.FirstOrDefault();
        RefreshAllLists();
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
        if (!HasCompleteStructureSelection()) return;
        var semester = SelectedSectionSemester!;
        var name = StructureNewDivisionName.Trim();
        if (name.Length == 0) { AcademicStructureMessage = "Division name is required."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (db.Sections.Any(x => x.SemesterId == semester.Id && x.Name == name))
        { AcademicStructureMessage = "A division with that name already exists in this semester."; return; }
        var division = new SectionEntity { SemesterId = semester.Id, Name = name };
        db.Sections.Add(division);
        db.SaveChanges();
        StructureNewDivisionName = string.Empty;
        AcademicStructureMessage = $"Added {name}.";
        RefreshAllLists();
        LoadStructureDivisions();
        SelectedStructureDivision = StructureDivisions.FirstOrDefault(x => x.Id == division.Id);
    }

    private void AddAcademicBatch()
    {
        if (SelectedStructureDivision is null) { AcademicStructureMessage = "Select a division first."; return; }
        var name = StructureNewBatchName.Trim();
        if (name.Length == 0) { AcademicStructureMessage = "Batch name is required."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (db.LabBatches.Any(x => x.SectionId == SelectedStructureDivision.Id && x.Name == name))
        { AcademicStructureMessage = "A batch with that name already exists in this division."; return; }
        db.LabBatches.Add(new LabBatchEntity { SectionId = SelectedStructureDivision.Id, Name = name });
        db.SaveChanges();
        StructureNewBatchName = string.Empty;
        AcademicStructureMessage = $"Added {name} to {SelectedStructureDivision.DisplayName}.";
        LoadStructureBatches();
        RefreshAllLists();
    }

    private void SaveAcademicDivisionName()
    {
        if (SelectedStructureDivision is null) { AcademicStructureMessage = "Select a division to rename."; return; }
        var name = DivisionEditName.Trim();
        if (name.Length == 0) { AcademicStructureMessage = "Division name is required."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var division = db.Sections.FirstOrDefault(x => x.Id == SelectedStructureDivision.Id);
        if (division is null) { AcademicStructureMessage = "Division no longer exists. Reload and try again."; return; }
        if (db.Sections.Any(x => x.SemesterId == division.SemesterId && x.Id != division.Id && x.Name == name))
        { AcademicStructureMessage = "A division with that name already exists in this semester."; return; }
        division.Name = name;
        db.SaveChanges();
        AcademicStructureMessage = "Division renamed.";
        LoadStructureDivisions();
        SelectedStructureDivision = StructureDivisions.FirstOrDefault(x => x.Id == division.Id);
        RefreshAllLists();
    }

    private void SaveAcademicBatchName()
    {
        if (SelectedStructureBatch is null) { AcademicStructureMessage = "Select a batch to rename."; return; }
        var name = BatchEditName.Trim();
        if (name.Length == 0) { AcademicStructureMessage = "Batch name is required."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var batch = db.LabBatches.FirstOrDefault(x => x.Id == SelectedStructureBatch.Id);
        if (batch is null) { AcademicStructureMessage = "Batch no longer exists. Reload and try again."; return; }
        if (db.LabBatches.Any(x => x.SectionId == batch.SectionId && x.Id != batch.Id && x.Name == name))
        { AcademicStructureMessage = "A batch with that name already exists in this division."; return; }
        batch.Name = name;
        db.SaveChanges();
        AcademicStructureMessage = "Batch renamed.";
        LoadStructureBatches();
        SelectedStructureBatch = StructureBatches.FirstOrDefault(x => x.Id == batch.Id);
        RefreshAllLists();
    }

    public void DeleteSelectedAcademicDivision()
    {
        var selected = SelectedStructureDivisions.Count > 0
            ? SelectedStructureDivisions.Select(x => x.Id).Distinct().ToArray()
            : SelectedStructureDivision is null ? [] : [SelectedStructureDivision.Id];
        if (selected.Length == 0) { AcademicStructureMessage = "Select one or more divisions to delete."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var divisions = db.Sections.Where(x => selected.Contains(x.Id)).ToList();
        if (divisions.Count != selected.Length) { AcademicStructureMessage = "One or more divisions no longer exist. Reload and try again."; return; }
        if (db.CourseOfferings.Any(x => selected.Contains(x.SectionId)) || db.SectionLectureRoomPreferences.Any(x => selected.Contains(x.SectionId)))
        { AcademicStructureMessage = "One or more selected divisions are referenced by timetable setup. Remove those references before deleting."; return; }
        using var transaction = db.Database.BeginTransaction();
        var childBatches = db.LabBatches.Where(x => selected.Contains(x.SectionId)).ToList();
        db.LabBatches.RemoveRange(childBatches);
        db.Sections.RemoveRange(divisions);
        db.SaveChanges();
        transaction.Commit();
        SelectedStructureDivisions.Clear();
        AcademicStructureMessage = $"Deleted {divisions.Count} division(s) and {childBatches.Count} batch(es).";
        LoadStructureDivisions();
        RefreshAllLists();
    }

    public void DeleteSelectedAcademicBatch()
    {
        var selected = SelectedStructureBatches.Count > 0
            ? SelectedStructureBatches.Select(x => x.Id).Distinct().ToArray()
            : SelectedStructureBatch is null ? [] : [SelectedStructureBatch.Id];
        if (selected.Length == 0) { AcademicStructureMessage = "Select one or more batches to delete."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var batches = db.LabBatches.Where(x => selected.Contains(x.Id)).ToList();
        if (batches.Count != selected.Length) { AcademicStructureMessage = "One or more batches no longer exist. Reload and try again."; return; }
        if (SelectedStructureDivision is null || batches.Any(x => x.SectionId != SelectedStructureDivision.Id))
        { AcademicStructureMessage = "Selected batches must belong to the current division."; return; }
        db.LabBatches.RemoveRange(batches);
        db.SaveChanges();
        SelectedStructureBatches.Clear();
        AcademicStructureMessage = $"Deleted {batches.Count} batch(es).";
        LoadStructureBatches();
        RefreshAllLists();
    }

    private void CancelAcademicStructureEntry()
    {
        StructureNewDivisionName = string.Empty;
        StructureNewBatchName = string.Empty;
        AcademicStructureMessage = string.Empty;
    }

    private bool HasCompleteStructureSelection()
    {
        if (SelectedStructureYear is null || SelectedStructureDepartment is null || SelectedStructureBranch is null || SelectedSectionSemester is null)
        {
            AcademicStructureMessage = "Select an academic year, department, branch, and semester first.";
            return false;
        }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var matchesHierarchy = db.Semesters.Include(x => x.Branch).Any(x => x.Id == SelectedSectionSemester.Id &&
            x.AcademicYearId == SelectedStructureYear.Id && x.BranchId == SelectedStructureBranch.Id &&
            x.Branch.DepartmentId == SelectedStructureDepartment.Id);
        if (!matchesHierarchy) AcademicStructureMessage = "The selected semester does not match the chosen academic year, department, and branch.";
        return matchesHierarchy;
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

        SetAcademicYearActive(SelectedAcademicYear, !SelectedAcademicYear.IsActive);
    }

    public void SetAcademicYearActive(AcademicYearEntity yearRow, bool isActive)
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var year = db.AcademicYears.FirstOrDefault(x => x.Id == yearRow.Id);
            if (year == null)
            {
                AcademicYearMessage = "This academic year is no longer available.";
                return;
            }
            year.IsActive = isActive;
            SetSemesterDescendantsActive(db, db.Semesters.Where(x => x.AcademicYearId == year.Id).ToList(), isActive);
            db.SaveChanges();
            RefreshAllLists();
            yearRow.IsActive = isActive;
            if (SelectedAcademicYear?.Id == year.Id) SelectedAcademicYear.IsActive = isActive;
            AcademicYearMessage = isActive
                ? "Activated with all semesters, divisions, and batches."
                : "Deactivated with all semesters, divisions, and batches.";
        }
        catch (Exception exception)
        {
            AcademicYearMessage = $"Could not update academic year status: {exception.GetBaseException().Message}";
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

        SetBranchActive(SelectedProgram, !SelectedProgram.IsActive);
    }

    private void SetBranchActive(BranchEntity branchRow, bool isActive)
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var branch = db.Branches.FirstOrDefault(x => x.Id == branchRow.Id);
            if (branch == null)
            {
                ProgramMessage = "This branch is no longer available.";
                return;
            }
            branch.IsActive = isActive;
            SetSemesterDescendantsActive(db, db.Semesters.Where(x => x.BranchId == branch.Id).ToList(), isActive);
            db.SaveChanges();
            RefreshAllLists();
            branchRow.IsActive = isActive;
            if (SelectedProgram?.Id == branch.Id) SelectedProgram.IsActive = isActive;
            ProgramMessage = isActive
                ? "Activated with all semesters, divisions, and batches."
                : "Deactivated with all semesters, divisions, and batches.";
        }
        catch (Exception exception)
        {
            ProgramMessage = $"Could not update branch status: {exception.GetBaseException().Message}";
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

        if (SelectedSemesterDepartment == null || SelectedSemesterBranch == null || SelectedSemesterYear == null)
        {
            SemesterMessage = "Select a department, branch, and academic year for the semester.";
            return;
        }

        if (SemesterStartDate is null || SemesterEndDate is null)
        {
            SemesterMessage = "Term start and end dates are required.";
            return;
        }

        if (SemesterStartDate.Value.Date > SemesterEndDate.Value.Date)
        {
            SemesterMessage = "Term end date must be on or after the start date.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (SelectedSemester is not null)
        {
            var semester = db.Semesters.FirstOrDefault(x => x.Id == SelectedSemester.Id);
            if (semester is null)
            {
                SemesterMessage = "The selected semester is no longer available.";
                ClearSemesterEdit();
                RefreshAllLists();
                return;
            }

            semester.Name = SemesterName.Trim();
            semester.Number = SemesterNumber;
            semester.BranchId = SelectedSemesterBranch.Id;
            semester.AcademicYearId = SelectedSemesterYear.Id;
            semester.TermStartDate = SemesterStartDate.Value.Date;
            semester.TermEndDate = SemesterEndDate.Value.Date;
            db.SaveChanges();
            var updatedId = semester.Id;
            RefreshAllLists();
            SelectedSemester = Semesters.FirstOrDefault(x => x.Id == updatedId);
            SemesterMessage = $"Updated '{SemesterName}'.";
            return;
        }

        var newName = SemesterName.Trim();
        db.Semesters.Add(new SemesterEntity
        {
            Name = newName,
            Number = SemesterNumber,
            BranchId = SelectedSemesterBranch.Id,
            AcademicYearId = SelectedSemesterYear.Id,
            TermStartDate = SemesterStartDate.Value.Date,
            TermEndDate = SemesterEndDate.Value.Date,
            IsActive = true
        });
        db.SaveChanges();
        ClearSemesterEdit();
        RefreshAllLists();
        SemesterMessage = $"Added '{newName}'.";
    }

    public void SelectSemesterForEditing(SemesterEntity? semester)
    {
        SelectedSemester = semester;
    }

    public void ClearSemesterEdit()
    {
        SelectedSemester = null;
        SelectedSemesters.Clear();
        SemesterMessage = "Ready to add a semester.";
    }

    private void ToggleSemesterActive()
    {
        if (SelectedSemester == null)
        {
            SemesterMessage = "Select a semester to toggle.";
            return;
        }

        SetSemesterActive(SelectedSemester, !SelectedSemester.IsActive);
    }

    private void SetSelectedSemestersActive(bool isActive)
    {
        var selected = SelectedSemesters.Select(x => x.Id).Distinct().ToArray();
        if (selected.Length == 0 && SelectedSemester is not null) selected = [SelectedSemester.Id];
        if (selected.Length == 0)
        {
            SemesterMessage = "Select one or more semesters first.";
            return;
        }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var selectedIds = selected.ToHashSet();
        var semesters = db.Semesters.ToList().Where(x => selectedIds.Contains(x.Id)).ToList();
        if (semesters.Count != selected.Length) { SemesterMessage = "One or more selected semesters no longer exist."; return; }
        SetSemesterDescendantsActive(db, semesters, isActive);
        db.SaveChanges();
        RefreshAllLists();
        SemesterMessage = isActive
            ? $"Activated {semesters.Count} semester(s) and their divisions and batches."
            : $"Deactivated {semesters.Count} semester(s) and their divisions and batches.";
    }

    public void SetSemesterActive(SemesterEntity semesterRow, bool isActive)
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var semester = db.Semesters.FirstOrDefault(x => x.Id == semesterRow.Id);
            if (semester == null)
            {
                SemesterMessage = "This semester is no longer available.";
                return;
            }
            SetSemesterDescendantsActive(db, [semester], isActive);
            db.SaveChanges();
            semesterRow.IsActive = isActive;
            if (SelectedSemester?.Id == semester.Id) SelectedSemester.IsActive = isActive;
            foreach (var selected in SelectedSemesters.Where(x => x.Id == semester.Id)) selected.IsActive = isActive;
            var sections = Sections.Where(x => x.SemesterId == semester.Id).ToArray();
            var sectionIds = sections.Select(x => x.Id).ToHashSet();
            foreach (var section in sections.Concat(StructureDivisions.Where(x => sectionIds.Contains(x.Id)))) section.IsActive = isActive;
            foreach (var batch in LabBatches.Concat(StructureBatches).Where(x => sectionIds.Contains(x.SectionId))) batch.IsActive = isActive;
            SemesterMessage = isActive
                ? $"Activated {semester.Name} with its divisions and batches."
                : $"Deactivated {semester.Name} and its divisions and batches.";
        }
        catch (Exception exception)
        {
            SemesterMessage = $"Could not update semester status: {exception.GetBaseException().Message}";
        }
    }

    private static void SetSemesterDescendantsActive(AppDbContext db, List<SemesterEntity> semesters, bool isActive)
    {
        foreach (var semester in semesters) semester.IsActive = isActive;
        if (semesters.Count == 0) return;

        var semesterIds = semesters.Select(x => x.Id).ToHashSet();
        var sections = db.Sections.ToList().Where(x => semesterIds.Contains(x.SemesterId)).ToList();
        foreach (var section in sections) section.IsActive = isActive;

        var sectionIds = sections.Select(x => x.Id).ToHashSet();
        if (sectionIds.Count == 0) return;
        foreach (var batch in db.LabBatches.ToList().Where(x => sectionIds.Contains(x.SectionId)))
            batch.IsActive = isActive;
    }

    private void DeleteSelectedSemesters()
    {
        var selected = SelectedSemesters.Select(x => x.Id).Distinct().ToArray();
        if (selected.Length == 0 && SelectedSemester is not null) selected = [SelectedSemester.Id];
        if (selected.Length == 0) { SemesterMessage = "Select one or more semesters to delete."; return; }
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var selectedIds = selected.ToHashSet();
            var semesters = db.Semesters.ToList().Where(x => selectedIds.Contains(x.Id)).ToList();
            if (semesters.Count != selected.Length)
            {
                SemesterMessage = "One or more selected semesters no longer exist.";
                return;
            }

            var sections = db.Sections.ToList().Where(x => selectedIds.Contains(x.SemesterId)).ToList();
            var sectionIds = sections.Select(x => x.Id).ToHashSet();
            var batches = db.LabBatches.ToList().Where(x => sectionIds.Contains(x.SectionId)).ToList();
            var roomPreferences = db.SectionLectureRoomPreferences.ToList()
                .Where(x => selectedIds.Contains(x.SemesterId) || sectionIds.Contains(x.SectionId)).ToList();
            var curriculumSubjects = db.ProgramSemesterSubjects.ToList()
                .Where(x => selectedIds.Contains(x.SemesterId)).ToList();
            var offerings = db.CourseOfferings.ToList().Where(x => sectionIds.Contains(x.SectionId)).ToList();
            var offeringIds = offerings.Select(x => x.Id).ToHashSet();
            var timetableEntries = db.TimetableEntries.ToList()
                .Where(x => offeringIds.Contains(x.CourseOfferingId)).ToList();
            var timeSlotRules = db.TimeSlotRules.ToList()
                .Where(x => x.SemesterId is Guid semesterId && selectedIds.Contains(semesterId)
                    || x.SectionId is Guid sectionId && sectionIds.Contains(sectionId)).ToList();

            using var transaction = db.Database.BeginTransaction();
            foreach (var rule in timeSlotRules)
            {
                if (rule.SemesterId is Guid semesterId && selectedIds.Contains(semesterId)) rule.SemesterId = null;
                if (rule.SectionId is Guid sectionId && sectionIds.Contains(sectionId)) rule.SectionId = null;
            }
            db.SaveChanges();

            db.TimetableEntries.RemoveRange(timetableEntries);
            db.SectionLectureRoomPreferences.RemoveRange(roomPreferences);
            db.ProgramSemesterSubjects.RemoveRange(curriculumSubjects);
            db.SaveChanges();

            db.CourseOfferings.RemoveRange(offerings);
            db.LabBatches.RemoveRange(batches);
            db.SaveChanges();

            db.Sections.RemoveRange(sections);
            db.Semesters.RemoveRange(semesters);
            db.SaveChanges();
            transaction.Commit();

            SelectedSemesters.Clear();
            RefreshAllLists();
            SemesterMessage = $"Deleted {semesters.Count} semester(s), {sections.Count} division(s), {batches.Count} batch(es), and their curriculum and timetable records.";
        }
        catch (Exception exception)
        {
            SemesterMessage = $"Could not delete selected semesters: {exception.GetBaseException().Message}";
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
            IsActive = true
        });
        db.SaveChanges();
        SectionMessage = $"Added '{SectionName}'.";
        SectionName = string.Empty;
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

        SetSectionActive(SelectedSection, !SelectedSection.IsActive);
    }

    private void SetSectionActive(SectionEntity sectionRow, bool isActive)
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var section = db.Sections.FirstOrDefault(x => x.Id == sectionRow.Id);
            if (section == null)
            {
                SectionMessage = "This division is no longer available.";
                return;
            }
            section.IsActive = isActive;
            foreach (var batch in db.LabBatches.Where(x => x.SectionId == section.Id)) batch.IsActive = isActive;
            db.SaveChanges();
            RefreshAllLists();
            sectionRow.IsActive = isActive;
            if (SelectedSection?.Id == section.Id) SelectedSection.IsActive = isActive;
            SectionMessage = isActive ? "Activated with all its batches." : "Deactivated with all its batches.";
        }
        catch (Exception exception)
        {
            SectionMessage = $"Could not update division status: {exception.GetBaseException().Message}";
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
            SectionId = SelectedLabBatchSection.Id,
            IsActive = true
        });
        db.SaveChanges();
        LabBatchMessage = $"Added '{LabBatchName}'.";
        LabBatchName = string.Empty;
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
    private void Notify(string propertyName) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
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

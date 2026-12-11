using Microsoft.EntityFrameworkCore;
using TimetableGenerator.App;
using TimetableGenerator.Data;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class AcademicStructureViewModelTests : IAsyncLifetime, IDisposable
{
    private string _testDbPath = null!;
    private AcademicStructureViewModel _viewModel = null!;

    public async Task InitializeAsync()
    {
        // Create a unique test database file
        _testDbPath = Path.Combine(Path.GetTempPath(), $"test_{Guid.NewGuid():N}.db");
        
        // Initialize the database with schema
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={_testDbPath};")
            .Options;

        using (var context = new AppDbContext(options))
        {
            await context.Database.EnsureCreatedAsync();
        }

        // Create the ViewModel with the test database path
        _viewModel = new AcademicStructureViewModel(_testDbPath);
        
        await Task.CompletedTask;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        // Clean up the test database file
        if (!string.IsNullOrEmpty(_testDbPath) && File.Exists(_testDbPath))
        {
            try
            {
                File.Delete(_testDbPath);
            }
            catch
            {
                // Ignore cleanup errors
            }
        }

        await Task.CompletedTask;
    }

    void IDisposable.Dispose()
    {
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void AddAcademicYearRequiresName()
    {
        // Arrange
        _viewModel.AcademicYearName = string.Empty;

        // Act
        _viewModel.AddAcademicYearCommand.Execute(null);

        // Assert
        Assert.Equal("Academic year name is required.", _viewModel.AcademicYearMessage);
    }

    [Fact]
    public void AddAcademicYearPreventsDuplicates()
    {
        // Arrange
        _viewModel.AcademicYearName = "2024-25";
        _viewModel.AddAcademicYearCommand.Execute(null);
        Assert.Contains("Added", _viewModel.AcademicYearMessage);

        // Try to add the same year again
        _viewModel.AcademicYearName = "2024-25";

        // Act
        _viewModel.AddAcademicYearCommand.Execute(null);

        // Assert
        Assert.Contains("already exists", _viewModel.AcademicYearMessage);
    }

    [Fact]
    public void AddAcademicYearSucceeds()
    {
        // Arrange
        _viewModel.AcademicYearName = "2025-26";

        // Act
        _viewModel.AddAcademicYearCommand.Execute(null);

        // Assert
        Assert.Contains("Added", _viewModel.AcademicYearMessage);
        Assert.Single(_viewModel.AcademicYears);
        Assert.Equal("2025-26", _viewModel.AcademicYears.First().Name);
    }

    [Fact]
    public void AddDepartmentRequiresCodeAndName()
    {
        // Arrange
        _viewModel.DepartmentName = "Computer Science";
        _viewModel.DepartmentCode = string.Empty;

        // Act
        _viewModel.AddDepartmentCommand.Execute(null);

        // Assert
        Assert.Equal("Department name and code are required.", _viewModel.DepartmentMessage);
    }

    [Fact]
    public void AddDepartmentPreventsDuplicateCodes()
    {
        // Arrange
        _viewModel.DepartmentName = "Computer Science";
        _viewModel.DepartmentCode = "CSE";
        _viewModel.AddDepartmentCommand.Execute(null);
        Assert.Contains("Added", _viewModel.DepartmentMessage);

        // Try to add another department with the same code
        _viewModel.DepartmentName = "Engineering";
        _viewModel.DepartmentCode = "CSE";

        // Act
        _viewModel.AddDepartmentCommand.Execute(null);

        // Assert
        Assert.Contains("already exists", _viewModel.DepartmentMessage);
    }

    [Fact]
    public void AddDepartmentSucceeds()
    {
        // Arrange
        _viewModel.DepartmentName = "Computer Science";
        _viewModel.DepartmentCode = "CSE";

        // Act
        _viewModel.AddDepartmentCommand.Execute(null);

        // Assert
        Assert.Contains("Added", _viewModel.DepartmentMessage);
        Assert.Single(_viewModel.Departments);
        Assert.Equal("CSE", _viewModel.Departments.First().Code);
    }

    [Fact]
    public void AddProgramRequiresCodeAndName()
    {
        _viewModel.ProgramName = "Computer Engineering";
        _viewModel.ProgramCode = string.Empty;

        _viewModel.AddProgramCommand.Execute(null);

        Assert.Equal("Branch name and code are required.", _viewModel.ProgramMessage);
    }

    [Fact]
    public void AddProgramSucceedsWithDepartment()
    {
        var department = CreateDepartmentForBranch();
        _viewModel.SelectedBranchDepartment = department;
        _viewModel.ProgramName = "Computer Engineering";
        _viewModel.ProgramCode = "CE";

        _viewModel.AddProgramCommand.Execute(null);

        Assert.Contains("Added", _viewModel.ProgramMessage);
        Assert.Single(_viewModel.Programs);
        Assert.Equal(department.Id, _viewModel.Programs.Single().DepartmentId);
    }

    [Fact]
    public void AddSemesterValidatesSemesterNumber()
    {
        // Arrange
        _viewModel.SemesterName = "Sem-5";
        _viewModel.SemesterNumber = 10; // Invalid: should be 1-8

        // Act
        _viewModel.AddSemesterCommand.Execute(null);

        // Assert
        Assert.Equal("Semester number must be between 1 and 8.", _viewModel.SemesterMessage);
    }

    [Fact]
    public void AddSectionSucceeds()
    {
        // Arrange: Create the hierarchy using ViewModel commands
        _viewModel.AcademicYearName = "2025-26";
        _viewModel.AddAcademicYearCommand.Execute(null);

        var department = CreateDepartmentForBranch();
        _viewModel.SelectedBranchDepartment = department;
        _viewModel.ProgramName = "Computer Engineering";
        _viewModel.ProgramCode = "CE";
        _viewModel.AddProgramCommand.Execute(null);

        _viewModel.SelectedSemesterDepartment = department;
        _viewModel.SelectedSemesterYear = _viewModel.SemesterYearList.FirstOrDefault();
        _viewModel.SelectedSemesterBranch = _viewModel.SemesterBranchList.FirstOrDefault();
        _viewModel.SemesterName = "Sem-5";
        _viewModel.SemesterNumber = 5;
        _viewModel.SemesterStartDate = new DateTimeOffset(2025, 7, 1, 0, 0, 0, TimeSpan.Zero);
        _viewModel.SemesterEndDate = new DateTimeOffset(2025, 12, 31, 0, 0, 0, TimeSpan.Zero);
        _viewModel.AddSemesterCommand.Execute(null);
        Assert.Contains("Added", _viewModel.SemesterMessage);

        // Now add section
        _viewModel.SelectedStructureYear = _viewModel.AcademicYears.Single();
        _viewModel.SelectedSectionDepartment = department;
        _viewModel.SelectedSectionBranch = _viewModel.SectionBranchList.FirstOrDefault();
        _viewModel.SelectedSectionSemester = _viewModel.SectionSemesterList.FirstOrDefault();
        _viewModel.SectionName = "CSE-A";

        // Act
        _viewModel.AddSectionCommand.Execute(null);

        // Assert
        Assert.Contains("Added", _viewModel.SectionMessage);
        Assert.True(_viewModel.Sections.Count > 0);
    }

    [Fact]
    public void AddLabBatchCreatesChildOfClassSectionAndPreventsDuplicates()
    {
        _viewModel.AcademicYearName = "2025-26";
        _viewModel.AddAcademicYearCommand.Execute(null);
        var department = CreateDepartmentForBranch();
        _viewModel.SelectedBranchDepartment = department;
        _viewModel.ProgramName = "Computer Engineering";
        _viewModel.ProgramCode = "CE";
        _viewModel.AddProgramCommand.Execute(null);
        _viewModel.SelectedSemesterDepartment = department;
        _viewModel.SelectedSemesterYear = _viewModel.SemesterYearList.First();
        _viewModel.SelectedSemesterBranch = _viewModel.SemesterBranchList.First();
        _viewModel.SemesterName = "Semester 5";
        _viewModel.SemesterNumber = 5;
        _viewModel.SemesterStartDate = new DateTimeOffset(2025, 7, 1, 0, 0, 0, TimeSpan.Zero);
        _viewModel.SemesterEndDate = new DateTimeOffset(2025, 12, 31, 0, 0, 0, TimeSpan.Zero);
        _viewModel.AddSemesterCommand.Execute(null);
        Assert.Contains("Added", _viewModel.SemesterMessage);
        _viewModel.SelectedStructureYear = _viewModel.AcademicYears.Single();
        _viewModel.SelectedSectionDepartment = department;
        _viewModel.SelectedSectionBranch = _viewModel.SectionBranchList.First();
        _viewModel.SelectedSectionSemester = _viewModel.SectionSemesterList.First();
        _viewModel.SectionName = "CE-A";
        _viewModel.AddSectionCommand.Execute(null);

        _viewModel.SelectedLabBatchDepartment = department;
        _viewModel.SelectedLabBatchBranch = _viewModel.LabBatchBranchList.First();
        _viewModel.SelectedLabBatchSemester = _viewModel.LabBatchSemesterList.First();
        _viewModel.SelectedLabBatchSection = _viewModel.LabBatchSectionList.First();
        _viewModel.LabBatchName = "A1";
        _viewModel.AddLabBatchCommand.Execute(null);

        Assert.Contains("Added", _viewModel.LabBatchMessage);
        var batch = Assert.Single(_viewModel.LabBatches);
        Assert.Equal("CE-A", batch.Section.Name);

        _viewModel.SelectedLabBatchDepartment = department;
        _viewModel.SelectedLabBatchBranch = _viewModel.LabBatchBranchList.First();
        _viewModel.SelectedLabBatchSemester = _viewModel.LabBatchSemesterList.First();
        _viewModel.SelectedLabBatchSection = _viewModel.LabBatchSectionList.First();
        _viewModel.LabBatchName = "A1";
        _viewModel.AddLabBatchCommand.Execute(null);
        Assert.Contains("already exists", _viewModel.LabBatchMessage);
    }

    [Fact]
    public void DeleteProgramPreventedIfHasSemesters()
    {
        _viewModel.AcademicYearName = "2025-26";
        _viewModel.AddAcademicYearCommand.Execute(null);
        var department = CreateDepartmentForBranch();
        _viewModel.SelectedBranchDepartment = department;
        _viewModel.ProgramName = "Computer Engineering";
        _viewModel.ProgramCode = "CE";
        _viewModel.AddProgramCommand.Execute(null);
        _viewModel.SelectedSemesterDepartment = department;
        _viewModel.SelectedSemesterYear = _viewModel.SemesterYearList.First();
        _viewModel.SelectedSemesterBranch = _viewModel.SemesterBranchList.First();
        _viewModel.SemesterName = "Semester 5";
        _viewModel.SemesterNumber = 5;
        _viewModel.SemesterStartDate = new DateTimeOffset(2025, 7, 1, 0, 0, 0, TimeSpan.Zero);
        _viewModel.SemesterEndDate = new DateTimeOffset(2025, 12, 31, 0, 0, 0, TimeSpan.Zero);
        _viewModel.AddSemesterCommand.Execute(null);
        Assert.Contains("Added", _viewModel.SemesterMessage);
        _viewModel.SelectedProgram = _viewModel.Programs.FirstOrDefault();
        _viewModel.DeleteProgramCommand.Execute(null);
        Assert.Contains("Cannot delete a branch with semesters", _viewModel.ProgramMessage);
    }

    [Fact]
    public void ToggleAcademicYearActiveWorks()
    {
        // Arrange: Create an academic year
        _viewModel.AcademicYearName = "2025-26";
        _viewModel.AddAcademicYearCommand.Execute(null);
        Assert.Contains("Added", _viewModel.AcademicYearMessage);

        _viewModel.SelectedAcademicYear = _viewModel.AcademicYears.FirstOrDefault();

        // Act
        _viewModel.ToggleAcademicYearActiveCommand.Execute(null);

        // Assert
        Assert.Contains("Activated", _viewModel.AcademicYearMessage);
        Assert.True(_viewModel.AcademicYears.First().IsActive);
    }

    private DepartmentEntity CreateDepartmentForBranch()
    {
        _viewModel.DepartmentName = "Computer Science";
        _viewModel.DepartmentCode = "CSE";
        _viewModel.AddDepartmentCommand.Execute(null);
        return Assert.Single(_viewModel.Departments);
    }

    [Fact]
    public void AutomaticAcademicStructureCreatesRequestedHierarchyAndRejectsDuplicates()
    {
        var department = CreateDepartmentForBranch();
        var semester = CreateSemesterForStructure(department);
        _viewModel.DivisionCountText = "3";
        _viewModel.BatchesPerDivisionText = "2";

        _viewModel.GenerateAcademicStructureCommand.Execute(null);

        Assert.Contains("Created 3 divisions and 6 batches", _viewModel.AcademicStructureMessage);
        Assert.Collection(_viewModel.StructureDivisions,
            x => Assert.Equal("A", x.Name),
            x => Assert.Equal("B", x.Name),
            x => Assert.Equal("C", x.Name));
        _viewModel.SelectedStructureDivision = _viewModel.StructureDivisions[0];
        Assert.Collection(_viewModel.StructureBatches,
            x => Assert.Equal("A1", x.Name),
            x => Assert.Equal("A2", x.Name));
        _viewModel.GenerateAcademicStructureCommand.Execute(null);
        Assert.Contains("already has divisions", _viewModel.AcademicStructureMessage);
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_testDbPath};").Options);
        Assert.Equal(3, db.Sections.Count(x => x.SemesterId == semester.Id));
        Assert.Equal(6, db.LabBatches.Count());
    }

    [Fact]
    public void ManualStructureSupportsDifferentBatchCountsRenameAndSafeDelete()
    {
        var department = CreateDepartmentForBranch();
        CreateSemesterForStructure(department);
        _viewModel.StructureNewDivisionName = "North";
        _viewModel.AddAcademicDivisionCommand.Execute(null);
        var division = Assert.Single(_viewModel.StructureDivisions);
        _viewModel.StructureNewBatchName = "N1";
        _viewModel.AddAcademicBatchCommand.Execute(null);
        _viewModel.StructureNewBatchName = "N2";
        _viewModel.AddAcademicBatchCommand.Execute(null);
        Assert.Equal(2, _viewModel.StructureBatches.Count);
        _viewModel.SelectedStructureDivision = division;
        _viewModel.DivisionEditName = "North Wing";
        _viewModel.SaveAcademicDivisionNameCommand.Execute(null);
        Assert.Equal("North Wing", Assert.Single(_viewModel.StructureDivisions).Name);
        _viewModel.SelectedStructureBatch = _viewModel.StructureBatches[0];
        _viewModel.BatchEditName = "N-A";
        _viewModel.SaveAcademicBatchNameCommand.Execute(null);
        Assert.Contains(_viewModel.StructureBatches, x => x.Name == "N-A");
        _viewModel.DeleteSelectedAcademicBatch();
        Assert.Single(_viewModel.StructureBatches);
        _viewModel.DeleteSelectedAcademicDivision();
        Assert.Contains("Deleted 1 division", _viewModel.AcademicStructureMessage);
        Assert.Empty(_viewModel.StructureDivisions);
        Assert.Empty(_viewModel.StructureBatches);
    }

    [Fact]
    public void AutomaticStructureRejectsNonPositiveCounts()
    {
        CreateSemesterForStructure(CreateDepartmentForBranch());
        _viewModel.DivisionCountText = "0";
        _viewModel.BatchesPerDivisionText = "2";
        _viewModel.GenerateAcademicStructureCommand.Execute(null);
        Assert.Contains("positive whole numbers", _viewModel.AcademicStructureMessage);
        Assert.Empty(_viewModel.StructureDivisions);
    }

    [Fact]
    public void SemesterCanBeActivatedAndDeactivatedWithoutLosingStructureSelections()
    {
        var department = CreateDepartmentForBranch();
        var semester = CreateSemesterForStructure(department);
        _viewModel.StructureNewDivisionName = "Division A";
        _viewModel.AddAcademicDivisionCommand.Execute(null);
        _viewModel.SelectedSemester = semester;

        _viewModel.DeactivateSemesterCommand.Execute(null);
        Assert.Contains("deactivated", _viewModel.SemesterMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(semester.Id, _viewModel.SelectedStructureSemester?.Id);
        Assert.Equal(department.Id, _viewModel.SelectedStructureDepartment?.Id);
        Assert.Equal(semester.Id, _viewModel.SelectedSemester?.Id);
        Assert.Single(_viewModel.StructureDivisions);

        _viewModel.ActivateSemesterCommand.Execute(null);
        Assert.Contains("activated", _viewModel.SemesterMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(semester.Id, _viewModel.SelectedStructureSemester?.Id);
        Assert.Single(_viewModel.StructureDivisions);
        Assert.True(_viewModel.SelectedSemester?.IsActive);
    }

    [Fact]
    public void MultiSelectDivisionDeleteAlsoDeletesTheirBatches()
    {
        var department = CreateDepartmentForBranch();
        CreateSemesterForStructure(department);
        _viewModel.StructureNewDivisionName = "A";
        _viewModel.AddAcademicDivisionCommand.Execute(null);
        _viewModel.StructureNewBatchName = "A1";
        _viewModel.AddAcademicBatchCommand.Execute(null);
        _viewModel.StructureNewDivisionName = "B";
        _viewModel.AddAcademicDivisionCommand.Execute(null);

        _viewModel.SetSelectedStructureDivisions(_viewModel.StructureDivisions.ToArray());
        _viewModel.DeleteSelectedAcademicDivision();

        Assert.Empty(_viewModel.StructureDivisions);
        Assert.Empty(_viewModel.StructureBatches);
        Assert.Contains("Deleted 2 division", _viewModel.AcademicStructureMessage);
    }

    [Fact]
    public void SemesterActivationAppliesToMultipleSelectedRows()
    {
        var department = CreateDepartmentForBranch();
        var first = CreateSemesterForStructure(department);
        SemesterEntity second;
        using (var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_testDbPath};").Options))
        {
            second = new SemesterEntity
            {
                Name = "Semester 2", Number = 2, BranchId = first.BranchId,
                AcademicYearId = first.AcademicYearId, IsActive = true
            };
            db.Semesters.Add(second);
            db.SaveChanges();
        }
        _viewModel = new AcademicStructureViewModel(_testDbPath);
        _viewModel.SetSelectedSemesters(_viewModel.Semesters.Where(x => x.Id == first.Id || x.Id == second.Id));

        _viewModel.DeactivateSemesterCommand.Execute(null);

        Assert.All(_viewModel.Semesters.Where(x => x.Id == first.Id || x.Id == second.Id), x => Assert.False(x.IsActive));
        Assert.Contains("Deactivated 2", _viewModel.SemesterMessage);
    }

    private SemesterEntity CreateSemesterForStructure(DepartmentEntity department)
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_testDbPath};").Options);
        var year = new AcademicYearEntity { Name = "2025-26", IsActive = true };
        var branch = new BranchEntity { Name = "Computer Engineering", Code = "CE", DepartmentId = department.Id };
        var semester = new SemesterEntity { Name = "Semester 1", Number = 1, Branch = branch, AcademicYear = year, BranchId = branch.Id, AcademicYearId = year.Id };
        db.AcademicYears.Add(year);
        db.Branches.Add(branch);
        db.Semesters.Add(semester);
        db.SaveChanges();
        _viewModel.SelectedStructureYear = year;
        _viewModel.SelectedStructureDepartment = department;
        _viewModel.SelectedStructureBranch = branch;
        _viewModel.SelectedStructureSemester = semester;
        return semester;
    }
}

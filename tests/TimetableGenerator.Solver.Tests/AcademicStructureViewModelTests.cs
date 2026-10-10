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
    public void AddSectionValidatesCapacity()
    {
        // Arrange
        _viewModel.SectionName = "CSE-A";
        _viewModel.SectionCapacity = 0; // Invalid: must be > 0

        // Act
        _viewModel.AddSectionCommand.Execute(null);

        // Assert
        Assert.Equal("Section capacity must be greater than 0.", _viewModel.SectionMessage);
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
        _viewModel.AddSemesterCommand.Execute(null);

        // Now add section
        _viewModel.SelectedSectionDepartment = department;
        _viewModel.SelectedSectionBranch = _viewModel.SectionBranchList.FirstOrDefault();
        _viewModel.SelectedSectionSemester = _viewModel.SectionSemesterList.FirstOrDefault();
        _viewModel.SectionName = "CSE-A";
        _viewModel.SectionCapacity = 30;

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
        _viewModel.AddSemesterCommand.Execute(null);
        _viewModel.SelectedSectionDepartment = department;
        _viewModel.SelectedSectionBranch = _viewModel.SectionBranchList.First();
        _viewModel.SelectedSectionSemester = _viewModel.SectionSemesterList.First();
        _viewModel.SectionName = "CE-A";
        _viewModel.SectionCapacity = 80;
        _viewModel.AddSectionCommand.Execute(null);

        _viewModel.SelectedLabBatchDepartment = department;
        _viewModel.SelectedLabBatchBranch = _viewModel.LabBatchBranchList.First();
        _viewModel.SelectedLabBatchSemester = _viewModel.LabBatchSemesterList.First();
        _viewModel.SelectedLabBatchSection = _viewModel.LabBatchSectionList.First();
        _viewModel.LabBatchName = "A1";
        _viewModel.LabBatchCapacity = 25;
        _viewModel.AddLabBatchCommand.Execute(null);

        Assert.Contains("Added", _viewModel.LabBatchMessage);
        var batch = Assert.Single(_viewModel.LabBatches);
        Assert.Equal("CE-A", batch.Section.Name);
        Assert.Equal(25, batch.Capacity);

        _viewModel.SelectedLabBatchDepartment = department;
        _viewModel.SelectedLabBatchBranch = _viewModel.LabBatchBranchList.First();
        _viewModel.SelectedLabBatchSemester = _viewModel.LabBatchSemesterList.First();
        _viewModel.SelectedLabBatchSection = _viewModel.LabBatchSectionList.First();
        _viewModel.LabBatchName = "A1";
        _viewModel.LabBatchCapacity = 25;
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
        _viewModel.AddSemesterCommand.Execute(null);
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
        _viewModel.SelectedStructureDepartment = department;
        _viewModel.DivisionCountText = "3";
        _viewModel.BatchesPerDivisionText = "2";

        _viewModel.GenerateAcademicStructureCommand.Execute(null);

        Assert.Contains("Created 3 divisions and 6 batches", _viewModel.AcademicStructureMessage);
        Assert.Collection(_viewModel.AcademicDivisions,
            x => Assert.Equal("Division A", x.Name),
            x => Assert.Equal("Division B", x.Name),
            x => Assert.Equal("Division C", x.Name));
        Assert.Collection(_viewModel.AcademicDivisions[0].Batches,
            x => Assert.Equal("Batch A1", x.Name),
            x => Assert.Equal("Batch A2", x.Name));
        _viewModel.GenerateAcademicStructureCommand.Execute(null);
        Assert.Contains("already has divisions", _viewModel.AcademicStructureMessage);
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_testDbPath};").Options);
        Assert.Equal(3, db.AcademicDivisions.Count());
        Assert.Equal(6, db.AcademicBatches.Count());
    }

    [Fact]
    public void ManualStructureSupportsDifferentBatchCountsRenameAndSafeDelete()
    {
        var department = CreateDepartmentForBranch();
        _viewModel.SelectedStructureDepartment = department;
        _viewModel.NewDivisionName = "North";
        _viewModel.AddAcademicDivisionCommand.Execute(null);
        var division = Assert.Single(_viewModel.AcademicDivisions);
        _viewModel.NewBatchName = "N1";
        _viewModel.AddAcademicBatchCommand.Execute(null);
        _viewModel.NewBatchName = "N2";
        _viewModel.AddAcademicBatchCommand.Execute(null);
        Assert.Equal(2, _viewModel.AcademicBatches.Count);
        _viewModel.SelectedAcademicDivision = division;
        _viewModel.DivisionEditName = "North Wing";
        _viewModel.SaveAcademicDivisionNameCommand.Execute(null);
        Assert.Equal("North Wing", Assert.Single(_viewModel.AcademicDivisions).Name);
        _viewModel.DeleteSelectedAcademicDivision();
        Assert.Contains("Remove this division’s batches", _viewModel.AcademicStructureMessage);
        _viewModel.SelectedAcademicBatch = _viewModel.AcademicBatches[0];
        _viewModel.BatchEditName = "N-A";
        _viewModel.SaveAcademicBatchNameCommand.Execute(null);
        Assert.Contains(_viewModel.AcademicBatches, x => x.Name == "N-A");
        _viewModel.DeleteSelectedAcademicBatch();
        Assert.Single(_viewModel.AcademicBatches);
    }

    [Fact]
    public void AutomaticStructureRejectsNonPositiveCounts()
    {
        _viewModel.SelectedStructureDepartment = CreateDepartmentForBranch();
        _viewModel.DivisionCountText = "0";
        _viewModel.BatchesPerDivisionText = "2";
        _viewModel.GenerateAcademicStructureCommand.Execute(null);
        Assert.Contains("positive whole numbers", _viewModel.AcademicStructureMessage);
        Assert.Empty(_viewModel.AcademicDivisions);
    }
}

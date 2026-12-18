using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.App;
using TimetableGenerator.Core;
using TimetableGenerator.Data;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class RoomsAndMappingsWorkbookTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"rooms-workbook-{Guid.NewGuid():N}");
    private readonly string _path;
    private readonly RoomLabsViewModel _viewModel;

    public RoomsAndMappingsWorkbookTests()
    {
        _path = Path.Combine(_directory, "project.db");
        ProjectDatabase.InitializeAsync(_path).GetAwaiter().GetResult();
        using var db = Open();
        var department = new DepartmentEntity { Code = "CE", Name = "Computer Engineering" };
        var otherDepartment = new DepartmentEntity { Code = "IT", Name = "Information Technology" };
        var branch = new BranchEntity { Code = "CE", Name = "Computer Engineering", Department = department };
        var current = new SemesterEntity { Name = "SEM 3", Number = 3, Branch = branch, AcademicYear = new AcademicYearEntity { Name = "2026-27", IsActive = true } };
        var previous = new SemesterEntity { Name = "SEM 3", Number = 3, Branch = branch, AcademicYear = new AcademicYearEntity { Name = "2025-26" } };
        var division = new SectionEntity { Name = "Division A", Semester = current };
        var oldDivision = new SectionEntity { Name = "Division A", Semester = previous };
        var building = new BuildingEntity { Code = "MAIN", Name = "Main" };
        var classroom = new RoomEntity { Name = "101", Building = building, PreferredDepartment = department };
        var lab = new RoomEntity { Name = "201", Building = building, PreferredDepartment = department, SpaceType = PhysicalSpaceType.Lab,
            IsLab = true, Type = RoomType.ElectronicsLab, AllowCombinedLab = true, IsActive = false };
        var cabin = new RoomEntity { Name = "101", Building = building, SpaceType = PhysicalSpaceType.Cabin, CabinCapacity = 3 };
        db.AddRange(lab, cabin, otherDepartment,
            new FacultyEntity { EmployeeCode = "F1", Name = "One", CabinRoomId = cabin.Id },
            new FacultyEntity { EmployeeCode = "F2", Name = "Two", CabinRoomId = cabin.Id },
            new SectionLectureRoomPreferenceEntity { Department = department, Semester = current, Section = division, Room = classroom },
            new SectionLectureRoomPreferenceEntity { Department = department, Semester = previous, Section = oldDivision, Room = classroom },
            new DepartmentLabZonePreferenceEntity { Department = department, ZonePrefix = "81" },
            new DepartmentLabZonePreferenceEntity { Department = otherDepartment, ZonePrefix = "91" });
        db.SaveChanges();
        _viewModel = new RoomLabsViewModel(_path);
    }

    [Fact]
    public void DownloadAndUploadRoundTripKeepsSpacesTypesMappingsAndCapacity()
    {
        var bytes = _viewModel.CreateRoomsAndMappingsWorkbook();
        using (var workbook = new XLWorkbook(new MemoryStream(bytes)))
        {
            Assert.True(workbook.TryGetWorksheet("Spaces", out var spaces));
            Assert.Equal(4, spaces.RowsUsed().Count());
            Assert.Equal(3, workbook.Worksheet("Classroom mappings").RowsUsed().Count());
            Assert.Equal(3, workbook.Worksheet("Lab zones").RowsUsed().Count());
            Assert.Equal("CE", workbook.Worksheet("Departments").Cell(2, 1).GetString());
            Assert.Contains(workbook.Worksheet("Divisions").RowsUsed(), row => row.Cell(2).GetString() == "2025-26");
        }
        using var input = new MemoryStream(bytes);
        _viewModel.ImportRoomsAndMappings(input);
        using var verify = Open();
        Assert.Equal(3, verify.Rooms.Count());
        Assert.Equal(2, verify.Rooms.Count(x => x.Name == "101"));
        Assert.Equal(RoomType.ElectronicsLab, verify.Rooms.Single(x => x.Name == "201").Type);
        Assert.False(verify.Rooms.Single(x => x.Name == "201").IsActive);
        Assert.Equal(3, verify.Rooms.Single(x => x.SpaceType == PhysicalSpaceType.Cabin).CabinCapacity);
        Assert.Equal(2, verify.SectionLectureRoomPreferences.Count());
        Assert.Equal(2, verify.DepartmentLabZonePreferences.Count());
    }

    [Fact]
    public void SingleUploadAddsSpacesAndMapsNewClassroomAndUpdatesLabPreferences()
    {
        var mapViewModel = new RoomAllocationPreferencesViewModel(_path);
        var events = 0;
        _viewModel.RoomCatalogChanged += (_, _) => events++;
        using var input = Workbook(workbook =>
        {
            Row(workbook, "Spaces", 2, ["301", "Classroom", "CE", "False", "", "True"]);
            Row(workbook, "Spaces", 3, ["8111", "Lab", "IT", "True", "", "True"]);
            Row(workbook, "Spaces", 4, ["201", "Lab", "IT", "", "", ""]);
            Row(workbook, "Classroom mappings", 2, ["CE", "2026-27", "CE", "3", "Division A", "301"]);
            Row(workbook, "Lab zones", 2, ["CE", "08"]);
        });
        _viewModel.ImportRoomsAndMappings(input);
        Assert.Equal(1, events);
        Assert.Contains(_viewModel.Rooms, x => x.Name == "8111" && x.AllowCombinedLab);
        using var db = Open();
        Assert.Equal(5, db.Rooms.Count());
        var updated = db.Rooms.Include(x => x.PreferredDepartment).Single(x => x.Name == "201");
        Assert.Equal("IT", updated.PreferredDepartment!.Code);
        Assert.Equal(RoomType.ElectronicsLab, updated.Type);
        Assert.True(updated.AllowCombinedLab);
        Assert.False(updated.IsActive);
        var mappings = db.SectionLectureRoomPreferences.Include(x => x.Semester).ThenInclude(x => x.AcademicYear).Include(x => x.Room).ToList();
        Assert.Equal("301", mappings.Single(x => x.Semester.AcademicYear.Name == "2026-27").Room.Name);
        Assert.Equal("101", mappings.Single(x => x.Semester.AcademicYear.Name == "2025-26").Room.Name);
        Assert.Equal("08", db.DepartmentLabZonePreferences.Include(x => x.Department).Single(x => x.Department.Code == "CE").ZonePrefix);
        Assert.Equal("91", db.DepartmentLabZonePreferences.Include(x => x.Department).Single(x => x.Department.Code == "IT").ZonePrefix);
        mapViewModel.Refresh();
        Assert.Contains(mapViewModel.LecturePreferences, x => x.Room.Name == "301");
        Assert.Contains(mapViewModel.ClassroomRooms, x => x.Name == "301");
        Assert.Contains(mapViewModel.LabZonePreferences, x => x.ZonePrefix == "08");
    }

    [Theory]
    [InlineData("department")]
    [InlineData("type")]
    [InlineData("numeric type")]
    [InlineData("combined classroom")]
    [InlineData("boolean")]
    [InlineData("cabin capacity")]
    [InlineData("cabin department")]
    [InlineData("capacity on lab")]
    [InlineData("hierarchy")]
    [InlineData("lab as classroom")]
    [InlineData("zone")]
    [InlineData("duplicate space")]
    [InlineData("duplicate mapping")]
    [InlineData("duplicate zone")]
    public void InvalidRowInAnySheetSavesNothing(string problem)
    {
        using var input = Workbook(workbook =>
        {
            Row(workbook, "Spaces", 2, ["301", "Classroom", "CE", "False", "", "True"]);
            Row(workbook, "Spaces", 3, ["8111", "Lab", "CE", "True", "", "True"]);
            Row(workbook, "Classroom mappings", 2, ["CE", "2026-27", "CE", "3", "Division A", "301"]);
            Row(workbook, "Lab zones", 2, ["CE", "08"]);
            switch (problem)
            {
                case "department": workbook.Worksheet("Spaces").Cell(3, 3).Value = "UNKNOWN"; break;
                case "type": workbook.Worksheet("Spaces").Cell(3, 2).Value = "Unknown"; break;
                case "numeric type": workbook.Worksheet("Spaces").Cell(3, 2).Value = "1"; break;
                case "combined classroom": workbook.Worksheet("Spaces").Cell(2, 4).Value = "True"; break;
                case "boolean": workbook.Worksheet("Spaces").Cell(3, 6).Value = "maybe"; break;
                case "cabin capacity": Row(workbook, "Spaces", 4, ["101", "Cabin", "", "False", "1", "True"]); break;
                case "cabin department": Row(workbook, "Spaces", 4, ["102", "Cabin", "CE", "False", "2", "True"]); break;
                case "capacity on lab": workbook.Worksheet("Spaces").Cell(3, 5).Value = "2"; break;
                case "hierarchy": workbook.Worksheet("Classroom mappings").Cell(2, 1).Value = "IT"; break;
                case "lab as classroom": workbook.Worksheet("Classroom mappings").Cell(2, 6).Value = "8111"; break;
                case "zone": workbook.Worksheet("Lab zones").Cell(2, 2).Value = ""; break;
                case "duplicate space": Row(workbook, "Spaces", 4, [" 8111 ", "lab", "CE", "True", "", "True"]); break;
                case "duplicate mapping": Row(workbook, "Classroom mappings", 3, ["ce", "2026-27", "CE", "3", "Division A", "101"]); break;
                case "duplicate zone": Row(workbook, "Lab zones", 3, ["ce", "82"]); break;
            }
        });
        Assert.Throws<InvalidDataException>(() => _viewModel.ImportRoomsAndMappings(input));
        AssertOriginalData();
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("missing sheet")]
    [InlineData("wrong header")]
    [InlineData("extra column")]
    [InlineData("formula")]
    public void InvalidWorkbookStructureIsRejected(string problem)
    {
        using var input = Workbook(workbook =>
        {
            if (problem == "empty") return;
            Row(workbook, "Spaces", 2, ["301", "Classroom", "CE", "False", "", "True"]);
            if (problem == "missing sheet") workbook.Worksheet("Lab zones").Delete();
            if (problem == "wrong header") workbook.Worksheet("Classroom mappings").Cell(1, 1).Value = "Bad";
            if (problem == "extra column") workbook.Worksheet("Spaces").Cell(1, 7).Value = "Extra";
            if (problem == "formula") workbook.Worksheet("Spaces").Cell(2, 6).FormulaA1 = "TRUE()";
        });
        Assert.Throws<InvalidDataException>(() => _viewModel.ImportRoomsAndMappings(input));
        AssertOriginalData();
    }

    [Fact]
    public void EmptySpaceSheetCanUpdateExistingMappingsAndNewCabinGetsDefaults()
    {
        using (var input = Workbook(workbook => Row(workbook, "Classroom mappings", 2, ["CE", "2026-27", "CE", "3", "Division A", "101"])))
            _viewModel.ImportRoomsAndMappings(input);
        using (var input = Workbook(workbook => Row(workbook, "Spaces", 2, ["102", "Cabin", "", "", "", ""])))
            _viewModel.ImportRoomsAndMappings(input);
        using var db = Open();
        var cabin = db.Rooms.Single(x => x.Name == "102");
        Assert.Equal(PhysicalSpaceType.Cabin, cabin.SpaceType);
        Assert.Equal(1, cabin.CabinCapacity);
        Assert.True(cabin.IsActive);
        Assert.False(cabin.AllowCombinedLab);
        Assert.Null(cabin.PreferredDepartmentId);
    }

    [Fact]
    public void DatabaseFailureRollsBackChangesAcrossAllSheets()
    {
        using (var db = Open())
            db.Database.ExecuteSqlRaw("CREATE TRIGGER RejectZone BEFORE UPDATE ON DepartmentLabZonePreference BEGIN SELECT RAISE(ABORT, 'Test write failure'); END;");
        using var input = Workbook(workbook =>
        {
            Row(workbook, "Spaces", 2, ["301", "Classroom", "CE", "False", "", "True"]);
            Row(workbook, "Classroom mappings", 2, ["CE", "2026-27", "CE", "3", "Division A", "301"]);
            Row(workbook, "Lab zones", 2, ["CE", "08"]);
        });
        Assert.Throws<DbUpdateException>(() => _viewModel.ImportRoomsAndMappings(input));
        AssertOriginalData();
    }

    private AppDbContext Open() => new(ProjectDatabase.CreateOptions(_path));

    private MemoryStream Workbook(Action<XLWorkbook> edit)
    {
        using var workbook = new XLWorkbook(new MemoryStream(_viewModel.CreateRoomsAndMappingsWorkbook()));
        foreach (var sheet in workbook.Worksheets.Where(x => x.Name is "Spaces" or "Classroom mappings" or "Lab zones"))
        {
            var last = sheet.LastRowUsed()!.RowNumber();
            if (last > 1) sheet.Range(2, 1, last, sheet.LastColumnUsed()!.ColumnNumber()).Clear(XLClearOptions.Contents);
        }
        edit(workbook);
        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    private static void Row(XLWorkbook workbook, string sheet, int row, string[] values)
    {
        for (var column = 0; column < values.Length; column++) workbook.Worksheet(sheet).Cell(row, column + 1).Value = values[column];
    }

    private void AssertOriginalData()
    {
        using var verify = Open();
        Assert.Equal(3, verify.Rooms.Count());
        Assert.All(verify.SectionLectureRoomPreferences.Include(x => x.Room), x => Assert.Equal("101", x.Room.Name));
        Assert.Equal("81", verify.DepartmentLabZonePreferences.Include(x => x.Department).Single(x => x.Department.Code == "CE").ZonePrefix);
        Assert.Equal(3, verify.Rooms.Single(x => x.SpaceType == PhysicalSpaceType.Cabin).CabinCapacity);
        Assert.Equal(2, verify.Faculty.Count());
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
    }
}

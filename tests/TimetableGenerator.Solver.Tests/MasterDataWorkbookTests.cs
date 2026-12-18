using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.App;
using TimetableGenerator.Data;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class MasterDataWorkbookTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"master-data-{Guid.NewGuid():N}");
    private readonly string _path;

    public MasterDataWorkbookTests()
    {
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "test.db");
        ProjectDatabase.InitializeAsync(_path).GetAwaiter().GetResult();
    }

    [Fact]
    public void SubjectsUploadAddsUpdatesPreservesIdentityAndAllowsEditing()
    {
        Guid existingId;
        using (var db = Open())
        {
            var existing = new SubjectEntity { Code = "CS01", Name = "Old name", IsActive = false };
            db.Subjects.AddRange(existing, new SubjectEntity { Code = "OTHER", Name = "Unlisted" });
            db.SaveChanges();
            existingId = existing.Id;
        }
        using var input = Workbook(MasterDataWorkbook.CreateSubjectTemplate(), "Subjects",
            [" cs01 ", "Data Structures", "", "3", "3", "1", "2"],
            ["CS02", "Computer Networks", "NET", "", "", "", ""]);
        var vm = new SubjectMasterViewModel(_path);
        vm.ImportSubjects(input);
        Assert.Contains("Imported 2", vm.Message);
        var updated = vm.Subjects.Single(x => x.Id == existingId);
        Assert.False(updated.IsActive);
        Assert.Equal("DS", updated.ShortForm);
        Assert.Equal(3, updated.OfficialSemesterNumber);
        Assert.Equal((3, 1, 2), (updated.LectureHoursPerWeek, updated.TutorialHoursPerWeek, updated.LabHoursPerWeek));
        var added = vm.Subjects.Single(x => x.Code == "CS02");
        Assert.Equal("NET", added.ShortForm);
        Assert.Null(added.OfficialSemesterNumber);
        Assert.Equal(0, added.LectureHoursPerWeek);
        vm.SelectedSubject = added;
        vm.Name = "Edited after upload";
        vm.SaveCommand.Execute(null);
        using var verify = Open();
        Assert.Equal("Edited after upload", verify.Subjects.Single(x => x.Id == added.Id).Name);
        Assert.Equal("Unlisted", verify.Subjects.Single(x => x.Code == "OTHER").Name);
    }

    [Theory]
    [InlineData(0, "", "Subject code is required")]
    [InlineData(1, "", "Subject name is required")]
    [InlineData(3, "0", "semester")]
    [InlineData(3, "13", "semester")]
    [InlineData(3, "2.5", "whole number")]
    [InlineData(4, "-1", "whole number")]
    [InlineData(5, "abc", "whole number")]
    [InlineData(6, "2147483648", "whole number")]
    public void InvalidSubjectRowDoesNotSaveEarlierUpdates(int column, string value, string error)
    {
        using (var db = Open())
        {
            db.Subjects.Add(new SubjectEntity { Code = "CS01", Name = "Original" });
            db.SaveChanges();
        }
        string[] invalid = ["CS02", "New subject", "", "3", "1", "0", "0"];
        invalid[column] = value;
        using var input = Workbook(MasterDataWorkbook.CreateSubjectTemplate(), "Subjects",
            ["CS01", "Changed", "", "", "", "", ""], invalid);
        using (var db = Open())
            Assert.Contains(error, Assert.Throws<InvalidDataException>(() => MasterDataWorkbook.ImportSubjects(db, input)).Message);
        using var verify = Open();
        Assert.Equal("Original", Assert.Single(verify.Subjects).Name);
    }

    [Fact]
    public void FacultyUploadPreservesPreferencesAndUnlistedRecordsAndRefreshesDirectory()
    {
        Guid facultyId, subjectId;
        var cabin = AddCabin(capacity: 3);
        using (var db = Open())
        {
            var existing = new FacultyEntity { EmployeeCode = "F01", Name = "Old name", IsActive = false, CabinRoomId = cabin.Id };
            var subject = new SubjectEntity { Code = "CS01", Name = "Programming" };
            db.AddRange(existing, subject, new FacultyEntity { EmployeeCode = "OTHER", Name = "Unlisted" });
            db.SaveChanges();
            facultyId = existing.Id;
            subjectId = subject.Id;
            db.FacultyPreferences.Add(new FacultyPreferenceEntity { FacultyId = facultyId, Preference1SubjectId = subjectId });
            db.SaveChanges();
        }
        var vm = new MainWindowViewModel(_path);
        var template = vm.CreateFacultyDetailsTemplate();
        using (var workbook = new XLWorkbook(new MemoryStream(template)))
        {
            Assert.Equal("Cabin", workbook.Worksheet("Faculty Details").Cell(1, 4).GetString());
            Assert.Equal(cabin.Name, workbook.Worksheet("Cabins").Cell(2, 1).GetString());
            Assert.Equal("Main", workbook.Worksheet("Cabins").Cell(2, 2).GetString());
            Assert.Equal(1, workbook.Worksheet("Cabins").Cell(2, 4).GetValue<int>());
            Assert.DoesNotContain(workbook.Worksheets, x => x.Name == "Faculty Preferences");
        }
        using var input = Workbook(template, "Faculty Details",
            [" f01 ", "Updated faculty", "UF", cabin.Name, "2", "12", "20"],
            ["F02", "New faculty", "", cabin.Name, "", "", ""]);
        vm.ImportFacultyDetails(input);
        Assert.Contains("Imported details for 2", vm.FacultyMessage);
        var updated = vm.FacultyDirectory.Single(x => x.Id == facultyId);
        Assert.Equal("Programming", updated.Preference1);
        Assert.Equal(cabin.Name, updated.DesignatedCabin);
        Assert.False(updated.IsActive);
        var added = vm.Faculty.Single(x => x.EmployeeCode == "F02");
        Assert.Equal((0, 18, 24), (added.MinimumWeeklyHours, added.TargetWeeklyHours, added.MaximumWeeklyHours));
        vm.SelectedFaculty = added;
        vm.FacultyName = "Edited after upload";
        vm.SaveFacultyCommand.Execute(null);
        using var verify = Open();
        Assert.Equal("Edited after upload", verify.Faculty.Single(x => x.Id == added.Id).Name);
        Assert.Equal(subjectId, verify.FacultyPreferences.Single().Preference1SubjectId);
        Assert.Equal("Unlisted", verify.Faculty.Single(x => x.EmployeeCode == "OTHER").Name);
        Assert.Equal((2, 12, 20), (updated.MinimumWeeklyHours, updated.TargetWeeklyHours, updated.MaximumWeeklyHours));
    }

    [Theory]
    [InlineData(0, "", "Faculty ID is required")]
    [InlineData(1, "", "Full name is required")]
    [InlineData(3, "UNKNOWN", "active cabin name")]
    [InlineData(4, "-1", "whole number")]
    [InlineData(4, "19", "minimum <= target")]
    [InlineData(5, "25", "minimum <= target")]
    [InlineData(6, "1.5", "whole number")]
    public void InvalidFacultyRowSavesNothing(int column, string value, string error)
    {
        var cabin = AddCabin(capacity: 2);
        string[] invalid = ["F02", "Invalid", "", cabin.Name, "0", "18", "24"];
        invalid[column] = value;
        using var db = Open();
        using var input = Workbook(MasterDataWorkbook.CreateFacultyTemplate(db), "Faculty Details",
            ["F01", "Valid", "", cabin.Name, "", "", ""], invalid);
        Assert.Contains(error, Assert.Throws<InvalidDataException>(() => MasterDataWorkbook.ImportFaculty(db, input)).Message);
        using var verify = Open();
        Assert.Empty(verify.Faculty);
    }

    [Fact]
    public void BlankFacultyCabinsAllowNewMembersAndPreserveExistingAssignments()
    {
        var cabin = AddCabin();
        using (var db = Open())
        {
            db.Faculty.Add(new FacultyEntity { EmployeeCode = "F01", Name = "Original", CabinRoomId = cabin.Id });
            db.SaveChanges();
        }
        var vm = new MainWindowViewModel(_path);
        using var input = Workbook(vm.CreateFacultyDetailsTemplate(), "Faculty Details",
            ["F01", "Updated", "", "", "", "", ""],
            ["F02", "No cabin", "", "", "", "", ""]);
        vm.ImportFacultyDetails(input);
        Assert.Equal("No cabin", vm.FacultyDirectory.Single(x => x.EmployeeCode == "F02").Name);
        using var verify = Open();
        Assert.Null(verify.Faculty.Single(x => x.EmployeeCode == "F02").CabinRoomId);
        var existing = verify.Faculty.Single(x => x.EmployeeCode == "F01");
        Assert.Equal("Updated", existing.Name);
        Assert.Equal(cabin.Id, existing.CabinRoomId);
    }

    [Theory]
    [InlineData(false, PhysicalSpaceType.Cabin)]
    [InlineData(true, PhysicalSpaceType.Classroom)]
    public void InactiveOrNonCabinRoomsAreRejected(bool active, PhysicalSpaceType type)
    {
        var cabin = AddCabin();
        using var db = Open();
        var room = db.Rooms.Single();
        room.IsActive = active;
        room.SpaceType = type;
        db.SaveChanges();
        using var input = Workbook(MasterDataWorkbook.CreateFacultyTemplate(db), "Faculty Details",
            ["F01", "Faculty", "", cabin.Name, "", "", ""]);
        Assert.Throws<InvalidDataException>(() => MasterDataWorkbook.ImportFaculty(db, input));
        using var verify = Open();
        Assert.Empty(verify.Faculty);
    }

    [Fact]
    public void FacultyCapacityChecksIncludeExistingAssignmentsAndAllowCabinSwaps()
    {
        var one = AddCabin();
        var two = AddCabin();
        using (var db = Open())
        {
            db.Faculty.AddRange(
                new FacultyEntity { EmployeeCode = "F01", Name = "One", CabinRoomId = one.Id },
                new FacultyEntity { EmployeeCode = "F02", Name = "Two", CabinRoomId = two.Id });
            db.SaveChanges();
            using var input = Workbook(MasterDataWorkbook.CreateFacultyTemplate(db), "Faculty Details",
                ["F03", "Three", "", one.Name, "", "", ""]);
            Assert.Contains("capacity", Assert.Throws<InvalidDataException>(() => MasterDataWorkbook.ImportFaculty(db, input)).Message);
        }
        using (var db = Open())
        {
            using var input = Workbook(MasterDataWorkbook.CreateFacultyTemplate(db), "Faculty Details",
                ["F01", "One", "", two.Name, "", "", ""],
                ["F02", "Two", "", one.Name, "", "", ""]);
            Assert.Equal(2, MasterDataWorkbook.ImportFaculty(db, input));
        }
        using var verify = Open();
        Assert.Equal(2, verify.Faculty.Count());
        Assert.Equal(two.Id, verify.Faculty.Single(x => x.EmployeeCode == "F01").CabinRoomId);
        Assert.Equal(one.Id, verify.Faculty.Single(x => x.EmployeeCode == "F02").CabinRoomId);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("header")]
    [InlineData("extra")]
    [InlineData("sheet")]
    [InlineData("duplicate")]
    [InlineData("corrupt")]
    public void InvalidWorkbookStructureIsRejected(string problem)
    {
        using var workbook = new XLWorkbook(new MemoryStream(MasterDataWorkbook.CreateSubjectTemplate()));
        var sheet = workbook.Worksheet("Subjects");
        if (problem == "header") sheet.Cell(1, 1).Value = "Wrong header";
        if (problem == "extra") sheet.Cell(1, 8).Value = "Pref 1";
        if (problem == "sheet") sheet.Name = "Faculty Preferences";
        if (problem == "duplicate")
        {
            sheet.Cell(2, 1).Value = "CS01";
            sheet.Cell(2, 2).Value = "One";
            sheet.Cell(3, 1).Value = " cs01 ";
            sheet.Cell(3, 2).Value = "Two";
        }
        using var input = new MemoryStream();
        if (problem != "corrupt") workbook.SaveAs(input);
        input.Position = 0;
        using var db = Open();
        Assert.ThrowsAny<Exception>(() => MasterDataWorkbook.ImportSubjects(db, input));
        using var verify = Open();
        Assert.Empty(verify.Subjects);
    }

    private AppDbContext Open() => new(ProjectDatabase.CreateOptions(_path));

    private RoomEntity AddCabin(int capacity = 1)
    {
        using var db = Open();
        var cabin = new RoomEntity
        {
            Name = $"811{db.Rooms.Count() + 3}", CabinCapacity = capacity, SpaceType = PhysicalSpaceType.Cabin,
            Building = new BuildingEntity { Code = Guid.NewGuid().ToString(), Name = "Main" }
        };
        db.Rooms.Add(cabin);
        db.SaveChanges();
        return cabin;
    }

    private static MemoryStream Workbook(byte[] template, string sheetName, params string[][] rows)
    {
        using var workbook = new XLWorkbook(new MemoryStream(template));
        var sheet = workbook.Worksheet(sheetName);
        for (var row = 0; row < rows.Length; row++)
            for (var column = 0; column < rows[row].Length; column++)
                sheet.Cell(row + 2, column + 1).Value = rows[row][column];
        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
    }
}

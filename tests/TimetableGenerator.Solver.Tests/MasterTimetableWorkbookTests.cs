using ClosedXML.Excel;
using TimetableGenerator.App;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class MasterTimetableWorkbookTests
{
    [Fact]
    public void ExportUsesReferenceDayTimeDivisionMatrixAndIncludesAssignedFaculty()
    {
        var session = new MasterTimetableSession(
            Guid.NewGuid(), Guid.NewGuid(), "Division A", "CE", 1, "DBMS", "Monday",
            new TimeOnly(9, 0), new TimeOnly(10, 0), "Room 201", Guid.NewGuid(), "Prof. Patel", false, false,
            SubjectName: "Database Systems");
        var labSession = new MasterTimetableSession(
            Guid.NewGuid(), Guid.NewGuid(), "Division A", "CE", 1, "DBMSL", "Monday",
            new TimeOnly(11, 0), new TimeOnly(12, 0), "Lab 1", Guid.NewGuid(), "Nisha Desai Gohil", false, false,
            SubjectName: "Database Systems Lab", SessionType: TimetableGenerator.Core.SessionType.Lab,
            BatchNames: ["A1"], FacultyShortName: "NDG");
        var mondayFirst = new MasterTimetableLine("Monday", "1 · 09:00–10:00", [new MasterTimetableCell("CE1A", [session])]);
        var mondaySecond = new MasterTimetableLine("Monday", "2 · 11:00–12:00", [new MasterTimetableCell("CE1A", [labSession])]);

        using var stream = new MemoryStream(MasterTimetableWorkbook.Generate(["CE1A"], [mondayFirst, mondaySecond],
            [new FacultyLoadRow("F1", "Prof. Patel", 1, 0, 0, 18, 24, true),
             new FacultyLoadRow("F2", "Nisha Desai Gohil", 0, 1, 0, 18, 24, true)]));
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheet("Master");

        Assert.Equal("DAY", sheet.Cell(4, 1).GetString());
        Assert.Equal("TIME", sheet.Cell(4, 2).GetString());
        Assert.Equal("CE1A", sheet.Cell(4, 3).GetString());
        Assert.Equal("MONDAY", sheet.Cell(5, 1).GetString());
        Assert.Contains("09:00–10:00", sheet.Cell(5, 2).GetString());
        Assert.Contains("DBMS", sheet.Cell(5, 3).GetString());
        Assert.Contains("Database Systems", sheet.Cell(5, 3).GetString());
        Assert.Contains("Room 201", sheet.Cell(5, 3).GetString());
        Assert.Contains("Database Systems (DBMS) - P - Room 201", sheet.Cell(5, 3).GetString());
        Assert.Contains("A1 - Database Systems Lab (DBMSL) - NDG - Lab 1", sheet.Cell(6, 3).GetString());
        Assert.DoesNotContain("Nisha Desai Gohil", sheet.Cell(6, 3).GetString());
        var facultyLoad = workbook.Worksheet("Faculty Load");
        Assert.Equal("Prof. Patel", facultyLoad.Cell(2, 2).GetString());
        Assert.Equal("Nisha Desai Gohil", facultyLoad.Cell(3, 2).GetString());
        Assert.Equal(1, facultyLoad.Cell(2, 3).GetValue<int>());
        Assert.Equal(1, facultyLoad.Cell(3, 4).GetValue<int>());
        Assert.Contains(sheet.MergedRanges, x => x.RangeAddress.FirstAddress.RowNumber == 1 && x.RangeAddress.FirstAddress.ColumnNumber == 1 && x.RangeAddress.LastAddress.ColumnNumber == 3);
        Assert.Contains(sheet.MergedRanges, x => x.RangeAddress.FirstAddress.RowNumber == 5 && x.RangeAddress.LastAddress.RowNumber == 6);
        Assert.Equal(XLPageOrientation.Landscape, sheet.PageSetup.PageOrientation);
        foreach (var worksheet in workbook.Worksheets)
        {
            Assert.All(worksheet.CellsUsed(), cell => Assert.Equal(XLFillPatternValues.None, cell.Style.Fill.PatternType));
            Assert.All(worksheet.CellsUsed(), cell => Assert.Equal(XLColor.Black, cell.Style.Font.FontColor));
        }
        Assert.Equal(XLTableTheme.None, facultyLoad.Table("FacultyLoadReport").Theme);
    }
}

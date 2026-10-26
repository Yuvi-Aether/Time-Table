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
        var mondaySecond = new MasterTimetableLine("Monday", "2 · 10:00–11:00", [new MasterTimetableCell("CE1A", [labSession])]);

        using var stream = new MemoryStream(MasterTimetableWorkbook.Generate(["CE1A"], [mondayFirst, mondaySecond]));
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheet("mASTER");

        Assert.Equal("DAY", sheet.Cell(4, 1).GetString());
        Assert.Equal("TIME", sheet.Cell(4, 2).GetString());
        Assert.Equal("CE1A", sheet.Cell(4, 3).GetString());
        Assert.Equal("MONDAY", sheet.Cell(5, 1).GetString());
        Assert.Contains("09:00–10:00", sheet.Cell(5, 2).GetString());
        Assert.Contains("DBMS", sheet.Cell(5, 3).GetString());
        Assert.Contains("Database Systems", sheet.Cell(5, 3).GetString());
        Assert.Contains("Room 201", sheet.Cell(5, 3).GetString());
        Assert.Contains("Faculty: Prof. Patel", sheet.Cell(5, 3).GetString());
        Assert.Contains("A1 - Database Systems Lab (DBMSL) - NDG - Lab 1", sheet.Cell(6, 3).GetString());
        Assert.DoesNotContain("Nisha Desai Gohil", sheet.Cell(6, 3).GetString());
        Assert.Contains("Prof. Patel", string.Join(" ", sheet.CellsUsed().Select(x => x.GetString())));
        Assert.Contains(sheet.MergedRanges, x => x.RangeAddress.FirstAddress.RowNumber == 1 && x.RangeAddress.FirstAddress.ColumnNumber == 1 && x.RangeAddress.LastAddress.ColumnNumber == 3);
        Assert.Contains(sheet.MergedRanges, x => x.RangeAddress.FirstAddress.RowNumber == 5 && x.RangeAddress.LastAddress.RowNumber == 6);
        Assert.Equal(XLPageOrientation.Landscape, sheet.PageSetup.PageOrientation);
    }
}

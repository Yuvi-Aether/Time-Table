using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

/// <summary>Exports current faculty preferences and saved timetable loads as separate sheets.</summary>
public static class FacultyReportWorkbook
{
    public static byte[] Generate(AppDbContext db, IReadOnlyList<FacultyLoadRow> loadRows)
    {
        using var workbook = new XLWorkbook();
        var preferencesSheet = workbook.Worksheets.Add("Faculty Preferences");
        var preferenceHeaders = new[]
        {
            "Faculty ID", "Faculty Name", "Preference 1", "Preference 2", "Preference 3", "Preference 4", "Preference 5"
        };
        WriteHeaders(preferencesSheet, preferenceHeaders);

        var faculty = db.Faculty.AsNoTracking().OrderBy(x => x.EmployeeCode).ToList();
        var preferences = db.FacultyPreferences.AsNoTracking()
            .Include(x => x.Preference1Subject)
            .Include(x => x.Preference2Subject)
            .Include(x => x.Preference3Subject)
            .Include(x => x.Preference4Subject)
            .Include(x => x.Preference5Subject)
            .ToDictionary(x => x.FacultyId);
        for (var index = 0; index < faculty.Count; index++)
        {
            var member = faculty[index];
            preferences.TryGetValue(member.Id, out var preference);
            var row = index + 2;
            preferencesSheet.Cell(row, 1).Value = member.EmployeeCode;
            preferencesSheet.Cell(row, 2).Value = member.Name;
            preferencesSheet.Cell(row, 3).Value = SubjectName(preference?.Preference1Subject);
            preferencesSheet.Cell(row, 4).Value = SubjectName(preference?.Preference2Subject);
            preferencesSheet.Cell(row, 5).Value = SubjectName(preference?.Preference3Subject);
            preferencesSheet.Cell(row, 6).Value = SubjectName(preference?.Preference4Subject);
            preferencesSheet.Cell(row, 7).Value = SubjectName(preference?.Preference5Subject);
        }
        FormatSheet(preferencesSheet, "FacultyPreferenceReport", preferenceHeaders.Length, faculty.Count);

        AddFacultyLoadSheet(workbook, loadRows);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    internal static void AddFacultyLoadSheet(XLWorkbook workbook, IReadOnlyList<FacultyLoadRow> loadRows)
    {
        var loadSheet = workbook.Worksheets.Add("Faculty Load");
        var loadHeaders = new[]
        {
            "Faculty ID", "Faculty Name", "Lecture Hours", "Lab Hours", "Tutorial Hours", "Total Load Hours", "Target Hours", "Maximum Hours", "Status"
        };
        WriteHeaders(loadSheet, loadHeaders);
        for (var index = 0; index < loadRows.Count; index++)
        {
            var load = loadRows[index];
            var row = index + 2;
            loadSheet.Cell(row, 1).Value = load.EmployeeCode;
            loadSheet.Cell(row, 2).Value = load.FacultyName;
            loadSheet.Cell(row, 3).Value = load.LectureHours;
            loadSheet.Cell(row, 4).Value = load.LabHours;
            loadSheet.Cell(row, 5).Value = load.TutorialHours;
            loadSheet.Cell(row, 6).Value = load.TotalHours;
            loadSheet.Cell(row, 7).Value = load.TargetWeeklyHours;
            loadSheet.Cell(row, 8).Value = load.MaximumWeeklyHours;
            loadSheet.Cell(row, 9).Value = load.Status;
        }
        FormatSheet(loadSheet, "FacultyLoadReport", loadHeaders.Length, loadRows.Count);
    }

    private static string SubjectName(SubjectEntity? subject) => subject is { IsActive: true } ? subject.Name : string.Empty;

    private static void WriteHeaders(IXLWorksheet sheet, string[] headers)
    {
        for (var column = 0; column < headers.Length; column++)
            sheet.Cell(1, column + 1).Value = headers[column];
    }

    private static void FormatSheet(IXLWorksheet sheet, string tableName, int columnCount, int dataRowCount)
    {
        var header = sheet.Range(1, 1, 1, columnCount);
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#4472C4");
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Font.Bold = true;
        header.Style.Alignment.WrapText = true;
        sheet.Range(1, 1, Math.Max(1, dataRowCount + 1), columnCount).CreateTable(tableName);
        sheet.SheetView.FreezeRows(1);
        sheet.Columns().AdjustToContents();
    }
}

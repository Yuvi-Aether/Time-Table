using ClosedXML.Excel;

namespace TimetableGenerator.App;

/// <summary>Exports all class, lab-room, and faculty timetables from the latest saved master timetable.</summary>
public static class TimetableViewsWorkbook
{
    public static byte[] Generate(
        IReadOnlyList<TimetableViewSchedule> classSchedules,
        IReadOnlyList<TimetableViewSchedule> labSchedules,
        IReadOnlyList<TimetableViewSchedule> facultySchedules)
    {
        using var workbook = new XLWorkbook();
        var usedSheetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddScheduleSheets(workbook, "Class", classSchedules, usedSheetNames);
        AddScheduleSheets(workbook, "Lab", labSchedules, usedSheetNames);
        AddScheduleSheets(workbook, "Faculty", facultySchedules, usedSheetNames);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void AddScheduleSheets(XLWorkbook workbook, string category,
        IReadOnlyList<TimetableViewSchedule> schedules, HashSet<string> usedSheetNames)
    {
        if (schedules.Count == 0)
        {
            WriteScheduleSheet(workbook, category, new TimetableViewSchedule("No schedules available", []), usedSheetNames);
            return;
        }

        foreach (var schedule in schedules)
            WriteScheduleSheet(workbook, category, schedule, usedSheetNames);
    }

    private static void WriteScheduleSheet(XLWorkbook workbook, string category, TimetableViewSchedule schedule,
        HashSet<string> usedSheetNames)
    {
        var (days, rows) = ToWeekGrid(schedule.Rows);
        var lastColumn = Math.Max(1, days.Count + 1);
        var sheetName = CreateUniqueSheetName(category, schedule.Label, usedSheetNames);
        var sheet = workbook.Worksheets.Add(sheetName);
        sheet.Row(1).Height = 27;
        sheet.Row(2).Height = 21;
        sheet.Row(3).Height = 21;
        sheet.Cell(1, 1).Value = $"{category.ToUpperInvariant()} TIMETABLE";
        sheet.Cell(2, 1).Value = $"Schedule: {schedule.Label}";
        sheet.Cell(3, 1).Value = "Latest saved master timetable";
        if (lastColumn > 1)
        {
            sheet.Range(1, 1, 1, lastColumn).Merge();
            sheet.Range(2, 1, 2, lastColumn).Merge();
            sheet.Range(3, 1, 3, lastColumn).Merge();
        }
        sheet.Range(1, 1, 1, lastColumn).Style.Fill.BackgroundColor = XLColor.FromHtml("#17365D");
        sheet.Range(1, 1, 1, lastColumn).Style.Font.FontColor = XLColor.White;
        sheet.Range(1, 1, 1, lastColumn).Style.Font.Bold = true;
        sheet.Range(1, 1, 1, lastColumn).Style.Font.FontSize = 16;
        sheet.Range(2, 1, 3, lastColumn).Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");
        sheet.Range(2, 1, 3, lastColumn).Style.Font.FontColor = XLColor.FromHtml("#17365D");
        sheet.Range(2, 1, 3, lastColumn).Style.Font.Bold = true;
        sheet.Range(1, 1, 3, lastColumn).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        sheet.Range(1, 1, 3, lastColumn).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        sheet.Cell(4, 1).Value = "TIME";
        for (var dayIndex = 0; dayIndex < days.Count; dayIndex++)
            sheet.Cell(4, dayIndex + 2).Value = days[dayIndex];
        var header = sheet.Range(4, 1, 4, lastColumn);
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#4472C4");
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Font.Bold = true;
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        header.Style.Alignment.WrapText = true;
        header.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        header.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        header.Style.Border.OutsideBorderColor = XLColor.FromHtml("#A6A6A6");
        header.Style.Border.InsideBorderColor = XLColor.FromHtml("#D9E1F2");
        sheet.Row(4).Height = 32;

        var finalRow = WriteScheduleRows(sheet, 5, lastColumn, rows);

        sheet.Column(1).Width = 21;
        for (var column = 2; column <= lastColumn; column++) sheet.Column(column).Width = 30;
        sheet.SheetView.FreezeRows(4);
        sheet.SheetView.FreezeColumns(1);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);
        sheet.PageSetup.PagesWide = 1;
        sheet.PageSetup.SetRowsToRepeatAtTop(1, 4);
        sheet.PageSetup.PrintAreas.Add(1, 1, Math.Max(4, finalRow - 1), lastColumn);
    }

    private static string CreateUniqueSheetName(string category, string label, HashSet<string> usedSheetNames)
    {
        var invalidCharacters = new HashSet<char>([':', '\\', '/', '?', '*', '[', ']']);
        var safeLabel = new string($"{category} - {label}".Select(character =>
            invalidCharacters.Contains(character) || char.IsControl(character) ? '-' : character).ToArray())
            .Trim().Trim('\'');
        if (string.IsNullOrWhiteSpace(safeLabel)) safeLabel = $"{category} timetable";
        var baseName = safeLabel.Length <= 31 ? safeLabel : safeLabel[..31].TrimEnd();
        var candidate = baseName;
        var suffixNumber = 2;
        while (!usedSheetNames.Add(candidate))
        {
            var suffix = $" ({suffixNumber++})";
            candidate = $"{baseName[..Math.Min(baseName.Length, 31 - suffix.Length)].TrimEnd()}{suffix}";
        }
        return candidate;
    }

    private static int WriteScheduleRows(IXLWorksheet sheet, int firstDataRow, int lastColumn,
        List<MasterTimetableLine> rows)
    {
        var cellRowSpans = MasterTimetableLayout.CreateVerticalRowSpans(rows);
        var timeRowSpans = MasterTimetableLayout.CreateTimeRowSpans(rows, cellRowSpans);
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var rowNumber = firstDataRow + rowIndex;
            var timeSpan = timeRowSpans[rowIndex];
            if (timeSpan != 0)
                sheet.Cell(rowNumber, 1).Value = timeSpan > 1
                    ? MasterTimetableLayout.CombineTimeSlots(rows[rowIndex].TimeSlot, rows[rowIndex + timeSpan - 1].TimeSlot)
                    : rows[rowIndex].TimeSlot;
            sheet.Cell(rowNumber, 1).Style.Font.Bold = true;
            sheet.Cell(rowNumber, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#EAF0F8");

            for (var dayIndex = 0; dayIndex < rows[rowIndex].Cells.Count; dayIndex++)
            {
                var span = cellRowSpans[rowIndex, dayIndex];
                if (span == 0) continue;
                var cell = rows[rowIndex].Cells[dayIndex];
                var endRow = rowNumber + span - 1;
                var cellRange = sheet.Range(rowNumber, dayIndex + 2, endRow, dayIndex + 2);
                sheet.Cell(rowNumber, dayIndex + 2).Value = string.Join("\n\n", DistinctSessions(cell).Select(FormatSession));
                cellRange.Style.Fill.BackgroundColor = XLColor.FromHtml(cell.HasConflict ? "#FDE2E2" : "#F4F6F8");
            }

            var bodyRow = sheet.Range(rowNumber, 1, rowNumber, lastColumn);
            bodyRow.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            bodyRow.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            bodyRow.Style.Border.OutsideBorderColor = XLColor.FromHtml("#A6A6A6");
            bodyRow.Style.Border.InsideBorderColor = XLColor.FromHtml("#D9E1F2");
            bodyRow.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            bodyRow.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            bodyRow.Style.Alignment.WrapText = true;
            var lineCount = rows[rowIndex].Cells.Select(cell =>
            {
                var sessions = DistinctSessions(cell).Select(FormatSession).Where(text => !string.IsNullOrWhiteSpace(text)).ToList();
                return sessions.Sum(text => text.Count(character => character == '\n') + 1) + Math.Max(0, sessions.Count - 1);
            }).DefaultIfEmpty(0).Max();
            sheet.Row(rowNumber).Height = Math.Max(39, 16 * Math.Max(2, lineCount) + 8);
        }

        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        for (var dayIndex = 0; dayIndex < rows[rowIndex].Cells.Count; dayIndex++)
        {
            var span = cellRowSpans[rowIndex, dayIndex];
            if (span < 2) continue;
            var startRow = firstDataRow + rowIndex;
            var column = dayIndex + 2;
            var mergedRange = sheet.Range(startRow, column, startRow + span - 1, column);
            mergedRange.Merge();
            mergedRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            mergedRange.Style.Border.OutsideBorderColor = XLColor.FromHtml("#A6A6A6");
            mergedRange.Style.Border.InsideBorder = XLBorderStyleValues.None;
        }

        for (var rowIndex = 0; rowIndex < timeRowSpans.Length; rowIndex++)
        {
            var span = timeRowSpans[rowIndex];
            if (span < 2) continue;
            var startRow = firstDataRow + rowIndex;
            var mergedRange = sheet.Range(startRow, 1, startRow + span - 1, 1);
            mergedRange.Merge();
            mergedRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            mergedRange.Style.Border.OutsideBorderColor = XLColor.FromHtml("#A6A6A6");
            mergedRange.Style.Border.InsideBorder = XLBorderStyleValues.None;
        }

        return firstDataRow + rows.Count;
    }

    private static List<MasterTimetableSession> DistinctSessions(MasterTimetableCell cell) =>
        cell.Sessions.DistinctBy(session => (session.SessionType, session.SubjectCode, session.SubjectName,
            session.RoomName, session.FacultyName, session.FacultyShortName, session.IsContinuation, session.BatchLabel)).ToList();

    private static (List<string> Days, List<MasterTimetableLine> Rows) ToWeekGrid(IReadOnlyList<MasterTimetableLine> sourceRows)
    {
        var days = sourceRows.Select(row => row.Day).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var rowsByDay = days.Select(day => sourceRows
                .Where(row => string.Equals(row.Day, day, StringComparison.OrdinalIgnoreCase))
                .ToList())
            .ToList();
        var periodCount = rowsByDay.Count == 0 ? 0 : rowsByDay.Max(rows => rows.Count);
        var rows = new List<MasterTimetableLine>(periodCount);
        for (var periodIndex = 0; periodIndex < periodCount; periodIndex++)
        {
            var representative = rowsByDay.First(dayRows => periodIndex < dayRows.Count)[periodIndex];
            var cells = rowsByDay.Select((dayRows, dayIndex) => periodIndex < dayRows.Count
                ? dayRows[periodIndex].Cells[0]
                : new MasterTimetableCell(days[dayIndex], []))
                .ToList();
            rows.Add(new MasterTimetableLine("Week", representative.TimeSlot, cells));
        }
        return (days, rows);
    }

    private static string FormatSession(MasterTimetableSession session)
    {
        if (session.IsLab)
            return $"{session.LabDisplay}{(session.IsContinuation ? " (continued)" : string.Empty)}";

        return string.Join("\n", new[]
        {
            $"{session.SubjectCode}{(session.IsContinuation ? " (continued)" : string.Empty)}",
            session.SubjectName,
            session.RoomName,
            session.FacultyDisplay
        }.Where(value => !string.IsNullOrWhiteSpace(value)));
    }
}

public sealed record TimetableViewSchedule(string Label, IReadOnlyList<MasterTimetableLine> Rows);

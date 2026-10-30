using ClosedXML.Excel;

namespace TimetableGenerator.App;

/// <summary>Writes the division-oriented master matrix used by the supplied reference workbook.</summary>
public static class MasterTimetableWorkbook
{
    public static byte[] Generate(IReadOnlyList<string> divisions, IReadOnlyList<MasterTimetableLine> rows,
        IReadOnlyList<FacultyLoadRow>? facultyLoadRows = null)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Master");
        var lastColumn = Math.Max(2, divisions.Count + 2);

        for (var titleRow = 1; titleRow <= 3; titleRow++)
        {
            sheet.Range(titleRow, 1, titleRow, lastColumn).Merge();
            sheet.Row(titleRow).Height = titleRow == 1 ? 27 : 21;
        }
        sheet.Cell(1, 1).Value = "MASTER TIME TABLE";
        sheet.Cell(2, 1).Value = "All active classes and divisions";
        sheet.Cell(3, 1).Value = "Generated from the saved time-slot configuration";
        sheet.Range(1, 1, 1, lastColumn).Style.Fill.BackgroundColor = XLColor.FromHtml("#17365D");
        sheet.Range(1, 1, 1, lastColumn).Style.Font.FontColor = XLColor.White;
        sheet.Range(1, 1, 1, lastColumn).Style.Font.Bold = true;
        sheet.Range(1, 1, 1, lastColumn).Style.Font.FontSize = 16;
        sheet.Range(2, 1, 3, lastColumn).Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");
        sheet.Range(2, 1, 3, lastColumn).Style.Font.FontColor = XLColor.FromHtml("#17365D");
        sheet.Range(2, 1, 3, lastColumn).Style.Font.Bold = true;
        sheet.Range(1, 1, 3, lastColumn).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        sheet.Range(1, 1, 3, lastColumn).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        sheet.Cell(4, 1).Value = "DAY";
        sheet.Cell(4, 2).Value = "TIME";
        for (var i = 0; i < divisions.Count; i++) sheet.Cell(4, i + 3).Value = divisions[i];
        var header = sheet.Range(4, 1, 4, lastColumn);
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#4472C4");
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Font.Bold = true;
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        header.Style.Alignment.WrapText = true;
        sheet.Row(4).Height = 32;

        var firstDataRow = 5;
        var rowSpans = MasterTimetableLayout.CreateVerticalRowSpans(rows);
        var timeRowSpans = MasterTimetableLayout.CreateTimeRowSpans(rows, rowSpans);
        for (var i = 0; i < rows.Count; i++)
        {
            var line = rows[i];
            var rowNumber = firstDataRow + i;
            var timeSpan = timeRowSpans[i];
            if (timeSpan != 0)
                sheet.Cell(rowNumber, 2).Value = timeSpan > 1
                    ? MasterTimetableLayout.CombineTimeSlots(line.TimeSlot, rows[i + timeSpan - 1].TimeSlot)
                    : line.TimeSlot;
            sheet.Cell(rowNumber, 2).Style.Font.Bold = true;
            sheet.Cell(rowNumber, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#EAF0F8");
            for (var divisionIndex = 0; divisionIndex < divisions.Count; divisionIndex++)
            {
                if (divisionIndex >= line.Cells.Count) continue;
                var span = rowSpans[i, divisionIndex];
                if (span == 0) continue;
                var cell = line.Cells[divisionIndex];
                var column = divisionIndex + 3;
                var endRow = rowNumber + span - 1;
                var cellRange = sheet.Range(rowNumber, column, endRow, column);
                var sessions = cell.Sessions
                    .DistinctBy(x => (x.SessionType, x.SubjectCode, x.SubjectName, x.RoomName, x.FacultyName, x.FacultyShortName, x.IsContinuation, x.BatchLabel))
                    .Select(FormatSession);
                sheet.Cell(rowNumber, column).Value = string.Join("\n\n", sessions);
                if (cell.HasConflict) cellRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#FDE2E2");
            }
            var dataRow = sheet.Range(rowNumber, 1, rowNumber, lastColumn);
            dataRow.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            dataRow.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            dataRow.Style.Border.OutsideBorderColor = XLColor.FromHtml("#A6A6A6");
            dataRow.Style.Border.InsideBorderColor = XLColor.FromHtml("#D9E1F2");
            dataRow.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            dataRow.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            dataRow.Style.Alignment.WrapText = true;
            var contentLines = line.Cells.Select(cell =>
            {
                var cellSessions = cell.Sessions
                    .DistinctBy(x => (x.SessionType, x.SubjectCode, x.SubjectName, x.RoomName, x.FacultyName, x.FacultyShortName, x.IsContinuation, x.BatchLabel))
                    .ToList();
                return cellSessions.Sum(x => 1 + (string.IsNullOrWhiteSpace(x.SubjectName) ? 0 : 1) + 1 + (x.HasFaculty ? 1 : 0) + (x.HasLabBatchNames ? 1 : 0))
                    + Math.Max(0, cellSessions.Count - 1);
            }).DefaultIfEmpty(0).Max();
            sheet.Row(rowNumber).Height = Math.Max(39, 16 * Math.Max(2, contentLines) + 8);
        }

        for (var i = 0; i < rows.Count; i++)
        for (var divisionIndex = 0; divisionIndex < rows[i].Cells.Count; divisionIndex++)
        {
            var span = rowSpans[i, divisionIndex];
            if (span < 2) continue;
            var startRow = firstDataRow + i;
            var column = divisionIndex + 3;
            var mergedRange = sheet.Range(startRow, column, startRow + span - 1, column);
            mergedRange.Merge();
            mergedRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            mergedRange.Style.Border.OutsideBorderColor = XLColor.FromHtml("#A6A6A6");
            mergedRange.Style.Border.InsideBorder = XLBorderStyleValues.None;
        }

        for (var i = 0; i < timeRowSpans.Length; i++)
        {
            var span = timeRowSpans[i];
            if (span < 2) continue;
            var startRow = firstDataRow + i;
            var mergedRange = sheet.Range(startRow, 2, startRow + span - 1, 2);
            mergedRange.Merge();
            mergedRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            mergedRange.Style.Border.OutsideBorderColor = XLColor.FromHtml("#A6A6A6");
            mergedRange.Style.Border.InsideBorder = XLBorderStyleValues.None;
        }

        var dayGroups = rows.Select((line, index) => (line.Day, Row: firstDataRow + index))
            .GroupBy(x => x.Day, StringComparer.OrdinalIgnoreCase);
        foreach (var group in dayGroups)
        {
            var start = group.First().Row;
            var end = group.Last().Row;
            if (start != end) sheet.Range(start, 1, end, 1).Merge();
            var dayCell = sheet.Cell(start, 1);
            dayCell.Value = group.Key.ToUpperInvariant();
            dayCell.Style.Font.Bold = true;
            dayCell.Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");
            dayCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            dayCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            dayCell.Style.Alignment.TextRotation = 90;
        }

        sheet.Column(1).Width = 5;
        sheet.Column(2).Width = 18;
        for (var column = 3; column <= lastColumn; column++) sheet.Column(column).Width = 25;
        sheet.SheetView.FreezeRows(4);
        sheet.SheetView.FreezeColumns(2);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);
        sheet.PageSetup.PagesWide = 1;
        if (rows.Count > 0) sheet.PageSetup.SetRowsToRepeatAtTop(1, 4);
        sheet.PageSetup.PrintAreas.Add(1, 1, Math.Max(4, firstDataRow + rows.Count - 1), lastColumn);

        if (facultyLoadRows is not null)
            FacultyReportWorkbook.AddFacultyLoadSheet(workbook, facultyLoadRows);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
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

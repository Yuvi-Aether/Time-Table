using ClosedXML.Excel;
using System.Globalization;

namespace TimetableGenerator.App;

/// <summary>Exports the class and lab-room timetables from the latest saved master timetable.</summary>
public static class TimetableViewsWorkbook
{
    public static byte[] GenerateFacultyTimetable(
        string instituteName,
        string currentTerm,
        IReadOnlyList<FacultyTimetableReportSchedule> schedules)
    {
        var templatePath = Path.Combine(AppContext.BaseDirectory, "Resources", "FacultyTimetableTemplate.xlsx");
        using var workbook = File.Exists(templatePath)
            ? new XLWorkbook(templatePath)
            : CreateFacultyTimetableTemplate();
        var usedSheetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var templateSheet = workbook.Worksheets.First();
        var facultySheets = new List<IXLWorksheet>(schedules.Count);
        for (var index = 0; index < schedules.Count; index++)
        {
            var schedule = schedules[index];
            if (schedule.Semesters.Count > 6)
                throw new InvalidOperationException($"The faculty timetable template has six semester columns, but {schedule.FacultyName} has {schedule.Semesters.Count} active semesters.");
            var sheetName = CreateFacultySheetName(schedule.FacultyName, usedSheetNames);
            var sheet = index == 0 ? templateSheet : templateSheet.CopyTo(sheetName);
            sheet.Name = sheetName;
            facultySheets.Add(sheet);
        }

        for (var index = 0; index < schedules.Count; index++)
        {
            var sheet = facultySheets[index];
            var schedule = schedules[index];
            WriteFacultyTimetableSheet(sheet, instituteName, currentTerm, schedule);
            ClearFacultyTimetableColors(sheet);
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static XLWorkbook CreateFacultyTimetableTemplate()
    {
        var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Faculty Template");

        sheet.Range("F5:M5").Merge();
        sheet.Range("F6:M6").Merge();
        sheet.Range("F7:M7").Merge();
        sheet.Range("F8:G10").Merge();

        sheet.Cell("F5").Value = "Institute Name";
        sheet.Cell("F6").Value = "Department / Branch";
        sheet.Cell("F7").Value = "Faculty Name";
        sheet.Cell("F8").Value = "TERM";
        sheet.Cell("G11").Value = "TIME";

        var title = sheet.Range("F5:M5");
        title.Style.Font.Bold = true;
        title.Style.Font.FontSize = 16;
        title.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        title.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        title.Style.Alignment.WrapText = true;
        sheet.Row(5).Height = 32;

        var metadata = sheet.Range("F6:M10");
        metadata.Style.Font.Bold = true;
        metadata.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        metadata.Style.Alignment.WrapText = true;
        metadata.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        metadata.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

        sheet.Range("H8:M8").Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        sheet.Range("H8:M8").Style.Font.Bold = true;
        sheet.Range("H9:M9").Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        sheet.Row(8).Height = 24;
        sheet.Row(9).Height = 30;

        var timetableHeader = sheet.Range("F11:M11");
        timetableHeader.Style.Font.Bold = true;
        timetableHeader.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        timetableHeader.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        timetableHeader.Style.Alignment.WrapText = true;
        timetableHeader.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        timetableHeader.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        sheet.Row(11).Height = 24;

        var timetable = sheet.Range("F12:M17");
        timetable.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        timetable.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        timetable.Style.Alignment.WrapText = true;
        timetable.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        timetable.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        for (var row = 12; row <= 17; row++)
            sheet.Row(row).Height = 42;

        sheet.Cell("G19").Value = "subject";
        sheet.Cell("H19").Value = "theory Load";
        sheet.Cell("I19").Value = "Practical Load";
        sheet.Cell("J19").Value = "Tutorial Load";
        sheet.Cell("K19").Value = "Total";
        var workloadHeader = sheet.Range("F19:K19");
        workloadHeader.Style.Font.Bold = true;
        workloadHeader.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        workloadHeader.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        workloadHeader.Style.Alignment.WrapText = true;
        workloadHeader.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        workloadHeader.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        sheet.Row(19).Height = 32;

        var workload = sheet.Range("F20:K24");
        workload.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        workload.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        workload.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        for (var row = 20; row <= 24; row++)
            sheet.Row(row).Height = 22;
        workload.Style.Alignment.WrapText = true;
        sheet.Range("F24:K24").Style.Font.Bold = true;

        sheet.Column(6).Width = 10;
        sheet.Column(7).Width = 24;
        for (var column = 8; column <= 13; column++)
            sheet.Column(column).Width = 18;
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);
        sheet.PageSetup.PagesWide = 1;
        sheet.PageSetup.PrintAreas.Add(5, 6, 24, 13);

        return workbook;
    }

    private static void ClearFacultyTimetableColors(IXLWorksheet sheet)
    {
        var usedRange = sheet.RangeUsed();
        if (usedRange is null) return;

        usedRange.Style.Fill.PatternType = XLFillPatternValues.None;
        usedRange.Style.Font.FontColor = XLColor.Black;
    }

    public static byte[] GenerateClassAndLabTimetables(
        IReadOnlyList<TimetableViewSchedule> classSchedules,
        IReadOnlyList<TimetableViewSchedule> labSchedules)
    {
        using var workbook = new XLWorkbook();
        var usedSheetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddScheduleSheets(workbook, "Class", classSchedules, usedSheetNames);
        AddScheduleSheets(workbook, "Lab", labSchedules, usedSheetNames);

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
        sheet.Range(1, 1, 1, lastColumn).Style.Font.Bold = true;
        sheet.Range(1, 1, 1, lastColumn).Style.Font.FontSize = 16;
        sheet.Range(2, 1, 3, lastColumn).Style.Font.Bold = true;
        sheet.Range(1, 1, 3, lastColumn).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        sheet.Range(1, 1, 3, lastColumn).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        sheet.Cell(4, 1).Value = "TIME";
        for (var dayIndex = 0; dayIndex < days.Count; dayIndex++)
            sheet.Cell(4, dayIndex + 2).Value = days[dayIndex];
        var header = sheet.Range(4, 1, 4, lastColumn);
        header.Style.Font.Bold = true;
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        header.Style.Alignment.WrapText = true;
        header.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        header.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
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

    private static void WriteFacultyTimetableSheet(
        IXLWorksheet sheet,
        string instituteName,
        string currentTerm,
        FacultyTimetableReportSchedule schedule)
    {
        var templateDays = new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };
        var hasUnsupportedDay = schedule.Rows.Any(line =>
            !templateDays.Contains(line.Day, StringComparer.OrdinalIgnoreCase) &&
            line.Cells.Any(cell => cell.Sessions.Count > 0));
        if (hasUnsupportedDay)
            throw new InvalidOperationException($"The faculty timetable template supports Monday to Saturday only ({schedule.FacultyName}).");

        sheet.Cell("F5").Value = instituteName;
        sheet.Range("F5:M5").Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        sheet.Cell("F6").Value = schedule.DepartmentBranch;
        sheet.Cell("F7").Value = schedule.FacultyName;
        sheet.Cell("F8").Value = string.IsNullOrWhiteSpace(currentTerm) ? "TERM" : $"TERM {currentTerm}";

        for (var index = 0; index < 6; index++)
        {
            var column = 8 + index;
            sheet.Cell(10, column).Value = index;
            if (index >= schedule.Semesters.Count)
            {
                sheet.Cell(8, column).Clear(XLClearOptions.Contents);
                sheet.Cell(9, column).Clear(XLClearOptions.Contents);
                continue;
            }

            var semester = schedule.Semesters[index];
            sheet.Cell(8, column).Value = $"{semester.BranchCode} {semester.Name}";
            sheet.Cell(9, column).Value = semester.TermStartDate is { } start && semester.TermEndDate is { } end
                ? $"{start:dd-MM-yyyy} to {end:dd-MM-yyyy}"
                : string.Empty;
        }
        sheet.Range("H9:M9").Style.Alignment.WrapText = true;
        sheet.Row(9).AdjustToContents();

        var periodRowCount = Math.Max(6, schedule.Periods.Select(period => period.Number).DefaultIfEmpty(0).Max());
        var extraPeriodRows = periodRowCount - 6;
        if (extraPeriodRows > 0)
        {
            sheet.Row(18).InsertRowsAbove(extraPeriodRows);
            for (var row = 18; row < 18 + extraPeriodRows; row++)
            {
                sheet.Range(row, 6, row, 13).Style = sheet.Range(17, 6, 17, 13).Style;
                sheet.Row(row).Height = sheet.Row(17).Height;
            }
        }

        var dayNames = templateDays;
        for (var dayIndex = 0; dayIndex < dayNames.Length; dayIndex++)
            sheet.Cell(11, 8 + dayIndex).Value = dayNames[dayIndex][..3].ToUpperInvariant();
        sheet.Cell("G11").Value = "TIME";

        var weeklyRows = new List<MasterTimetableLine>(periodRowCount);
        for (var periodNumber = 1; periodNumber <= periodRowCount; periodNumber++)
        {
            var row = 11 + periodNumber;
            sheet.Cell(row, 6).Value = periodNumber;
            var period = schedule.Periods.FirstOrDefault(x => x.Number == periodNumber);
            var timeText = period is null
                ? string.Empty
                : $"{period.StartTime:HH:mm} to {period.EndTime:HH:mm}";
            sheet.Cell(row, 7).Value = timeText;
            sheet.Cell(row, 7).Style.Alignment.WrapText = true;
            sheet.Cell(row, 7).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

            var cells = new List<MasterTimetableCell>(dayNames.Length);
            var previousPeriod = schedule.Periods.FirstOrDefault(x => x.Number == periodNumber - 1);

            for (var dayIndex = 0; dayIndex < dayNames.Length; dayIndex++)
            {
                var line = schedule.Rows.FirstOrDefault(x =>
                    string.Equals(x.Day, dayNames[dayIndex], StringComparison.OrdinalIgnoreCase) &&
                    period is not null && TryGetTimeRange(x.TimeSlot, out var timeRange) &&
                    timeRange == (period.StartTime, period.EndTime));
                var previousLine = schedule.Rows.FirstOrDefault(x =>
                    string.Equals(x.Day, dayNames[dayIndex], StringComparison.OrdinalIgnoreCase) &&
                    previousPeriod is not null && TryGetTimeRange(x.TimeSlot, out var timeRange) &&
                    timeRange == (previousPeriod.StartTime, previousPeriod.EndTime));
                var sessions = line?.Cells.SelectMany(cell => cell.Sessions).DistinctBy(session => session.EntryId).ToList() ?? [];
                if (!AreAdjacentTimeSlots(previousLine?.TimeSlot, line?.TimeSlot))
                    sessions = sessions.Select(session => session.IsContinuation ? session with { IsContinuation = false } : session).ToList();
                cells.Add(new MasterTimetableCell(dayNames[dayIndex], sessions));
            }

            weeklyRows.Add(new MasterTimetableLine("Week", periodNumber.ToString(CultureInfo.InvariantCulture), cells));
        }

        var cellRowSpans = MasterTimetableLayout.CreateVerticalRowSpans(weeklyRows);
        var scheduleRowHeights = Enumerable.Repeat(18d, weeklyRows.Count).ToArray();
        for (var periodIndex = 0; periodIndex < weeklyRows.Count; periodIndex++)
        {
            var row = 12 + periodIndex;
            var timeText = sheet.Cell(row, 7).GetString();
            scheduleRowHeights[periodIndex] = Math.Max(scheduleRowHeights[periodIndex], EstimateWrappedRowHeight(timeText, sheet.Column(7).Width));
            for (var dayIndex = 0; dayIndex < dayNames.Length; dayIndex++)
            {
                var span = cellRowSpans[periodIndex, dayIndex];
                if (span == 0) continue;

                var cell = weeklyRows[periodIndex].Cells[dayIndex];
                var text = string.Join("\n\n", DistinctSessions(cell).Select(FormatFacultyReportSession));
                var column = 8 + dayIndex;
                var endRow = row + span - 1;
                var range = sheet.Range(row, column, endRow, column);
                sheet.Cell(row, column).Value = text;
                if (span > 1) range.Merge();
                range.Style.Alignment.WrapText = true;
                range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

                var rowHeight = EstimateWrappedRowHeight(text, sheet.Column(column).Width) / span;
                for (var offset = 0; offset < span; offset++)
                    scheduleRowHeights[periodIndex + offset] = Math.Max(scheduleRowHeights[periodIndex + offset], rowHeight);
            }
        }
        for (var periodIndex = 0; periodIndex < scheduleRowHeights.Length; periodIndex++)
            sheet.Row(12 + periodIndex).Height = scheduleRowHeights[periodIndex];

        var workloadHeaderRow = 19 + extraPeriodRows;
        var firstWorkloadRow = workloadHeaderRow + 1;
        var templateTotalRow = 24 + extraPeriodRows;
        sheet.Cell(workloadHeaderRow, 7).Value = "subject";
        sheet.Cell(workloadHeaderRow, 8).Value = "theory Load";
        sheet.Cell(workloadHeaderRow, 9).Value = "Practical Load";
        sheet.Cell(workloadHeaderRow, 10).Value = "Tutorial Load";
        sheet.Cell(workloadHeaderRow, 11).Value = "Total";

        var subjects = schedule.WorkloadRows
            .Where(x => !string.Equals(x.Subject, "Total", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var detailRowCount = Math.Max(4, subjects.Count);
        sheet.Range(templateTotalRow, 6, templateTotalRow, 7).Unmerge();
        if (detailRowCount > 4)
        {
            sheet.Row(templateTotalRow).InsertRowsAbove(detailRowCount - 4);
            var totalRowAfterInsert = firstWorkloadRow + detailRowCount;
            for (var row = templateTotalRow; row < totalRowAfterInsert; row++)
            for (var column = 6; column <= 11; column++)
                sheet.Cell(row, column).Style = sheet.Cell(templateTotalRow - 1, column).Style;
        }

        for (var index = 0; index < detailRowCount; index++)
        {
            var row = firstWorkloadRow + index;
            sheet.Cell(row, 6).Value = index + 1;
            if (index >= subjects.Count) continue;
            var subject = subjects[index];
            sheet.Cell(row, 7).Value = subject.Subject;
            sheet.Cell(row, 7).Style.Alignment.WrapText = true;
            sheet.Cell(row, 8).Value = subject.LectureHours;
            sheet.Cell(row, 9).Value = subject.LabHours;
            sheet.Cell(row, 10).Value = subject.TutorialHours;
            sheet.Cell(row, 11).Value = subject.TotalHours;
            sheet.Row(row).Height = Math.Max(sheet.Row(row).Height, EstimateWrappedRowHeight(subject.Subject, sheet.Column(7).Width));
        }

        var totalRow = firstWorkloadRow + detailRowCount;
        sheet.Cell(totalRow, 6).Value = "TOTAL";
        sheet.Range(totalRow, 6, totalRow, 7).Merge();
        sheet.Cell(totalRow, 8).Value = subjects.Sum(x => x.LectureHours);
        sheet.Cell(totalRow, 9).Value = subjects.Sum(x => x.LabHours);
        sheet.Cell(totalRow, 10).Value = subjects.Sum(x => x.TutorialHours);
        sheet.Cell(totalRow, 11).Value = subjects.Sum(x => x.TotalHours);
        sheet.PageSetup.PrintAreas.Clear();
        sheet.PageSetup.PrintAreas.Add(5, 6, totalRow, 13);
    }

    private static double EstimateWrappedRowHeight(string? value, double columnWidth)
    {
        if (string.IsNullOrWhiteSpace(value)) return 18;
        var charactersPerLine = Math.Max(6, (int)Math.Floor(columnWidth));
        var lineCount = value.Split('\n').Sum(line => Math.Max(1, (int)Math.Ceiling(line.Length / (double)charactersPerLine)));
        return Math.Max(18, lineCount * 14d + 4);
    }

    private static bool TryGetTimeRange(string? timeSlot, out (TimeOnly Start, TimeOnly End) timeRange)
    {
        timeRange = default;
        if (string.IsNullOrWhiteSpace(timeSlot)) return false;
        var separatorIndex = timeSlot.IndexOf('·');
        var range = timeSlot[(separatorIndex + 1)..].Split('–', StringSplitOptions.TrimEntries);
        if (range.Length != 2 ||
            !TimeOnly.TryParse(range[0], CultureInfo.InvariantCulture, out var start) ||
            !TimeOnly.TryParse(range[1], CultureInfo.InvariantCulture, out var end)) return false;
        timeRange = (start, end);
        return true;
    }

    private static bool AreAdjacentTimeSlots(string? previousTimeSlot, string? currentTimeSlot)
    {
        return TryGetTimeRange(previousTimeSlot, out var previous) &&
               TryGetTimeRange(currentTimeSlot, out var current) && previous.End == current.Start;
    }

    private static string FormatFacultyReportSession(MasterTimetableSession session)
    {
        var context = string.IsNullOrWhiteSpace(session.AcademicContextDisplay)
            ? session.Division
            : session.AcademicContextDisplay;
        var subject = session.IsLab
            ? session.LabSubjectDisplay
            : session.LectureSubjectDisplay;
        return string.Join("\n", new[]
        {
            context,
            session.IsLab ? session.LabBatchDisplay : string.Empty,
            subject,
            session.RoomName
        }.Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private static string CreateFacultySheetName(string facultyName, HashSet<string> usedSheetNames)
    {
        const string fallback = "Faculty";
        var invalidCharacters = new HashSet<char>([':', '\\', '/', '?', '*', '[', ']']);
        var baseName = new string(facultyName.Select(character =>
            invalidCharacters.Contains(character) || char.IsControl(character) ? '-' : character).ToArray())
            .Trim().Trim('\'');
        if (string.IsNullOrWhiteSpace(baseName)) baseName = fallback;
        if (baseName.Length > 31) baseName = baseName[..31].TrimEnd();

        var candidate = baseName;
        var suffixNumber = 2;
        while (!usedSheetNames.Add(candidate))
        {
            var suffix = $" ({suffixNumber++})";
            candidate = $"{baseName[..Math.Min(baseName.Length, 31 - suffix.Length)].TrimEnd()}{suffix}";
        }
        return candidate;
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
        List<MasterTimetableLine> rows, Func<MasterTimetableSession, string>? sessionFormatter = null)
    {
        sessionFormatter ??= FormatSession;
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

            for (var dayIndex = 0; dayIndex < rows[rowIndex].Cells.Count; dayIndex++)
            {
                var span = cellRowSpans[rowIndex, dayIndex];
                if (span == 0) continue;
                var cell = rows[rowIndex].Cells[dayIndex];
                var endRow = rowNumber + span - 1;
                var cellRange = sheet.Range(rowNumber, dayIndex + 2, endRow, dayIndex + 2);
                sheet.Cell(rowNumber, dayIndex + 2).Value = string.Join("\n\n", DistinctSessions(cell).Select(sessionFormatter));
            }

            var bodyRow = sheet.Range(rowNumber, 1, rowNumber, lastColumn);
            bodyRow.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            bodyRow.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            bodyRow.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            bodyRow.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            bodyRow.Style.Alignment.WrapText = true;
            var lineCount = rows[rowIndex].Cells.Select(cell =>
            {
                var sessions = DistinctSessions(cell).Select(sessionFormatter).Where(text => !string.IsNullOrWhiteSpace(text)).ToList();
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
            mergedRange.Style.Border.InsideBorder = XLBorderStyleValues.None;
        }

        return firstDataRow + rows.Count;
    }

    private static List<MasterTimetableSession> DistinctSessions(MasterTimetableCell cell) =>
        cell.Sessions.DistinctBy(session => (session.SessionType, session.SubjectCode, session.SubjectName, session.SubjectShortForm,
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

        return $"{session.LectureDisplay}{(session.IsContinuation ? " (continued)" : string.Empty)}";
    }
}

public sealed record TimetableViewSchedule(string Label, IReadOnlyList<MasterTimetableLine> Rows);

public sealed record FacultyTimetableSemester(
    string BranchCode,
    string Name,
    int Number,
    DateTime? TermStartDate,
    DateTime? TermEndDate);

public sealed record FacultyTimetableTimePeriod(int Number, TimeOnly StartTime, TimeOnly EndTime);

public sealed record FacultyTimetableReportSchedule(
    string FacultyName,
    string DepartmentBranch,
    IReadOnlyList<FacultyTimetableSemester> Semesters,
    IReadOnlyList<FacultyTimetableTimePeriod> Periods,
    IReadOnlyList<MasterTimetableLine> Rows,
    IReadOnlyList<FacultyTimetableWorkloadRow> WorkloadRows);

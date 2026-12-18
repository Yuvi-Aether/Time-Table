using System.Globalization;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public static partial class MasterDataWorkbook
{
    private static readonly string[] SubjectHeaders = ["Subject code", "Subject name", "Subject short form", "Official semester", "Lecture hours", "Tutorial hours", "Practical hours"];
    private static readonly string[] FacultyHeaders = ["Faculty ID", "Full name", "Short name", "Cabin", "Minimum hours", "Target hours", "Maximum hours"];

    public static byte[] CreateSubjectTemplate()
    {
        using var workbook = new XLWorkbook();
        AddSheet(workbook, "Subjects", SubjectHeaders);
        return Save(workbook);
    }

    public static byte[] CreateFacultyTemplate(AppDbContext db)
    {
        using var workbook = new XLWorkbook();
        AddSheet(workbook, "Faculty Details", FacultyHeaders);
        var sheet = AddSheet(workbook, "Cabins", ["Cabin", "Building", "Capacity", "Assigned faculty"]);
        var cabins = db.Rooms.AsNoTracking().Include(x => x.Building)
            .Where(x => x.IsActive && x.SpaceType == PhysicalSpaceType.Cabin)
            .OrderBy(x => x.Building.Name).ThenBy(x => x.Name).ToList();
        var assigned = db.Faculty.AsNoTracking().Where(x => x.CabinRoomId != null)
            .GroupBy(x => x.CabinRoomId!.Value).ToDictionary(x => x.Key, x => x.Count());
        for (var i = 0; i < cabins.Count; i++)
        {
            var cabin = cabins[i];
            sheet.Cell(i + 2, 1).Value = cabin.Name;
            sheet.Cell(i + 2, 2).Value = cabin.Building.Name;
            sheet.Cell(i + 2, 3).Value = cabin.CabinCapacity;
            sheet.Cell(i + 2, 4).Value = assigned.GetValueOrDefault(cabin.Id);
        }
        sheet.Columns().AdjustToContents();
        return Save(workbook);
    }

    public static int ImportSubjects(AppDbContext db, Stream input)
    {
        var rows = ReadRows(input, "Subjects", SubjectHeaders);
        using var transaction = db.Database.BeginTransaction();
        var subjects = db.Subjects.ToDictionary(x => x.Code.Trim(), StringComparer.OrdinalIgnoreCase);
        foreach (var (number, cells) in rows)
        {
            var code = Required(cells[0], number, "Subject code");
            var name = Required(cells[1], number, "Subject name");
            int? semester = cells[3].Length == 0 ? null : WholeNumber(cells[3], number, "Official semester");
            if (semester is < 1 or > 12) throw new InvalidDataException($"Row {number}: official semester must be from 1 to 12.");
            var lecture = WholeNumber(cells[4], number, "Lecture hours", 0);
            var tutorial = WholeNumber(cells[5], number, "Tutorial hours", 0);
            var practical = WholeNumber(cells[6], number, "Practical hours", 0);
            if (!subjects.TryGetValue(code, out var subject))
            {
                subject = new SubjectEntity { Code = code, Name = name };
                db.Subjects.Add(subject);
            }
            subject.Name = name;
            subject.ShortForm = cells[2].Length == 0 ? SubjectMasterViewModel.GenerateShortForm(name) : cells[2];
            subject.OfficialSemesterNumber = semester;
            subject.LectureHoursPerWeek = lecture;
            subject.TutorialHoursPerWeek = tutorial;
            subject.LabHoursPerWeek = practical;
        }
        db.SaveChanges();
        transaction.Commit();
        return rows.Count;
    }

    public static int ImportFaculty(AppDbContext db, Stream input)
    {
        var rows = ReadRows(input, "Faculty Details", FacultyHeaders);
        using var transaction = db.Database.BeginTransaction();
        var faculty = db.Faculty.ToList();
        var byCode = faculty.ToDictionary(x => x.EmployeeCode.Trim(), StringComparer.OrdinalIgnoreCase);
        var cabins = db.Rooms.AsNoTracking().Where(x => x.IsActive && x.SpaceType == PhysicalSpaceType.Cabin).ToDictionary(x => x.Id);
        var cabinsByName = cabins.Values.ToDictionary(x => x.Name.Trim(), StringComparer.OrdinalIgnoreCase);
        var usedCabins = new HashSet<Guid>();
        foreach (var (number, cells) in rows)
        {
            var code = Required(cells[0], number, "Faculty ID");
            var name = Required(cells[1], number, "Full name");
            RoomEntity? cabin = null;
            if (cells[3].Length > 0 && !cabinsByName.TryGetValue(cells[3], out cabin))
                throw new InvalidDataException($"Row {number}: copy an active cabin name from the Cabins sheet.");
            var minimum = WholeNumber(cells[4], number, "Minimum hours", 0);
            var target = WholeNumber(cells[5], number, "Target hours", 18);
            var maximum = WholeNumber(cells[6], number, "Maximum hours", 24);
            if (minimum > target || target > maximum)
                throw new InvalidDataException($"Row {number}: hours must satisfy minimum <= target <= maximum.");
            if (!byCode.TryGetValue(code, out var member))
            {
                member = new FacultyEntity { EmployeeCode = code, Name = name };
                db.Faculty.Add(member);
                faculty.Add(member);
            }
            member.Name = name;
            member.ShortName = cells[2].Length == 0 ? null : cells[2];
            if (cabin != null)
            {
                member.CabinRoomId = cabin.Id;
                usedCabins.Add(cabin.Id);
            }
            member.MinimumWeeklyHours = minimum;
            member.TargetWeeklyHours = target;
            member.MaximumWeeklyHours = maximum;
        }
        foreach (var cabinId in usedCabins)
            if (faculty.Count(x => x.CabinRoomId == cabinId) > cabins[cabinId].CabinCapacity)
                throw new InvalidDataException($"Cabin '{cabins[cabinId].Name}' exceeds its faculty capacity ({cabins[cabinId].CabinCapacity}).");
        db.SaveChanges();
        transaction.Commit();
        return rows.Count;
    }

    private static List<(int Number, string[] Cells)> ReadRows(Stream input, string sheetName, string[] headers)
    {
        using var workbook = new XLWorkbook(input);
        var rows = ReadRows(workbook, sheetName, headers);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (number, cells) in rows)
            if (!seen.Add(cells[0])) throw new InvalidDataException($"Row {number}: duplicate {headers[0]} '{cells[0]}'.");
        if (rows.Count == 0) throw new InvalidDataException("The workbook contains no rows to import.");
        return rows;
    }

    private static List<(int Number, string[] Cells)> ReadRows(XLWorkbook workbook, string sheetName, string[] headers)
    {
        var sheet = workbook.Worksheets.FirstOrDefault(x => x.Name == sheetName)
            ?? throw new InvalidDataException($"The workbook must contain a '{sheetName}' sheet. Download its template first.");
        for (var column = 0; column < headers.Length; column++)
            if (!string.Equals(sheet.Cell(1, column + 1).GetString().Trim(), headers[column], StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Column {column + 1} must be '{headers[column]}'. Download the current template.");
        if ((sheet.LastColumnUsed(XLCellsUsedOptions.Contents)?.ColumnNumber() ?? 0) > headers.Length)
            throw new InvalidDataException($"The '{sheetName}' sheet must contain only the {headers.Length} template columns.");
        var rows = new List<(int Number, string[] Cells)>();
        foreach (var row in sheet.RowsUsed(XLCellsUsedOptions.Contents).Skip(1))
        {
            var cells = Enumerable.Range(1, headers.Length).Select(column => row.Cell(column).GetString().Trim()).ToArray();
            if (cells.All(string.IsNullOrEmpty)) continue;
            rows.Add((row.RowNumber(), cells));
        }
        return rows;
    }

    private static string Required(string value, int row, string label) => value.Length > 0
        ? value : throw new InvalidDataException($"Row {row}: {label} is required.");

    private static int WholeNumber(string value, int row, string label, int? defaultValue = null)
    {
        if (value.Length == 0 && defaultValue.HasValue) return defaultValue.Value;
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && number >= 0) return number;
        throw new InvalidDataException($"Row {row}: {label} must be a non-negative whole number.");
    }

    private static IXLWorksheet AddSheet(XLWorkbook workbook, string name, string[] headers)
    {
        var sheet = workbook.Worksheets.Add(name);
        for (var column = 0; column < headers.Length; column++) sheet.Cell(1, column + 1).Value = headers[column];
        sheet.Row(1).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);
        sheet.Columns(1, headers.Length).Style.NumberFormat.Format = "@";
        sheet.Columns().AdjustToContents();
        return sheet;
    }

    private static byte[] Save(XLWorkbook workbook)
    {
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}

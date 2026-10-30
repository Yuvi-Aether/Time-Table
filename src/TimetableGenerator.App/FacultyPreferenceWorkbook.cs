using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public sealed record FacultyPreferenceImportRow(int RowNumber, string FacultyCode, string FacultyName,
    string? Preference1, string? Preference2, string? Preference3, string? Preference4, string? Preference5);

public sealed record FacultyPreferenceImportPreview(IReadOnlyList<FacultyPreferenceImportRow> Rows,
    IReadOnlyList<string> Errors)
{
    public bool CanImport => Rows.Count > 0 && Errors.Count == 0;
}

/// <summary>Excel template and validated transactional import for faculty preferences.</summary>
public static class FacultyPreferenceWorkbook
{
    public static byte[] GenerateTemplate(AppDbContext db)
    {
        using var workbook = new XLWorkbook();
        var facultySheet = workbook.Worksheets.Add("Faculty Preferences");
        var headers = new[] { "Sr. No.", "Faculty ID", "Faculty Name", "Pref 1", "Pref 2", "Pref 3", "Pref 4", "Pref 5" };
        for (var col = 0; col < headers.Length; col++) facultySheet.Cell(1, col + 1).Value = headers[col];
        var faculty = db.Faculty.AsNoTracking().OrderBy(x => x.EmployeeCode).ToList();
        for (var i = 0; i < faculty.Count; i++)
        {
            facultySheet.Cell(i + 2, 1).Value = i + 1;
            facultySheet.Cell(i + 2, 2).Value = faculty[i].EmployeeCode;
            facultySheet.Cell(i + 2, 3).Value = faculty[i].Name;
        }
        facultySheet.Range(1, 1, Math.Max(1, faculty.Count + 1), headers.Length).CreateTable("FacultyPreferenceInput");
        facultySheet.SheetView.FreezeRows(1);
        facultySheet.Columns().AdjustToContents();

        var subjectSheet = workbook.Worksheets.Add("Subjects");
        subjectSheet.Cell(1, 1).Value = "Subject Code";
        subjectSheet.Cell(1, 2).Value = "Subject Name";
        var subjects = db.Subjects.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Code).ToList();
        for (var i = 0; i < subjects.Count; i++)
        {
            subjectSheet.Cell(i + 2, 1).Value = subjects[i].Code;
            subjectSheet.Cell(i + 2, 2).Value = subjects[i].Name;
        }
        subjectSheet.Range(1, 1, Math.Max(1, subjects.Count + 1), 2).CreateTable("SubjectReference");
        subjectSheet.SheetView.FreezeRows(1);
        subjectSheet.Columns().AdjustToContents();
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public static FacultyPreferenceImportPreview Validate(AppDbContext db, Stream input)
    {
        var errors = new List<string>();
        var rows = new List<FacultyPreferenceImportRow>();
        try
        {
            using var workbook = new XLWorkbook(input);
            var sheet = workbook.Worksheets.FirstOrDefault(x => x.Name == "Faculty Preferences");
            if (sheet == null)
            {
                errors.Add("The workbook must contain a 'Faculty Preferences' sheet.");
                return new(rows, errors);
            }
            var expected = new[] { "Sr. No.", "Faculty ID", "Faculty Name", "Pref 1", "Pref 2", "Pref 3", "Pref 4", "Pref 5" };
            for (var col = 0; col < 6; col++)
                if (!string.Equals(sheet.Cell(1, col + 1).GetString().Trim(), expected[col], StringComparison.OrdinalIgnoreCase))
                    errors.Add($"Column {col + 1} must be '{expected[col]}'.");
            var headerLastColumn = sheet.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 0;
            if (headerLastColumn is > 6 and < 8)
                errors.Add("Preference columns 4 and 5 must both be present when using the five-preference format.");
            if (headerLastColumn > expected.Length)
                errors.Add($"The Faculty Preferences sheet must contain no more than {expected.Length} columns.");
            if (headerLastColumn >= 8)
                for (var col = 6; col < expected.Length; col++)
                    if (!string.Equals(sheet.Cell(1, col + 1).GetString().Trim(), expected[col], StringComparison.OrdinalIgnoreCase))
                        errors.Add($"Column {col + 1} must be '{expected[col]}'.");
            if (errors.Count != 0) return new(rows, errors);

            var facultyByCode = db.Faculty.AsNoTracking().ToList()
                .GroupBy(x => x.EmployeeCode.Trim(), StringComparer.OrdinalIgnoreCase)
                .Where(x => x.Count() == 1).ToDictionary(x => x.Key, x => x.Single(), StringComparer.OrdinalIgnoreCase);
            var subjectByCode = db.Subjects.AsNoTracking().Where(x => x.IsActive).ToList()
                .GroupBy(x => x.Code.Trim(), StringComparer.OrdinalIgnoreCase)
                .Where(x => x.Count() == 1).ToDictionary(x => x.Key, x => x.Single(), StringComparer.OrdinalIgnoreCase);
            var seenFaculty = new HashSet<Guid>();
            var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 1;
            for (var row = 2; row <= lastRow; row++)
            {
                var code = sheet.Cell(row, 2).GetString().Trim();
                var name = sheet.Cell(row, 3).GetString().Trim();
                var prefs = Enumerable.Range(4, 5).Select(col => sheet.Cell(row, col).GetString().Trim()).ToArray();
                if (string.IsNullOrWhiteSpace(code) && string.IsNullOrWhiteSpace(name) && prefs.All(string.IsNullOrWhiteSpace)) continue;
                if (string.IsNullOrWhiteSpace(code)) { errors.Add($"Row {row}: Faculty ID is required."); continue; }
                if (!facultyByCode.TryGetValue(code, out var faculty)) { errors.Add($"Row {row}: Faculty ID '{code}' does not exist."); continue; }
                if (!seenFaculty.Add(faculty.Id)) errors.Add($"Row {row}: Faculty ID '{code}' appears more than once.");
                if (!string.IsNullOrWhiteSpace(name) && !string.Equals(name, faculty.Name, StringComparison.OrdinalIgnoreCase))
                    errors.Add($"Row {row}: Faculty name does not match Faculty ID '{code}' (expected '{faculty.Name}').");
                var nonBlankPrefs = prefs.Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
                if (nonBlankPrefs.Distinct(StringComparer.OrdinalIgnoreCase).Count() != nonBlankPrefs.Length)
                    errors.Add($"Row {row}: the same subject cannot appear at more than one preference rank.");
                foreach (var pref in nonBlankPrefs)
                    if (!subjectByCode.ContainsKey(pref)) errors.Add($"Row {row}: subject code '{pref}' does not exist.");
                rows.Add(new(row, faculty.EmployeeCode, faculty.Name, prefs[0], prefs[1], prefs[2], prefs[3], prefs[4]));
            }
            if (rows.Count == 0) errors.Add("The workbook contains no faculty rows to import.");
        }
        catch (Exception ex)
        {
            errors.Add($"Could not read this Excel workbook: {ex.Message}");
        }
        return new(rows, errors);
    }

    public static void Apply(AppDbContext db, FacultyPreferenceImportPreview preview)
    {
        if (!preview.CanImport) throw new InvalidOperationException("The workbook must pass validation before import.");
        var codes = preview.Rows.Select(x => x.FacultyCode).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var subjectCodes = preview.Rows.SelectMany(x => new[] { x.Preference1, x.Preference2, x.Preference3, x.Preference4, x.Preference5 })
            .Where(x => !string.IsNullOrWhiteSpace(x)).Cast<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        using var transaction = db.Database.BeginTransaction();
        try
        {
            var facultyIds = db.Faculty.Where(x => codes.Contains(x.EmployeeCode)).ToDictionary(x => x.EmployeeCode, x => x.Id, StringComparer.OrdinalIgnoreCase);
            if (codes.Any(code => !facultyIds.ContainsKey(code)))
                throw new InvalidOperationException("A faculty member in the workbook no longer exists. Validate the workbook again.");
            var subjects = db.Subjects.Where(x => x.IsActive && subjectCodes.Contains(x.Code)).ToDictionary(x => x.Code, x => x.Id, StringComparer.OrdinalIgnoreCase);
            if (subjectCodes.Any(code => !subjects.ContainsKey(code)))
                throw new InvalidOperationException("A subject in the workbook no longer exists. Validate the workbook again.");
            var ids = preview.Rows.Select(x => facultyIds[x.FacultyCode]).ToArray();
            var existing = db.FacultyPreferences.Where(x => ids.Contains(x.FacultyId)).ToDictionary(x => x.FacultyId);
            foreach (var row in preview.Rows)
            {
                var facultyId = facultyIds[row.FacultyCode];
                if (!existing.TryGetValue(facultyId, out var preference))
                {
                    preference = new FacultyPreferenceEntity { FacultyId = facultyId };
                    db.FacultyPreferences.Add(preference);
                    existing.Add(facultyId, preference);
                }
                preference.Preference1SubjectId = SubjectId(row.Preference1, subjects);
                preference.Preference2SubjectId = SubjectId(row.Preference2, subjects);
                preference.Preference3SubjectId = SubjectId(row.Preference3, subjects);
                preference.Preference4SubjectId = SubjectId(row.Preference4, subjects);
                preference.Preference5SubjectId = SubjectId(row.Preference5, subjects);
            }
            db.SaveChanges();
            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    private static Guid? SubjectId(string? code, Dictionary<string, Guid> subjects) =>
        string.IsNullOrWhiteSpace(code) ? null : subjects[code];
}

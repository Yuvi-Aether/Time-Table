using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.App;
using TimetableGenerator.Data;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class FacultyPreferenceWorkbookTests
{
    private static readonly string[] ExpectedHeaders = ["Sr. No.", "Faculty ID", "Faculty Name", "Pref 1", "Pref 2", "Pref 3", "Pref 4", "Pref 5"];
    [Fact]
    public async Task TemplateHasRequiredColumnsAllFacultyAndSubjectReference()
    {
        var path = DatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(path);
            await using var db = new AppDbContext(ProjectDatabase.CreateOptions(path));
            db.AddRange(new FacultyEntity { EmployeeCode = "F2", Name = "Faculty Two" }, new FacultyEntity { EmployeeCode = "F1", Name = "Faculty One" }, new SubjectEntity { Code = "CS1", Name = "Programming" });
            await db.SaveChangesAsync();
            using var stream = new MemoryStream(FacultyPreferenceWorkbook.GenerateTemplate(db));
            using var workbook = new XLWorkbook(stream);
            var faculty = workbook.Worksheet("Faculty Preferences");
            Assert.Equal(ExpectedHeaders, Enumerable.Range(1, 8).Select(x => faculty.Cell(1, x).GetString()));
            Assert.Equal("F1", faculty.Cell(2, 2).GetString());
            Assert.Equal("Faculty One", faculty.Cell(2, 3).GetString());
            Assert.True(faculty.Cell(2, 4).IsEmpty());
            Assert.Equal("CS1", workbook.Worksheet("Subjects").Cell(2, 1).GetString());
            Assert.Equal("Programming", workbook.Worksheet("Subjects").Cell(2, 2).GetString());
        }
        finally { DeleteDatabase(path); }
    }

    [Fact]
    public async Task ImportValidatesMatchingAndErrorsAndReplacesOnlyListedRanks()
    {
        var path = DatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(path);
            Guid faculty1, faculty2, s1, s2, s3;
            await using (var setup = new AppDbContext(ProjectDatabase.CreateOptions(path)))
            {
                var one = new FacultyEntity { EmployeeCode = "F1", Name = "One" };
                var two = new FacultyEntity { EmployeeCode = "F2", Name = "Two" };
                var a = new SubjectEntity { Code = "A", Name = "Alpha" };
                var b = new SubjectEntity { Code = "B", Name = "Beta" };
                var c = new SubjectEntity { Code = "C", Name = "Gamma" };
                setup.AddRange(one, two, a, b, c);
                await setup.SaveChangesAsync();
                faculty1 = one.Id; faculty2 = two.Id; s1 = a.Id; s2 = b.Id; s3 = c.Id;
                setup.FacultyPreferences.AddRange(
                    new FacultyPreferenceEntity { FacultyId = faculty1, Preference1SubjectId = s3, Preference2SubjectId = s2 },
                    new FacultyPreferenceEntity { FacultyId = faculty2, Preference1SubjectId = s1 });
                await setup.SaveChangesAsync();
            }
            var preview = await Validate(path, ("F1", "One", "A", "", "B"));
            Assert.True(preview.CanImport);
            await using (var importing = new AppDbContext(ProjectDatabase.CreateOptions(path)))
                FacultyPreferenceWorkbook.Apply(importing, preview);
            await using (var verify = new AppDbContext(ProjectDatabase.CreateOptions(path)))
            {
                var first = await verify.FacultyPreferences.SingleAsync(x => x.FacultyId == faculty1);
                Assert.Equal(s1, first.Preference1SubjectId);
                Assert.Null(first.Preference2SubjectId);
                Assert.Equal(s2, first.Preference3SubjectId);
                Assert.Equal(s1, await verify.FacultyPreferences.Where(x => x.FacultyId == faculty2).Select(x => x.Preference1SubjectId).SingleAsync());
            }

            Assert.False((await Validate(path, ("UNKNOWN", "X", "A", "", ""))).CanImport);
            Assert.False((await Validate(path, ("F1", "Wrong", "A", "", ""))).CanImport);
            Assert.False((await Validate(path, ("F1", "One", "NO-SUBJECT", "", ""))).CanImport);
            Assert.False((await Validate(path, ("F1", "One", "A", "A", ""))).CanImport);
        }
        finally { DeleteDatabase(path); }
    }

    [Fact]
    public async Task DatabaseFailureRollsBackAllPreferenceRows()
    {
        var path = DatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(path);
            await using (var setup = new AppDbContext(ProjectDatabase.CreateOptions(path)))
            {
                setup.AddRange(new FacultyEntity { EmployeeCode = "F1", Name = "One" }, new FacultyEntity { EmployeeCode = "F2", Name = "Two" },
                    new SubjectEntity { Code = "OLD", Name = "Old" }, new SubjectEntity { Code = "NEW", Name = "New" });
                await setup.SaveChangesAsync();
                var people = await setup.Faculty.ToListAsync();
                var old = await setup.Subjects.SingleAsync(x => x.Code == "OLD");
                setup.FacultyPreferences.AddRange(people.Select(x => new FacultyPreferenceEntity { FacultyId = x.Id, Preference1SubjectId = old.Id }));
                await setup.SaveChangesAsync();
            }
            var preview = await Validate(path, ("F1", "One", "NEW", "", ""), ("F2", "Two", "NEW", "", ""));
            Assert.True(preview.CanImport);
            await using (var addFailureTrigger = new AppDbContext(ProjectDatabase.CreateOptions(path)))
                await addFailureTrigger.Database.ExecuteSqlRawAsync("CREATE TRIGGER FailSecondPreference BEFORE UPDATE ON FacultyPreferences WHEN (SELECT COUNT(*) FROM FacultyPreferences WHERE Preference1SubjectId = (SELECT Id FROM Subjects WHERE Code = 'NEW')) >= 1 BEGIN SELECT RAISE(ABORT, 'simulated preference write failure'); END;");
            await using (var importing = new AppDbContext(ProjectDatabase.CreateOptions(path)))
                Assert.Throws<DbUpdateException>(() => FacultyPreferenceWorkbook.Apply(importing, preview));
            await using var verify = new AppDbContext(ProjectDatabase.CreateOptions(path));
            var preferences = await verify.FacultyPreferences.Include(x => x.Preference1Subject).OrderBy(x => x.Preference1Subject!.Code).ToListAsync();
            Assert.Equal(2, preferences.Count);
            Assert.All(preferences, x => Assert.Equal("OLD", x.Preference1Subject?.Code));
        }
        finally { DeleteDatabase(path); }
    }

    [Fact]
    public async Task ImportRejectsExtraColumnsAndMatchesFacultyAndSubjectsIgnoringCaseAndWhitespace()
    {
        var path = DatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(path);
            await using (var setup = new AppDbContext(ProjectDatabase.CreateOptions(path)))
            {
                setup.AddRange(new FacultyEntity { EmployeeCode = "F1", Name = "One" },
                    new SubjectEntity { Code = "CS101", Name = "Programming" });
                await setup.SaveChangesAsync();
            }

            var preview = await Validate(path, (" f1 ", "One", " cs101 ", "", ""));
            Assert.True(preview.CanImport);
            Assert.Equal("CS101", Assert.Single(preview.Rows).Preference1);
            await using (var importing = new AppDbContext(ProjectDatabase.CreateOptions(path)))
                FacultyPreferenceWorkbook.Apply(importing, preview);
            await using (var verify = new AppDbContext(ProjectDatabase.CreateOptions(path)))
            {
                var preference = await verify.FacultyPreferences.Include(x => x.Faculty).Include(x => x.Preference1Subject).SingleAsync();
                Assert.Equal("F1", preference.Faculty.EmployeeCode);
                Assert.Equal("CS101", preference.Preference1Subject?.Code);
            }

            using var workbook = new XLWorkbook();
            var sheet = workbook.Worksheets.Add("Faculty Preferences");
            for (var col = 0; col < ExpectedHeaders.Length; col++) sheet.Cell(1, col + 1).Value = ExpectedHeaders[col];
            sheet.Cell(1, 9).Value = "Unexpected";
            sheet.Cell(2, 2).Value = "F1";
            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            stream.Position = 0;
            await using var db = new AppDbContext(ProjectDatabase.CreateOptions(path));
            var invalid = FacultyPreferenceWorkbook.Validate(db, stream);
            Assert.False(invalid.CanImport);
            Assert.Contains(invalid.Errors, error => error.Contains("no more than 8 columns", StringComparison.Ordinal));
        }
        finally { DeleteDatabase(path); }
    }

    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public async Task ImportRequiresAllFivePreferenceColumnsBeforeClearingRanks(int columnCount)
    {
        var path = DatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(path);
            Guid fourthId, fifthId;
            await using (var setup = new AppDbContext(ProjectDatabase.CreateOptions(path)))
            {
                var faculty = new FacultyEntity { EmployeeCode = "F1", Name = "One" };
                var fourth = new SubjectEntity { Code = "D", Name = "Fourth" };
                var fifth = new SubjectEntity { Code = "E", Name = "Fifth" };
                setup.AddRange(faculty, fourth, fifth);
                await setup.SaveChangesAsync();
                fourthId = fourth.Id;
                fifthId = fifth.Id;
                setup.FacultyPreferences.Add(new FacultyPreferenceEntity
                {
                    FacultyId = faculty.Id, Preference4SubjectId = fourthId, Preference5SubjectId = fifthId
                });
                await setup.SaveChangesAsync();
            }
            await using var db = new AppDbContext(ProjectDatabase.CreateOptions(path));
            using var template = new MemoryStream(FacultyPreferenceWorkbook.GenerateTemplate(db));
            using var workbook = new XLWorkbook(template);
            if (columnCount < 8) workbook.Worksheet("Faculty Preferences").Columns(columnCount + 1, 8).Delete();
            using var input = new MemoryStream();
            workbook.SaveAs(input);
            input.Position = 0;
            var preview = FacultyPreferenceWorkbook.Validate(db, input);
            Assert.Equal(columnCount == 8, preview.CanImport);
            if (columnCount == 8) FacultyPreferenceWorkbook.Apply(db, preview);
            else Assert.Throws<InvalidOperationException>(() => FacultyPreferenceWorkbook.Apply(db, preview));

            await using var verify = new AppDbContext(ProjectDatabase.CreateOptions(path));
            var saved = await verify.FacultyPreferences.SingleAsync();
            Assert.Equal(columnCount == 8 ? (Guid?)null : fourthId, saved.Preference4SubjectId);
            Assert.Equal(columnCount == 8 ? (Guid?)null : fifthId, saved.Preference5SubjectId);
        }
        finally { DeleteDatabase(path); }
    }

    private static async Task<FacultyPreferenceImportPreview> Validate(string path, params (string Code, string Name, string P1, string P2, string P3)[] rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Faculty Preferences");
        for (var col = 0; col < ExpectedHeaders.Length; col++) sheet.Cell(1, col + 1).Value = ExpectedHeaders[col];
        for (var i = 0; i < rows.Length; i++)
        {
            sheet.Cell(i + 2, 1).Value = i + 1;
            sheet.Cell(i + 2, 2).Value = rows[i].Code;
            sheet.Cell(i + 2, 3).Value = rows[i].Name;
            sheet.Cell(i + 2, 4).Value = rows[i].P1;
            sheet.Cell(i + 2, 5).Value = rows[i].P2;
            sheet.Cell(i + 2, 6).Value = rows[i].P3;
        }
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        await using var db = new AppDbContext(ProjectDatabase.CreateOptions(path));
        return FacultyPreferenceWorkbook.Validate(db, stream);
    }

    private static string DatabasePath()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"faculty-preference-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, "test.db");
    }

    private static void DeleteDatabase(string path)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        var directory = Path.GetDirectoryName(path)!;
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }
}

using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace TimetableGenerator.Data;

public static class ProjectDatabase
{
    public static string DefaultDatabasePath
    {
        get
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TimetableGenerator");
            Directory.CreateDirectory(directory);
            return Path.Combine(directory, "timetable.db");
        }
    }

    /// <summary>Creates options for a project-local SQLite database.</summary>
    public static DbContextOptions<AppDbContext> CreateOptions(string databasePath) =>
        new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={databasePath};Foreign Keys=True").Options;

    /// <summary>Creates the database schema. Future schema changes should use EF migrations.</summary>
    public static async Task InitializeAsync(string databasePath, CancellationToken cancellationToken = default)
    {
        await using var db = new AppDbContext(CreateOptions(databasePath));
        await db.Database.EnsureCreatedAsync(cancellationToken);
        await UpgradeLegacySchemaAsync(db, cancellationToken);
    }

    /// <summary>
    /// Upgrades databases created before migrations were introduced. New databases
    /// are already current after EnsureCreated; old databases are upgraded in-place.
    /// </summary>
    private static async Task UpgradeLegacySchemaAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var connection = db.Database.GetDbConnection();
        await connection.OpenAsync(cancellationToken);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA table_info('Branch');";
            var departmentIsRequired = false;
            {
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    if (string.Equals(reader.GetString(1), "DepartmentId", StringComparison.Ordinal) && reader.GetInt64(3) == 1)
                        departmentIsRequired = true;
                }
            }

            if (departmentIsRequired)
            {
                // SQLite requires rebuilding the table to make an existing column nullable.
                await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;", cancellationToken);
                try
                {
                    await db.Database.ExecuteSqlRawAsync("CREATE TABLE \"__BranchUpgrade\" (\"Id\" TEXT NOT NULL CONSTRAINT \"PK_Branch\" PRIMARY KEY, \"Name\" TEXT NOT NULL, \"Code\" TEXT NOT NULL, \"DepartmentId\" TEXT NULL, \"IsActive\" INTEGER NOT NULL DEFAULT 1, CONSTRAINT \"FK_Branch_Department_DepartmentId\" FOREIGN KEY (\"DepartmentId\") REFERENCES \"Department\" (\"Id\") ON DELETE SET NULL);", cancellationToken);
                    await db.Database.ExecuteSqlRawAsync("INSERT INTO \"__BranchUpgrade\" (\"Id\", \"Name\", \"Code\", \"DepartmentId\", \"IsActive\") SELECT \"Id\", \"Name\", \"Code\", \"DepartmentId\", \"IsActive\" FROM \"Branch\";", cancellationToken);
                    await db.Database.ExecuteSqlRawAsync("DROP TABLE \"Branch\";", cancellationToken);
                    await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"__BranchUpgrade\" RENAME TO \"Branch\";", cancellationToken);
                    await db.Database.ExecuteSqlRawAsync("CREATE INDEX \"IX_Branch_DepartmentId\" ON \"Branch\" (\"DepartmentId\");", cancellationToken);
                }
                finally
                {
                    await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = ON;", cancellationToken);
                }
            }

            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS \"LabBatch\" (\"Id\" TEXT NOT NULL CONSTRAINT \"PK_LabBatch\" PRIMARY KEY, \"SectionId\" TEXT NOT NULL, \"Name\" TEXT NOT NULL, \"Capacity\" INTEGER NOT NULL, \"IsActive\" INTEGER NOT NULL, CONSTRAINT \"CK_LabBatch_Capacity\" CHECK (Capacity > 0), CONSTRAINT \"FK_LabBatch_Section_SectionId\" FOREIGN KEY (\"SectionId\") REFERENCES \"Section\" (\"Id\") ON DELETE RESTRICT);", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_LabBatch_SectionId_Name\" ON \"LabBatch\" (\"SectionId\", \"Name\");", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS \"FacultySubjects\" (\"FacultyId\" TEXT NOT NULL, \"SubjectId\" TEXT NOT NULL, CONSTRAINT \"PK_FacultySubjects\" PRIMARY KEY (\"FacultyId\", \"SubjectId\"), CONSTRAINT \"FK_FacultySubjects_Faculty_FacultyId\" FOREIGN KEY (\"FacultyId\") REFERENCES \"Faculty\" (\"Id\") ON DELETE CASCADE, CONSTRAINT \"FK_FacultySubjects_Subjects_SubjectId\" FOREIGN KEY (\"SubjectId\") REFERENCES \"Subjects\" (\"Id\") ON DELETE CASCADE);", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE INDEX IF NOT EXISTS \"IX_FacultySubjects_SubjectId\" ON \"FacultySubjects\" (\"SubjectId\");", cancellationToken);
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Faculty') WHERE name = 'ShortName';";
            var hasFacultyShortNameColumn = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
            if (!hasFacultyShortNameColumn)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Faculty\" ADD COLUMN \"ShortName\" TEXT NULL;", cancellationToken);
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Faculty') WHERE name = 'CabinRoomId';";
            var hasFacultyCabinRoomColumn = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
            if (!hasFacultyCabinRoomColumn)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Faculty\" ADD COLUMN \"CabinRoomId\" TEXT NULL;", cancellationToken);
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Room') WHERE name = 'SpaceType';";
            var hasRoomSpaceTypeColumn = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
            if (!hasRoomSpaceTypeColumn)
            {
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Room\" ADD COLUMN \"SpaceType\" INTEGER NOT NULL DEFAULT 0;", cancellationToken);
                await db.Database.ExecuteSqlRawAsync("UPDATE \"Room\" SET \"SpaceType\" = CASE WHEN \"IsLab\" = 1 THEN 1 ELSE 0 END;", cancellationToken);
            }
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Room') WHERE name = 'PreferredDepartmentId';";
            var hasPreferredDepartmentColumn = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
            if (!hasPreferredDepartmentColumn)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Room\" ADD COLUMN \"PreferredDepartmentId\" TEXT NULL;", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE INDEX IF NOT EXISTS \"IX_Room_PreferredDepartmentId\" ON \"Room\" (\"PreferredDepartmentId\");", cancellationToken);
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Subjects') WHERE name = 'IsActive';";
            var hasSubjectActiveColumn = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
            if (!hasSubjectActiveColumn)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Subjects\" ADD COLUMN \"IsActive\" INTEGER NOT NULL DEFAULT 1;", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS \"ProgramSemesterSubjects\" (\"Id\" TEXT NOT NULL CONSTRAINT \"PK_ProgramSemesterSubjects\" PRIMARY KEY, \"BranchId\" TEXT NOT NULL, \"SemesterId\" TEXT NOT NULL, \"SubjectId\" TEXT NOT NULL, CONSTRAINT \"FK_ProgramSemesterSubjects_Branches_BranchId\" FOREIGN KEY (\"BranchId\") REFERENCES \"Branches\" (\"Id\") ON DELETE RESTRICT, CONSTRAINT \"FK_ProgramSemesterSubjects_Semesters_SemesterId\" FOREIGN KEY (\"SemesterId\") REFERENCES \"Semesters\" (\"Id\") ON DELETE RESTRICT, CONSTRAINT \"FK_ProgramSemesterSubjects_Subjects_SubjectId\" FOREIGN KEY (\"SubjectId\") REFERENCES \"Subjects\" (\"Id\") ON DELETE RESTRICT);", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_ProgramSemesterSubjects_BranchId_SemesterId_SubjectId\" ON \"ProgramSemesterSubjects\" (\"BranchId\", \"SemesterId\", \"SubjectId\");", cancellationToken);
        }
        finally
        {
            await connection.CloseAsync();
        }
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using System.Globalization;
using System.Text.RegularExpressions;

namespace TimetableGenerator.Data;

public static class ProjectDatabase
{
    private static readonly string ApplicationDataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TimetableGenerator");
    private static readonly string ApplicationDatabasePath = Path.Combine(ApplicationDataDirectory, "timetable.db");
    private static readonly SemaphoreSlim InitializationLock = new(1, 1);
    private static readonly HashSet<string> BackedUpDatabasesThisProcess = new(StringComparer.OrdinalIgnoreCase);

    public static string DefaultDatabasePath
    {
        get
        {
            Directory.CreateDirectory(ApplicationDataDirectory);
            return ApplicationDatabasePath;
        }
    }

    /// <summary>Creates options for a project-local SQLite database.</summary>
    public static DbContextOptions<AppDbContext> CreateOptions(string databasePath)
    {
        var fullDatabasePath = Path.GetFullPath(databasePath);
        var directory = Path.GetDirectoryName(fullDatabasePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = fullDatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true
        }.ToString();

        return new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connectionString).Options;
    }

    /// <summary>Creates a new model schema and applies the focused in-place upgrades required by existing databases.</summary>
    public static async Task InitializeAsync(string databasePath, CancellationToken cancellationToken = default)
    {
        var fullDatabasePath = Path.GetFullPath(databasePath);
        await InitializationLock.WaitAsync(cancellationToken);
        try
        {
            var databaseAlreadyHadContents = File.Exists(fullDatabasePath) && new FileInfo(fullDatabasePath).Length > 0;
            await using var db = new AppDbContext(CreateOptions(fullDatabasePath));
            // Keep one physical SQLite connection open for creation, legacy upgrades,
            // and final verification. If a database already exists, take an online
            // SQLite backup before any initializer DDL can change its schema.
            await db.Database.OpenConnectionAsync(cancellationToken);
            try
            {
                if (databaseAlreadyHadContents && !BackedUpDatabasesThisProcess.Contains(fullDatabasePath))
                {
                    await CreateSchemaUpgradeBackupAsync(db, fullDatabasePath, cancellationToken);
                    BackedUpDatabasesThisProcess.Add(fullDatabasePath);
                }
                await db.Database.EnsureCreatedAsync(cancellationToken);
                await UpgradeLegacySchemaAsync(db, cancellationToken);
                await EnsureEstablishedForeignKeysAsync(db, cancellationToken);
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }
        }
        finally
        {
            InitializationLock.Release();
        }
    }

    private static async Task CreateSchemaUpgradeBackupAsync(AppDbContext db, string databasePath, CancellationToken cancellationToken)
    {
        var source = db.Database.GetDbConnection() as SqliteConnection
            ?? throw new InvalidOperationException("SQLite backup requires the configured SQLite connection.");
        var backupPath = $"{databasePath}.schema-backup-{DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture)}.bak";
        var destinationString = new SqliteConnectionStringBuilder
        {
            DataSource = backupPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = false
        }.ToString();
        await using var destination = new SqliteConnection(destinationString);
        await destination.OpenAsync(cancellationToken);
        source.BackupDatabase(destination);
    }

    /// <summary>
    /// Upgrades databases created before migrations were introduced. New databases
    /// are already current after EnsureCreated; old databases are upgraded in-place.
    /// </summary>
    private static async Task UpgradeLegacySchemaAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != System.Data.ConnectionState.Open;
        if (openedHere)
            await connection.OpenAsync(cancellationToken);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Semesters') WHERE name = 'TermStartDate';";
            var hasSemesterTermStartDate = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
            if (!hasSemesterTermStartDate)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Semesters\" ADD COLUMN \"TermStartDate\" TEXT NULL;", cancellationToken);
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Semesters') WHERE name = 'TermEndDate';";
            var hasSemesterTermEndDate = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
            if (!hasSemesterTermEndDate)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Semesters\" ADD COLUMN \"TermEndDate\" TEXT NULL;", cancellationToken);
            command.CommandText = "PRAGMA table_info('Branches');";
            var departmentIsRequired = false;
            var branchesTableExists = false;
            {
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    branchesTableExists = true;
                    if (string.Equals(reader.GetString(1), "DepartmentId", StringComparison.Ordinal) && reader.GetInt64(3) == 1)
                        departmentIsRequired = true;
                }
            }

            if (branchesTableExists)
                await RepairTableForeignKeysAsync(connection, "Branches", [new("DepartmentId", "Departments", "SET NULL")], departmentIsRequired ? "DepartmentId" : null, cancellationToken);

            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS \"LabBatch\" (\"Id\" TEXT NOT NULL CONSTRAINT \"PK_LabBatch\" PRIMARY KEY, \"SectionId\" TEXT NOT NULL, \"Name\" TEXT NOT NULL, \"IsActive\" INTEGER NOT NULL, CONSTRAINT \"FK_LabBatch_Sections_SectionId\" FOREIGN KEY (\"SectionId\") REFERENCES \"Sections\" (\"Id\") ON DELETE RESTRICT);", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_LabBatch_SectionId_Name\" ON \"LabBatch\" (\"SectionId\", \"Name\");", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS \"AcademicDivisions\" (\"Id\" TEXT NOT NULL CONSTRAINT \"PK_AcademicDivisions\" PRIMARY KEY, \"DepartmentId\" TEXT NOT NULL, \"Name\" TEXT NOT NULL, CONSTRAINT \"FK_AcademicDivisions_Departments_DepartmentId\" FOREIGN KEY (\"DepartmentId\") REFERENCES \"Departments\" (\"Id\") ON DELETE RESTRICT);", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_AcademicDivisions_DepartmentId_Name\" ON \"AcademicDivisions\" (\"DepartmentId\", \"Name\");", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS \"AcademicBatches\" (\"Id\" TEXT NOT NULL CONSTRAINT \"PK_AcademicBatches\" PRIMARY KEY, \"DivisionId\" TEXT NOT NULL, \"Name\" TEXT NOT NULL, CONSTRAINT \"FK_AcademicBatches_AcademicDivisions_DivisionId\" FOREIGN KEY (\"DivisionId\") REFERENCES \"AcademicDivisions\" (\"Id\") ON DELETE RESTRICT);", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_AcademicBatches_DivisionId_Name\" ON \"AcademicBatches\" (\"DivisionId\", \"Name\");", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS \"FacultySubjects\" (\"FacultyId\" TEXT NOT NULL, \"SubjectId\" TEXT NOT NULL, CONSTRAINT \"PK_FacultySubjects\" PRIMARY KEY (\"FacultyId\", \"SubjectId\"), CONSTRAINT \"FK_FacultySubjects_Faculty_FacultyId\" FOREIGN KEY (\"FacultyId\") REFERENCES \"Faculty\" (\"Id\") ON DELETE CASCADE, CONSTRAINT \"FK_FacultySubjects_Subjects_SubjectId\" FOREIGN KEY (\"SubjectId\") REFERENCES \"Subjects\" (\"Id\") ON DELETE CASCADE);", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS \"FacultyPreferences\" (\"FacultyId\" TEXT NOT NULL CONSTRAINT \"PK_FacultyPreferences\" PRIMARY KEY, \"Preference1SubjectId\" TEXT NULL, \"Preference2SubjectId\" TEXT NULL, \"Preference3SubjectId\" TEXT NULL, \"Preference4SubjectId\" TEXT NULL, \"Preference5SubjectId\" TEXT NULL, CONSTRAINT \"FK_FacultyPreferences_Faculty_FacultyId\" FOREIGN KEY (\"FacultyId\") REFERENCES \"Faculty\" (\"Id\") ON DELETE CASCADE, CONSTRAINT \"FK_FacultyPreferences_Subjects_Preference1SubjectId\" FOREIGN KEY (\"Preference1SubjectId\") REFERENCES \"Subjects\" (\"Id\") ON DELETE SET NULL, CONSTRAINT \"FK_FacultyPreferences_Subjects_Preference2SubjectId\" FOREIGN KEY (\"Preference2SubjectId\") REFERENCES \"Subjects\" (\"Id\") ON DELETE SET NULL, CONSTRAINT \"FK_FacultyPreferences_Subjects_Preference3SubjectId\" FOREIGN KEY (\"Preference3SubjectId\") REFERENCES \"Subjects\" (\"Id\") ON DELETE SET NULL, CONSTRAINT \"FK_FacultyPreferences_Subjects_Preference4SubjectId\" FOREIGN KEY (\"Preference4SubjectId\") REFERENCES \"Subjects\" (\"Id\") ON DELETE SET NULL, CONSTRAINT \"FK_FacultyPreferences_Subjects_Preference5SubjectId\" FOREIGN KEY (\"Preference5SubjectId\") REFERENCES \"Subjects\" (\"Id\") ON DELETE SET NULL);", cancellationToken);
            foreach (var column in new[] { "Preference4SubjectId", "Preference5SubjectId" })
            {
                command.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('FacultyPreferences') WHERE name = '{column}';";
                var hasPreferenceColumn = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
                if (!hasPreferenceColumn)
                    await ExecuteCommandAsync(connection, $"ALTER TABLE \"FacultyPreferences\" ADD COLUMN \"{column}\" TEXT NULL REFERENCES \"Subjects\" (\"Id\") ON DELETE SET NULL;", cancellationToken);
            }
            await db.Database.ExecuteSqlRawAsync("CREATE INDEX IF NOT EXISTS \"IX_FacultySubjects_SubjectId\" ON \"FacultySubjects\" (\"SubjectId\");", cancellationToken);
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Faculty') WHERE name = 'ShortName';";
            var hasFacultyShortNameColumn = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
            if (!hasFacultyShortNameColumn)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Faculty\" ADD COLUMN \"ShortName\" TEXT NULL;", cancellationToken);
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Faculty') WHERE name = 'CabinRoomId';";
            var hasFacultyCabinRoomColumn = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
            if (!hasFacultyCabinRoomColumn)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Faculty\" ADD COLUMN \"CabinRoomId\" TEXT NULL;", cancellationToken);
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Room';";
            var roomTableExists = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
            if (!roomTableExists)
            {
                await db.Database.ExecuteSqlRawAsync("CREATE TABLE \"Room\" (\"Id\" TEXT NOT NULL CONSTRAINT \"PK_Room\" PRIMARY KEY, \"Name\" TEXT NOT NULL, \"BuildingId\" TEXT NOT NULL, \"Type\" INTEGER NOT NULL, \"CabinCapacity\" INTEGER NOT NULL, \"IsLab\" INTEGER NOT NULL, \"SpaceType\" INTEGER NOT NULL, \"PreferredDepartmentId\" TEXT NULL, \"IsActive\" INTEGER NOT NULL DEFAULT 1, \"AllowCombinedLab\" INTEGER NOT NULL, CONSTRAINT \"CK_Room_CabinCapacity\" CHECK (CabinCapacity > 0), CONSTRAINT \"FK_Room_Buildings_BuildingId\" FOREIGN KEY (\"BuildingId\") REFERENCES \"Buildings\" (\"Id\") ON DELETE CASCADE, CONSTRAINT \"FK_Room_Departments_PreferredDepartmentId\" FOREIGN KEY (\"PreferredDepartmentId\") REFERENCES \"Departments\" (\"Id\") ON DELETE SET NULL);", cancellationToken);
                await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX \"IX_Room_Name\" ON \"Room\" (\"Name\");", cancellationToken);
                await db.Database.ExecuteSqlRawAsync("CREATE INDEX \"IX_Room_BuildingId\" ON \"Room\" (\"BuildingId\");", cancellationToken);
                await db.Database.ExecuteSqlRawAsync("CREATE INDEX \"IX_Room_PreferredDepartmentId\" ON \"Room\" (\"PreferredDepartmentId\");", cancellationToken);
            }
            else
            {
                command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Room') WHERE name = 'SpaceType';";
                var hasRoomSpaceTypeColumn = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
                if (!hasRoomSpaceTypeColumn)
                {
                    await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Room\" ADD COLUMN \"SpaceType\" INTEGER NOT NULL DEFAULT 0;", cancellationToken);
                    await db.Database.ExecuteSqlRawAsync("UPDATE \"Room\" SET \"SpaceType\" = CASE WHEN \"IsLab\" = 1 THEN 1 ELSE 0 END;", cancellationToken);
                }
                command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Room') WHERE name = 'PreferredDepartmentId';";
                var hasRoomPreferredDepartmentColumn = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
                if (!hasRoomPreferredDepartmentColumn)
                    await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Room\" ADD COLUMN \"PreferredDepartmentId\" TEXT NULL;", cancellationToken);
            }
            // A cabin and a teaching space may share a displayed number (for example,
            // faculty cabin 8113 and lab 8113). Keep numbers unique within each type.
            await db.Database.ExecuteSqlRawAsync("DROP INDEX IF EXISTS \"IX_Room_Name\";", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Room_Name_SpaceType\" ON \"Room\" (\"Name\", \"SpaceType\");", cancellationToken);
            // The final schema check rebuilds only tables whose stored constraints
            // point at the wrong established table names.
            await db.Database.ExecuteSqlRawAsync("CREATE INDEX IF NOT EXISTS \"IX_Room_PreferredDepartmentId\" ON \"Room\" (\"PreferredDepartmentId\");", cancellationToken);
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Subjects') WHERE name = 'IsActive';";
            var hasSubjectActiveColumn = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
            if (!hasSubjectActiveColumn)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Subjects\" ADD COLUMN \"IsActive\" INTEGER NOT NULL DEFAULT 1;", cancellationToken);
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Subjects') WHERE name = 'OfficialSemesterNumber';";
            var hasOfficialSemesterColumn = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
            if (!hasOfficialSemesterColumn)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Subjects\" ADD COLUMN \"OfficialSemesterNumber\" INTEGER NULL;", cancellationToken);
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Subjects') WHERE name = 'ShortForm';";
            var hasSubjectShortFormColumn = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
            if (!hasSubjectShortFormColumn)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Subjects\" ADD COLUMN \"ShortForm\" TEXT NOT NULL DEFAULT '';", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS \"ProgramSemesterSubjects\" (\"Id\" TEXT NOT NULL CONSTRAINT \"PK_ProgramSemesterSubjects\" PRIMARY KEY, \"BranchId\" TEXT NOT NULL, \"SemesterId\" TEXT NOT NULL, \"SubjectId\" TEXT NOT NULL, CONSTRAINT \"FK_ProgramSemesterSubjects_Branches_BranchId\" FOREIGN KEY (\"BranchId\") REFERENCES \"Branches\" (\"Id\") ON DELETE RESTRICT, CONSTRAINT \"FK_ProgramSemesterSubjects_Semesters_SemesterId\" FOREIGN KEY (\"SemesterId\") REFERENCES \"Semesters\" (\"Id\") ON DELETE RESTRICT, CONSTRAINT \"FK_ProgramSemesterSubjects_Subjects_SubjectId\" FOREIGN KEY (\"SubjectId\") REFERENCES \"Subjects\" (\"Id\") ON DELETE RESTRICT);", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_ProgramSemesterSubjects_BranchId_SemesterId_SubjectId\" ON \"ProgramSemesterSubjects\" (\"BranchId\", \"SemesterId\", \"SubjectId\");", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS \"DepartmentLabZonePreference\" (\"Id\" TEXT NOT NULL CONSTRAINT \"PK_DepartmentLabZonePreference\" PRIMARY KEY, \"DepartmentId\" TEXT NOT NULL, \"ZonePrefix\" TEXT NOT NULL, CONSTRAINT \"FK_DepartmentLabZonePreference_Departments_DepartmentId\" FOREIGN KEY (\"DepartmentId\") REFERENCES \"Departments\" (\"Id\") ON DELETE RESTRICT);", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_DepartmentLabZonePreference_DepartmentId\" ON \"DepartmentLabZonePreference\" (\"DepartmentId\");", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS \"SectionLectureRoomPreference\" (\"Id\" TEXT NOT NULL CONSTRAINT \"PK_SectionLectureRoomPreference\" PRIMARY KEY, \"DepartmentId\" TEXT NOT NULL, \"SemesterId\" TEXT NOT NULL, \"SectionId\" TEXT NOT NULL, \"RoomId\" TEXT NOT NULL, CONSTRAINT \"FK_SectionLectureRoomPreference_Departments_DepartmentId\" FOREIGN KEY (\"DepartmentId\") REFERENCES \"Departments\" (\"Id\") ON DELETE RESTRICT, CONSTRAINT \"FK_SectionLectureRoomPreference_Semesters_SemesterId\" FOREIGN KEY (\"SemesterId\") REFERENCES \"Semesters\" (\"Id\") ON DELETE RESTRICT, CONSTRAINT \"FK_SectionLectureRoomPreference_Sections_SectionId\" FOREIGN KEY (\"SectionId\") REFERENCES \"Sections\" (\"Id\") ON DELETE RESTRICT, CONSTRAINT \"FK_SectionLectureRoomPreference_Room_RoomId\" FOREIGN KEY (\"RoomId\") REFERENCES \"Room\" (\"Id\") ON DELETE RESTRICT);", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_SectionLectureRoomPreference_DepartmentId_SemesterId_SectionId\" ON \"SectionLectureRoomPreference\" (\"DepartmentId\", \"SemesterId\", \"SectionId\");", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE INDEX IF NOT EXISTS \"IX_SectionLectureRoomPreference_RoomId\" ON \"SectionLectureRoomPreference\" (\"RoomId\");", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE INDEX IF NOT EXISTS \"IX_SectionLectureRoomPreference_SectionId\" ON \"SectionLectureRoomPreference\" (\"SectionId\");", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE INDEX IF NOT EXISTS \"IX_SectionLectureRoomPreference_SemesterId\" ON \"SectionLectureRoomPreference\" (\"SemesterId\");", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS \"TimeSlotRules\" (\"Id\" TEXT NOT NULL CONSTRAINT \"PK_TimeSlotRules\" PRIMARY KEY, \"TimePeriodId\" TEXT NOT NULL, \"FacultyId\" TEXT NULL, \"BranchId\" TEXT NULL, \"SemesterId\" TEXT NULL, \"SectionId\" TEXT NULL, \"SubjectId\" TEXT NULL, \"IsNoTeaching\" INTEGER NOT NULL, \"IsLocked\" INTEGER NOT NULL, \"PreviousAvailabilityType\" INTEGER NULL, CONSTRAINT \"FK_TimeSlotRules_TimePeriods_TimePeriodId\" FOREIGN KEY (\"TimePeriodId\") REFERENCES \"TimePeriods\" (\"Id\") ON DELETE CASCADE, CONSTRAINT \"FK_TimeSlotRules_Faculty_FacultyId\" FOREIGN KEY (\"FacultyId\") REFERENCES \"Faculty\" (\"Id\") ON DELETE CASCADE, CONSTRAINT \"FK_TimeSlotRules_Branches_BranchId\" FOREIGN KEY (\"BranchId\") REFERENCES \"Branches\" (\"Id\") ON DELETE SET NULL, CONSTRAINT \"FK_TimeSlotRules_Semesters_SemesterId\" FOREIGN KEY (\"SemesterId\") REFERENCES \"Semesters\" (\"Id\") ON DELETE SET NULL, CONSTRAINT \"FK_TimeSlotRules_Sections_SectionId\" FOREIGN KEY (\"SectionId\") REFERENCES \"Sections\" (\"Id\") ON DELETE SET NULL, CONSTRAINT \"FK_TimeSlotRules_Subjects_SubjectId\" FOREIGN KEY (\"SubjectId\") REFERENCES \"Subjects\" (\"Id\") ON DELETE SET NULL);", cancellationToken);
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('TimetableEntries') WHERE name = 'FacultyOverrideId';";
            var hasFacultyOverrideColumn = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
            if (!hasFacultyOverrideColumn)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"TimetableEntries\" ADD COLUMN \"FacultyOverrideId\" TEXT NULL;", cancellationToken);
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('TimetableEntries') WHERE name = 'BatchNamesJson';";
            var hasBatchNamesColumn = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
            if (!hasBatchNamesColumn)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"TimetableEntries\" ADD COLUMN \"BatchNamesJson\" TEXT NULL;", cancellationToken);
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('CourseOfferings') WHERE name = 'SecondFacultyId';";
            var hasSecondFacultyColumn = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) > 0;
            if (!hasSecondFacultyColumn)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"CourseOfferings\" ADD COLUMN \"SecondFacultyId\" TEXT NULL REFERENCES \"Faculty\" (\"Id\") ON DELETE RESTRICT;", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE INDEX IF NOT EXISTS \"IX_CourseOfferings_SecondFacultyId\" ON \"CourseOfferings\" (\"SecondFacultyId\");", cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE INDEX IF NOT EXISTS \"IX_TimeSlotRules_TimePeriodId_FacultyId\" ON \"TimeSlotRules\" (\"TimePeriodId\", \"FacultyId\");", cancellationToken);
            await RemoveRetiredCapacityColumnsAsync(connection, cancellationToken);
        }
        finally
        {
            if (openedHere)
                await connection.CloseAsync();
        }
    }

    /// <summary>
    /// Ensures stored FK constraints agree with the physical table names in the EF
    /// model. SQLite persists principal table names in each CREATE TABLE statement,
    /// so correcting one requires an in-place rebuild on this same connection.
    /// </summary>
    private static async Task EnsureEstablishedForeignKeysAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var connection = db.Database.GetDbConnection();
        await RepairTableForeignKeysAsync(connection, "FacultyPreferences", [
            new("FacultyId", "Faculty", "CASCADE"),
            new("Preference1SubjectId", "Subjects", "SET NULL"),
            new("Preference2SubjectId", "Subjects", "SET NULL"),
            new("Preference3SubjectId", "Subjects", "SET NULL"),
            new("Preference4SubjectId", "Subjects", "SET NULL"),
            new("Preference5SubjectId", "Subjects", "SET NULL")
        ], null, cancellationToken);
        await RepairTableForeignKeysAsync(connection, "Room", [
            new("BuildingId", "Buildings", "CASCADE"),
            new("PreferredDepartmentId", "Departments", "SET NULL")
        ], null, cancellationToken);
        await RepairTableForeignKeysAsync(connection, "LabBatch", [new("SectionId", "Sections", "RESTRICT")], null, cancellationToken);
        await RepairTableForeignKeysAsync(connection, "DepartmentLabZonePreference", [new("DepartmentId", "Departments", "RESTRICT")], null, cancellationToken);
        await RepairTableForeignKeysAsync(connection, "SectionLectureRoomPreference", [
            new("DepartmentId", "Departments", "RESTRICT"),
            new("SemesterId", "Semesters", "RESTRICT"),
            new("SectionId", "Sections", "RESTRICT"),
            new("RoomId", "Room", "RESTRICT")
        ], null, cancellationToken);
        await RepairTableForeignKeysAsync(connection, "TimetableEntries", [new("RoomId", "Room", "RESTRICT"), new("FacultyOverrideId", "Faculty", "SET NULL")], null, cancellationToken);
        await RepairTableForeignKeysAsync(connection, "TimeSlotRules", [
            new("TimePeriodId", "TimePeriods", "CASCADE"),
            new("FacultyId", "Faculty", "CASCADE"),
            new("BranchId", "Branches", "SET NULL"),
            new("SemesterId", "Semesters", "SET NULL"),
            new("SectionId", "Sections", "SET NULL"),
            new("SubjectId", "Subjects", "SET NULL")
        ], "FacultyId", cancellationToken);
    }

    private sealed record ExpectedForeignKey(string Column, string PrincipalTable, string OnDelete);

    private static async Task RemoveRetiredCapacityColumnsAsync(System.Data.Common.DbConnection connection, CancellationToken cancellationToken)
    {
        await RebuildTableAsync(connection, "Sections", ["Capacity"],
            ["Id", "Name", "SemesterId", "IsActive"],
            temporaryTable => $"CREATE TABLE {QuoteIdentifier(temporaryTable)} (" +
                "\"Id\" TEXT NOT NULL CONSTRAINT \"PK_Sections\" PRIMARY KEY, " +
                "\"Name\" TEXT NOT NULL, \"SemesterId\" TEXT NOT NULL, " +
                "\"IsActive\" INTEGER NOT NULL DEFAULT 1, " +
                "CONSTRAINT \"FK_Sections_Semesters_SemesterId\" FOREIGN KEY (\"SemesterId\") REFERENCES \"Semesters\" (\"Id\") ON DELETE RESTRICT);",
            new Dictionary<string, string> { ["IsActive"] = "1" }, cancellationToken);

        await RebuildTableAsync(connection, "LabBatch", ["Capacity"],
            ["Id", "SectionId", "Name", "IsActive"],
            temporaryTable => $"CREATE TABLE {QuoteIdentifier(temporaryTable)} (" +
                "\"Id\" TEXT NOT NULL CONSTRAINT \"PK_LabBatch\" PRIMARY KEY, " +
                "\"SectionId\" TEXT NOT NULL, \"Name\" TEXT NOT NULL, \"IsActive\" INTEGER NOT NULL, " +
                "CONSTRAINT \"FK_LabBatch_Sections_SectionId\" FOREIGN KEY (\"SectionId\") REFERENCES \"Sections\" (\"Id\") ON DELETE RESTRICT);",
            new Dictionary<string, string> { ["IsActive"] = "1" }, cancellationToken);

        await RebuildTableAsync(connection, "Room", ["Capacity", "MaximumCombinedStudents"],
            ["Id", "Name", "BuildingId", "Type", "CabinCapacity", "IsLab", "SpaceType", "PreferredDepartmentId", "IsActive", "AllowCombinedLab"],
            temporaryTable => $"CREATE TABLE {QuoteIdentifier(temporaryTable)} (" +
                "\"Id\" TEXT NOT NULL CONSTRAINT \"PK_Room\" PRIMARY KEY, " +
                "\"Name\" TEXT NOT NULL, \"BuildingId\" TEXT NOT NULL, \"Type\" INTEGER NOT NULL, " +
                "\"CabinCapacity\" INTEGER NOT NULL, \"IsLab\" INTEGER NOT NULL, \"SpaceType\" INTEGER NOT NULL, " +
                "\"PreferredDepartmentId\" TEXT NULL, \"IsActive\" INTEGER NOT NULL DEFAULT 1, " +
                "\"AllowCombinedLab\" INTEGER NOT NULL, " +
                "CONSTRAINT \"CK_Room_CabinCapacity\" CHECK (CabinCapacity > 0), " +
                "CONSTRAINT \"FK_Room_Buildings_BuildingId\" FOREIGN KEY (\"BuildingId\") REFERENCES \"Buildings\" (\"Id\") ON DELETE CASCADE, " +
                "CONSTRAINT \"FK_Room_Departments_PreferredDepartmentId\" FOREIGN KEY (\"PreferredDepartmentId\") REFERENCES \"Departments\" (\"Id\") ON DELETE SET NULL);",
            new Dictionary<string, string>
            {
                ["CabinCapacity"] = "1",
                ["IsActive"] = "1",
                ["AllowCombinedLab"] = "0"
            }, cancellationToken);
    }

    private static async Task RebuildTableAsync(
        System.Data.Common.DbConnection connection,
        string table,
        IReadOnlyCollection<string> retiredColumns,
        IReadOnlyList<string> targetColumns,
        Func<string, string> createTableSql,
        Dictionary<string, string> fallbackExpressions,
        CancellationToken cancellationToken)
    {
        var quotedTable = QuoteIdentifier(table);
        var sourceColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var columnsCommand = connection.CreateCommand())
        {
            columnsCommand.CommandText = $"PRAGMA table_info({quotedTable});";
            await using var reader = await columnsCommand.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) sourceColumns.Add(reader.GetString(1));
        }
        if (sourceColumns.Count == 0 ||
            !retiredColumns.Any(sourceColumns.Contains) && targetColumns.All(sourceColumns.Contains)) return;

        var indexesAndTriggers = new List<string>();
        await using (var objectsCommand = connection.CreateCommand())
        {
            objectsCommand.CommandText = "SELECT sql FROM sqlite_master WHERE tbl_name = $table AND type IN ('index', 'trigger') AND sql IS NOT NULL ORDER BY type, name;";
            var parameter = objectsCommand.CreateParameter();
            parameter.ParameterName = "$table";
            parameter.Value = table;
            objectsCommand.Parameters.Add(parameter);
            await using var reader = await objectsCommand.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) indexesAndTriggers.Add(reader.GetString(0));
        }

        var temporaryTable = $"__CapacityCleanup_{table}_{Guid.NewGuid():N}";
        var selectExpressions = targetColumns.Select(column =>
        {
            if (sourceColumns.Contains(column)) return QuoteIdentifier(column);
            if (column == "CabinCapacity" && sourceColumns.Contains("Capacity"))
                return "CASE WHEN \"SpaceType\" = 2 THEN \"Capacity\" ELSE 1 END";
            if (fallbackExpressions.TryGetValue(column, out var expression)) return expression;
            throw new InvalidOperationException($"Cannot preserve {table}.{column} while removing obsolete capacity fields.");
        }).ToArray();

        await ExecuteCommandAsync(connection, "PRAGMA foreign_keys = OFF;", cancellationToken);
        try
        {
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await ExecuteCommandAsync(connection, createTableSql(temporaryTable), cancellationToken, transaction);
            await ExecuteCommandAsync(connection,
                $"INSERT INTO {QuoteIdentifier(temporaryTable)} ({string.Join(", ", targetColumns.Select(QuoteIdentifier))}) " +
                $"SELECT {string.Join(", ", selectExpressions)} FROM {quotedTable};",
                cancellationToken, transaction);
            await ExecuteCommandAsync(connection, $"DROP TABLE {quotedTable};", cancellationToken, transaction);
            await ExecuteCommandAsync(connection, $"ALTER TABLE {QuoteIdentifier(temporaryTable)} RENAME TO {quotedTable};", cancellationToken, transaction);
            foreach (var sql in indexesAndTriggers)
                await ExecuteCommandAsync(connection, sql, cancellationToken, transaction);
            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            await ExecuteCommandAsync(connection, "PRAGMA foreign_keys = ON;", cancellationToken);
        }
    }

    private static async Task RepairTableForeignKeysAsync(
        System.Data.Common.DbConnection connection,
        string table,
        IReadOnlyList<ExpectedForeignKey> expectedForeignKeys,
        string? nullableColumn,
        CancellationToken cancellationToken)
    {
        var quotedTable = QuoteIdentifier(table);
        await using var check = connection.CreateCommand();
        check.CommandText = "SELECT sql FROM sqlite_master WHERE type = 'table' AND name = $table;";
        var parameter = check.CreateParameter();
        parameter.ParameterName = "$table";
        parameter.Value = table;
        check.Parameters.Add(parameter);
        var originalCreateSql = await check.ExecuteScalarAsync(cancellationToken) as string;
        if (originalCreateSql is null)
            return;

        var foreignKeys = new List<(string Column, string PrincipalTable, string PrincipalColumn, string OnDelete)>();
        await using (var fkCommand = connection.CreateCommand())
        {
            fkCommand.CommandText = $"PRAGMA foreign_key_list({quotedTable});";
            await using var reader = await fkCommand.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                foreignKeys.Add((reader.GetString(3), reader.GetString(2), reader.GetString(4), reader.GetString(6)));
        }

        var columns = new List<(string Name, bool NotNull)>();
        await using (var columnCommand = connection.CreateCommand())
        {
            columnCommand.CommandText = $"PRAGMA table_info({quotedTable});";
            await using var reader = await columnCommand.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                columns.Add((reader.GetString(1), reader.GetInt64(3) == 1));
        }

        var rebuild = nullableColumn is not null && columns.Any(x => x.Name == nullableColumn && x.NotNull);
        foreach (var expected in expectedForeignKeys)
        {
            if (!columns.Any(x => x.Name == expected.Column))
                throw new InvalidOperationException($"Table {table} is missing required column {expected.Column}.");
            if (!foreignKeys.Any(x => x.Column == expected.Column && x.PrincipalTable == expected.PrincipalTable && x.PrincipalColumn == "Id" && x.OnDelete.Equals(expected.OnDelete, StringComparison.OrdinalIgnoreCase)))
                rebuild = true;
        }
        if (!rebuild)
            return;

        var indexesAndTriggers = new List<(string Type, string Sql)>();
        await using (var objectsCommand = connection.CreateCommand())
        {
            objectsCommand.CommandText = "SELECT type, sql FROM sqlite_master WHERE tbl_name = $table AND type IN ('index', 'trigger') AND sql IS NOT NULL ORDER BY type, name;";
            var objectsParameter = objectsCommand.CreateParameter();
            objectsParameter.ParameterName = "$table";
            objectsParameter.Value = table;
            objectsCommand.Parameters.Add(objectsParameter);
            await using var reader = await objectsCommand.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                indexesAndTriggers.Add((reader.GetString(0), reader.GetString(1)));
        }

        var temporaryTable = $"__SchemaUpgrade_{Guid.NewGuid():N}";
        var rewrittenCreateSql = Regex.Replace(originalCreateSql,
            $@"^CREATE\s+TABLE\s+(?:IF\s+NOT\s+EXISTS\s+)?{Regex.Escape(quotedTable)}",
            $"CREATE TABLE {QuoteIdentifier(temporaryTable)}",
            RegexOptions.IgnoreCase);

        foreach (var expected in expectedForeignKeys)
        {
            var fkPattern = $@"(FOREIGN\s+KEY\s*\(\s*{Regex.Escape(QuoteIdentifier(expected.Column))}\s*\)\s*REFERENCES\s*)""[^""]+""";
            rewrittenCreateSql = Regex.Replace(rewrittenCreateSql, fkPattern, $"$1{QuoteIdentifier(expected.PrincipalTable)}", RegexOptions.IgnoreCase);
            var actionPattern = $@"(FOREIGN\s+KEY\s*\(\s*{Regex.Escape(QuoteIdentifier(expected.Column))}\s*\)[^,)]*\)[^,]*?ON\s+DELETE\s+)(CASCADE|RESTRICT|SET\s+NULL|NO\s+ACTION|SET\s+DEFAULT)";
            rewrittenCreateSql = Regex.Replace(rewrittenCreateSql, actionPattern, $"$1{expected.OnDelete}", RegexOptions.IgnoreCase);

            if (!foreignKeys.Any(x => x.Column == expected.Column))
            {
                var constraintName = QuoteIdentifier($"FK_{table}_{expected.PrincipalTable}_{expected.Column}");
                var constraint = $", CONSTRAINT {constraintName} FOREIGN KEY ({QuoteIdentifier(expected.Column)}) REFERENCES {QuoteIdentifier(expected.PrincipalTable)} (\"Id\") ON DELETE {expected.OnDelete}";
                var lastParen = rewrittenCreateSql.LastIndexOf(')');
                if (lastParen < 0)
                    throw new InvalidOperationException($"Could not safely extend the CREATE TABLE statement for {table}.");
                rewrittenCreateSql = rewrittenCreateSql.Insert(lastParen, constraint);
            }
        }

        if (nullableColumn is not null)
        {
            var nullablePattern = $@"{Regex.Escape(QuoteIdentifier(nullableColumn))}(\s+\w+)\s+NOT\s+NULL";
            rewrittenCreateSql = Regex.Replace(rewrittenCreateSql, nullablePattern, $"{QuoteIdentifier(nullableColumn)}$1 NULL", RegexOptions.IgnoreCase);
        }

        var columnList = string.Join(", ", columns.Select(x => QuoteIdentifier(x.Name)));
        await ExecuteCommandAsync(connection, "PRAGMA foreign_keys = OFF;", cancellationToken);
        try
        {
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await ExecuteCommandAsync(connection, rewrittenCreateSql, cancellationToken, transaction);
            await ExecuteCommandAsync(connection, $"INSERT INTO {QuoteIdentifier(temporaryTable)} ({columnList}) SELECT {columnList} FROM {quotedTable};", cancellationToken, transaction);
            await ExecuteCommandAsync(connection, $"DROP TABLE {quotedTable};", cancellationToken, transaction);
            await ExecuteCommandAsync(connection, $"ALTER TABLE {QuoteIdentifier(temporaryTable)} RENAME TO {QuoteIdentifier(table)};", cancellationToken, transaction);
            foreach (var (_, sql) in indexesAndTriggers)
                await ExecuteCommandAsync(connection, sql, cancellationToken, transaction);
            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            await ExecuteCommandAsync(connection, "PRAGMA foreign_keys = ON;", cancellationToken);
        }

        await using var verifyCommand = connection.CreateCommand();
        verifyCommand.CommandText = $"PRAGMA foreign_key_list({quotedTable});";
        await using var verifyReader = await verifyCommand.ExecuteReaderAsync(cancellationToken);
        var verified = new HashSet<string>(StringComparer.Ordinal);
        while (await verifyReader.ReadAsync(cancellationToken))
            verified.Add($"{verifyReader.GetString(3)}|{verifyReader.GetString(2)}|{verifyReader.GetString(4)}|{verifyReader.GetString(6)}");
        foreach (var expected in expectedForeignKeys)
            if (!verified.Contains($"{expected.Column}|{expected.PrincipalTable}|Id|{expected.OnDelete}"))
                throw new InvalidOperationException($"Foreign key {table}.{expected.Column} was not upgraded to reference {expected.PrincipalTable}(Id).");
    }

    private static async Task ExecuteCommandAsync(System.Data.Common.DbConnection connection, string sql, CancellationToken cancellationToken, System.Data.Common.DbTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string QuoteIdentifier(string identifier) => $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}

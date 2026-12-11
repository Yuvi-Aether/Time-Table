using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using System.Globalization;
using TimetableGenerator.App;
using TimetableGenerator.Data;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class RoomSchemaAndSavingTests
{
    [Fact]
    public void ModelMapsRoomAndDepartmentPreferencesToEstablishedTables()
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(Path.Combine(Path.GetTempPath(), $"room-model-{Guid.NewGuid():N}.db")));
        var model = db.Model;

        Assert.Equal("Departments", model.FindEntityType(typeof(DepartmentEntity))!.GetTableName());
        Assert.Equal("Buildings", model.FindEntityType(typeof(BuildingEntity))!.GetTableName());
        Assert.Equal("Room", model.FindEntityType(typeof(RoomEntity))!.GetTableName());
        Assert.Equal("SectionLectureRoomPreference", model.FindEntityType(typeof(SectionLectureRoomPreferenceEntity))!.GetTableName());
        Assert.Equal("DepartmentLabZonePreference", model.FindEntityType(typeof(DepartmentLabZonePreferenceEntity))!.GetTableName());

        AssertPrincipalTable<RoomEntity>(db, nameof(RoomEntity.PreferredDepartmentId), "Departments");
        AssertPrincipalTable<RoomEntity>(db, nameof(RoomEntity.BuildingId), "Buildings");
        AssertPrincipalTable<DepartmentLabZonePreferenceEntity>(db, nameof(DepartmentLabZonePreferenceEntity.DepartmentId), "Departments");
        AssertPrincipalTable<SectionLectureRoomPreferenceEntity>(db, nameof(SectionLectureRoomPreferenceEntity.DepartmentId), "Departments");
        AssertPrincipalTable<SectionLectureRoomPreferenceEntity>(db, nameof(SectionLectureRoomPreferenceEntity.SemesterId), "Semesters");
        AssertPrincipalTable<SectionLectureRoomPreferenceEntity>(db, nameof(SectionLectureRoomPreferenceEntity.SectionId), "Sections");
        AssertPrincipalTable<SectionLectureRoomPreferenceEntity>(db, nameof(SectionLectureRoomPreferenceEntity.RoomId), "Room");
    }

    [Fact]
    public async Task InitializationIsIdempotentAndKeepsCorrectForeignKeys()
    {
        var databasePath = TemporaryDatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(databasePath);
            var firstSchema = await ReadRelevantForeignKeysAsync(databasePath);
            await ProjectDatabase.InitializeAsync(databasePath);
            var secondSchema = await ReadRelevantForeignKeysAsync(databasePath);

            Assert.Equal(firstSchema, secondSchema);
            Assert.Single(Directory.EnumerateFiles(Path.GetDirectoryName(databasePath)!, Path.GetFileName(databasePath) + ".schema-backup-*"));
            Assert.Contains("Room|PreferredDepartmentId|Departments|SET NULL", secondSchema);
            Assert.Contains("Room|BuildingId|Buildings|CASCADE", secondSchema);
            Assert.Contains("DepartmentLabZonePreference|DepartmentId|Departments|RESTRICT", secondSchema);
            Assert.Contains("SectionLectureRoomPreference|DepartmentId|Departments|RESTRICT", secondSchema);
            Assert.Contains("SectionLectureRoomPreference|SemesterId|Semesters|RESTRICT", secondSchema);
            Assert.Contains("SectionLectureRoomPreference|SectionId|Sections|RESTRICT", secondSchema);
            Assert.DoesNotContain("|Department|", secondSchema);
            Assert.DoesNotContain("|Section|", secondSchema);
            Assert.DoesNotContain("|Semester|", secondSchema);
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    [Fact]
    public async Task InitializationRepairsLegacyForeignKeysAndPreservesRowsAndIndexes()
    {
        var databasePath = TemporaryDatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(databasePath);
            Guid roomId;
            Guid departmentId;
            await using (var db = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
            {
                var department = new DepartmentEntity { Name = "Computer Science", Code = "CSE" };
                var building = new BuildingEntity { Name = "Main", Code = "MAIN" };
                var year = new AcademicYearEntity { Name = "2026-27", IsActive = true };
                var branch = new BranchEntity { Name = "CSE", Code = "CSE", Department = department };
                var room = new RoomEntity { Name = "A-101", Building = building, PreferredDepartment = department, };
                var semester = new SemesterEntity { Name = "Semester 1", Number = 1, Branch = branch, AcademicYear = year };
                var section = new SectionEntity { Name = "CSE-A", Semester = semester };
                db.AddRange(department, building, year, branch, room, semester, section);
                await db.SaveChangesAsync();
                db.DepartmentLabZonePreferences.Add(new DepartmentLabZonePreferenceEntity { DepartmentId = department.Id, ZonePrefix = "A" });
                db.SectionLectureRoomPreferences.Add(new SectionLectureRoomPreferenceEntity
                {
                    DepartmentId = department.Id,
                    SemesterId = semester.Id,
                    SectionId = section.Id,
                    RoomId = room.Id
                });
                await db.SaveChangesAsync();
                roomId = room.Id;
                departmentId = department.Id;
            }

            await RewriteForeignKeyTargetsAsync(databasePath, "Room", new Dictionary<string, string>
            {
                ["Departments"] = "Department",
                ["Buildings"] = "Building"
            });
            await RewriteForeignKeyTargetsAsync(databasePath, "DepartmentLabZonePreference", new Dictionary<string, string>
            {
                ["Departments"] = "Department"
            });
            await RewriteForeignKeyTargetsAsync(databasePath, "SectionLectureRoomPreference", new Dictionary<string, string>
            {
                ["Departments"] = "Department",
                ["Semesters"] = "Semester",
                ["Sections"] = "Section"
            });

            await ProjectDatabase.InitializeAsync(databasePath);

            await using var verify = new AppDbContext(ProjectDatabase.CreateOptions(databasePath));
            var persistedRoom = await verify.Rooms.AsNoTracking().SingleAsync(x => x.Id == roomId);
            Assert.Equal(departmentId, persistedRoom.PreferredDepartmentId);
            Assert.Equal(1, await verify.DepartmentLabZonePreferences.CountAsync());
            Assert.Equal(1, await verify.SectionLectureRoomPreferences.CountAsync());
            var repairedKeys = await ReadRelevantForeignKeysAsync(databasePath);
            Assert.Contains("Room|PreferredDepartmentId|Departments|SET NULL", repairedKeys);
            Assert.Contains("Room|BuildingId|Buildings|CASCADE", repairedKeys);
            Assert.Contains("SectionLectureRoomPreference|SemesterId|Semesters|RESTRICT", repairedKeys);
            Assert.Contains("SectionLectureRoomPreference|SectionId|Sections|RESTRICT", repairedKeys);
            Assert.Equal(0, await ScalarIntAsync(verify, "PRAGMA foreign_key_check;"));
            Assert.Equal(1, await ScalarIntAsync(verify, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name = 'IX_Room_Name_SpaceType';"));
            Assert.Equal(1, await ScalarIntAsync(verify, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name = 'IX_Room_PreferredDepartmentId';"));
            Assert.Equal(1, await ScalarIntAsync(verify, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name = 'IX_SectionLectureRoomPreference_DepartmentId_SemesterId_SectionId';"));
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    [Fact]
    public async Task RoomLabsViewModelSavesClassroomLabAndCabinToRoomTable()
    {
        var databasePath = TemporaryDatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(databasePath);
            await using (var setup = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
            {
                setup.Departments.Add(new DepartmentEntity { Name = "Computer Science", Code = "CSE" });
                await setup.SaveChangesAsync();
            }

            var viewModel = new RoomLabsViewModel(databasePath);
            var department = Assert.Single(viewModel.Departments);
            foreach (var type in Enum.GetValues<PhysicalSpaceType>())
            {
                viewModel.RoomSpaceNumber = type switch
                {
                    PhysicalSpaceType.Classroom => "A-101",
                    PhysicalSpaceType.Lab => "A-Lab-1",
                    _ => "A-Cabin-1"
                };
                if (type == PhysicalSpaceType.Cabin) viewModel.CabinCapacity = "4";
                viewModel.SelectedType = type;
                viewModel.SelectedPreferredDepartment = type == PhysicalSpaceType.Cabin ? null : department;
                viewModel.SaveCommand.Execute(null);
                Assert.StartsWith("Added", viewModel.Message);
            }

            await using var verify = new AppDbContext(ProjectDatabase.CreateOptions(databasePath));
            var rooms = await verify.Rooms.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
            Assert.Equal(3, rooms.Count);
            Assert.Equal(PhysicalSpaceType.Classroom, rooms.Single(x => x.Name == "A-101").SpaceType);
            Assert.Equal(PhysicalSpaceType.Lab, rooms.Single(x => x.Name == "A-Lab-1").SpaceType);
            var cabin = rooms.Single(x => x.Name == "A-Cabin-1");
            Assert.Equal(PhysicalSpaceType.Cabin, cabin.SpaceType);
            Assert.Null(cabin.PreferredDepartmentId);
            Assert.False(cabin.IsLab);
            Assert.Equal(3, await CountRowsAsync(verify, "Room"));
            Assert.Equal(0, await ScalarIntAsync(verify, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Rooms';"));
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    private static void AssertPrincipalTable<TEntity>(AppDbContext db, string foreignKeyProperty, string table)
    {
        var entity = db.Model.FindEntityType(typeof(TEntity))!;
        var foreignKey = entity.GetForeignKeys().Single(x => x.Properties.Any(p => p.Name == foreignKeyProperty));
        Assert.Equal(table, foreignKey.PrincipalEntityType.GetTableName());
    }

    private static string TemporaryDatabasePath() => Path.Combine(Path.GetTempPath(), $"room-schema-{Guid.NewGuid():N}.db");

    private static async Task<string> ReadRelevantForeignKeysAsync(string databasePath)
    {
        await using var db = new AppDbContext(ProjectDatabase.CreateOptions(databasePath));
        await db.Database.OpenConnectionAsync();
        try
        {
            var connection = db.Database.GetDbConnection();
            var rows = new List<string>();
            foreach (var table in new[] { "Room", "DepartmentLabZonePreference", "SectionLectureRoomPreference" })
            {
                await using var command = connection.CreateCommand();
                command.CommandText = $"PRAGMA foreign_key_list(\"{table}\");";
                await using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                    rows.Add($"{table}|{reader.GetString(3)}|{reader.GetString(2)}|{reader.GetString(6)}");
            }
            return string.Join("\n", rows.OrderBy(x => x, StringComparer.Ordinal));
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static async Task<int> CountRowsAsync(AppDbContext db, string table)
    {
        await db.Database.OpenConnectionAsync();
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = $"SELECT COUNT(*) FROM \"{table}\";";
            return Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static async Task<int> ScalarIntAsync(AppDbContext db, string sql)
    {
        await db.Database.OpenConnectionAsync();
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = sql;
            return Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static async Task RewriteForeignKeyTargetsAsync(string databasePath, string table, IReadOnlyDictionary<string, string> replacements)
    {
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, ForeignKeys = true }.ToString());
        await connection.OpenAsync();
        await using (var pragma = connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA foreign_keys = OFF;";
            await pragma.ExecuteNonQueryAsync();
        }

        string createSql;
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT sql FROM sqlite_master WHERE type = 'table' AND name = $table;";
            command.Parameters.AddWithValue("$table", table);
            createSql = (string)(await command.ExecuteScalarAsync() ?? throw new InvalidOperationException($"Missing table {table}."));
        }

        var objects = new List<string>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT sql FROM sqlite_master WHERE tbl_name = $table AND type IN ('index', 'trigger') AND sql IS NOT NULL ORDER BY type, name;";
            command.Parameters.AddWithValue("$table", table);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync()) objects.Add(reader.GetString(0));
        }

        var columns = new List<string>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = $"PRAGMA table_info(\"{table}\");";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync()) columns.Add($"\"{reader.GetString(1)}\"");
        }

        var tempTable = $"__test_corrupt_{Guid.NewGuid():N}";
        var rewritten = createSql.Replace($"CREATE TABLE \"{table}\"", $"CREATE TABLE \"{tempTable}\"", StringComparison.OrdinalIgnoreCase);
        foreach (var (expected, wrong) in replacements)
            rewritten = rewritten.Replace($"REFERENCES \"{expected}\"", $"REFERENCES \"{wrong}\"", StringComparison.OrdinalIgnoreCase);
        var columnList = string.Join(", ", columns);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync();
        foreach (var sql in new[]
        {
            rewritten,
            $"INSERT INTO \"{tempTable}\" ({columnList}) SELECT {columnList} FROM \"{table}\";",
            $"DROP TABLE \"{table}\";",
            $"ALTER TABLE \"{tempTable}\" RENAME TO \"{table}\";"
        })
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync();
        }
        foreach (var sql in objects)
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync();
        }
        await transaction.CommitAsync();
        await using (var pragma = connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA foreign_keys = ON;";
            await pragma.ExecuteNonQueryAsync();
        }
    }

    private static void DeleteTemporaryDatabase(string databasePath)
    {
        SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            var path = databasePath + suffix;
            if (File.Exists(path)) File.Delete(path);
        }
        var directory = Path.GetDirectoryName(databasePath)!;
        var backupPattern = Path.GetFileName(databasePath) + ".schema-backup-*";
        foreach (var backupPath in Directory.EnumerateFiles(directory, backupPattern))
            File.Delete(backupPath);
    }
}

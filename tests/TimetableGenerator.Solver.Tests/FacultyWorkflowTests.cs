using Microsoft.EntityFrameworkCore;
using TimetableGenerator.App;
using TimetableGenerator.Data;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class FacultyWorkflowTests
{
    [Fact]
    public async Task CabinOptionsLoadRefreshAndPreserveTheValidSelection()
    {
        var databasePath = TemporaryDatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(databasePath);
            Guid cabinId;
            Guid cabinTwoId;
            Guid newCabinId;
            Guid assignedCabinId;
            await using (var setup = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
            {
                var building = new BuildingEntity { Name = "Building A", Code = "A" };
                var cabin = new RoomEntity { Name = "8113", Building = building, Capacity = 1, SpaceType = PhysicalSpaceType.Cabin };
                var inactiveCabin = new RoomEntity { Name = "8117", Building = building, Capacity = 1, SpaceType = PhysicalSpaceType.Cabin, IsActive = false };
                var assignedCabin = new RoomEntity { Name = "8121", Building = building, Capacity = 1, SpaceType = PhysicalSpaceType.Cabin };
                setup.AddRange(building, cabin,
                    inactiveCabin,
                    assignedCabin,
                    new RoomEntity { Name = "Class 1", Building = building, Capacity = 40, SpaceType = PhysicalSpaceType.Classroom },
                    new FacultyEntity { EmployeeCode = "F-101", Name = "Dr. Ada" },
                    new FacultyEntity { EmployeeCode = "F-103", Name = "Dr. Assigned", CabinRoomId = assignedCabin.Id });
                await setup.SaveChangesAsync();
                cabinId = cabin.Id;
                cabinTwoId = inactiveCabin.Id;
                assignedCabinId = assignedCabin.Id;
            }

            var viewModel = new MainWindowViewModel(databasePath);
            Assert.Contains(viewModel.CabinOptions, x => x.RoomId == cabinId && x.Label == "8113");
            Assert.DoesNotContain(viewModel.CabinOptions, x => x.Label.Contains("8117", StringComparison.Ordinal));
            Assert.DoesNotContain(viewModel.CabinOptions, x => x.RoomId == assignedCabinId);
            Assert.DoesNotContain(viewModel.CabinOptions, x => x.Label.Contains("Class 1", StringComparison.Ordinal));

            viewModel.SelectedFaculty = viewModel.Faculty.Single(x => x.EmployeeCode == "F-103");
            Assert.Contains(viewModel.CabinOptions, x => x.RoomId == assignedCabinId);
            Assert.Equal(assignedCabinId, viewModel.SelectedCabin?.RoomId);
            viewModel.SelectedFaculty = viewModel.Faculty.Single(x => x.EmployeeCode == "F-101");
            Assert.DoesNotContain(viewModel.CabinOptions, x => x.RoomId == assignedCabinId);
            Assert.Equal("—", viewModel.FacultyDirectory.Single(x => x.Id == viewModel.Faculty.Single(f => f.EmployeeCode == "F-101").Id).DesignatedCabin);

            viewModel.SelectedCabin = viewModel.CabinOptions.Single(x => x.RoomId == cabinId);
            Assert.Equal(cabinId, viewModel.SelectedCabin?.RoomId);

            await using (var update = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
            {
                update.Rooms.Single(x => x.Id == cabinTwoId).IsActive = true;
                var building = await update.Buildings.SingleAsync();
                var newCabin = new RoomEntity { Name = "8119", BuildingId = building.Id, Capacity = 1, SpaceType = PhysicalSpaceType.Cabin };
                update.Rooms.Add(newCabin);
                await update.SaveChangesAsync();
                newCabinId = newCabin.Id;
            }
            viewModel.RefreshFacultyCabinData();
            Assert.Equal(cabinId, viewModel.SelectedCabin?.RoomId);
            Assert.Contains(viewModel.CabinOptions, x => x.RoomId == cabinTwoId);
            Assert.Contains(viewModel.CabinOptions, x => x.RoomId == newCabinId);
            Assert.Equal(viewModel.CabinOptions.Count, viewModel.CabinOptions.Select(x => x.RoomId).Distinct().Count());

            viewModel.SelectedFaculty = viewModel.Faculty.Single(x => x.EmployeeCode == "F-101");
            Assert.Null(viewModel.SelectedCabin);
            viewModel.SelectedCabin = viewModel.CabinOptions.Single(x => x.RoomId == cabinId);
            viewModel.SaveFacultyCommand.Execute(null);
            Assert.Contains("Saved", viewModel.FacultyMessage);
            await using (var existingVerify = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
                Assert.Equal(cabinId, await existingVerify.Faculty.Where(x => x.EmployeeCode == "F-101").Select(x => x.CabinRoomId).SingleAsync());
            Assert.Equal("8113", viewModel.FacultyDirectory.Single(x => x.EmployeeCode == "F-101").DesignatedCabin);

            viewModel.SelectedCabin = viewModel.CabinOptions.Single(x => x.RoomId == newCabinId);
            viewModel.EmployeeCode = "F-102";
            viewModel.FacultyName = "Prof. Ben";
            viewModel.SaveFacultyCommand.Execute(null);
            Assert.Contains("Saved", viewModel.FacultyMessage);
            await using var verify = new AppDbContext(ProjectDatabase.CreateOptions(databasePath));
            Assert.Equal(newCabinId, await verify.Faculty.Where(x => x.EmployeeCode == "F-102").Select(x => x.CabinRoomId).SingleAsync());
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    [Fact]
    public async Task CabinWithCapacityGreaterThanOneRemainsAvailableUntilItsCapacityIsFilled()
    {
        var databasePath = TemporaryDatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(databasePath);
            Guid cabinId;
            await using (var setup = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
            {
                var building = new BuildingEntity { Name = "Shared cabin building", Code = "SHARED" };
                var cabin = new RoomEntity
                {
                    Name = "Shared cabin", Building = building, Capacity = 2, SpaceType = PhysicalSpaceType.Cabin
                };
                setup.AddRange(building, cabin);
                await setup.SaveChangesAsync();
                cabinId = cabin.Id;
            }

            var viewModel = new MainWindowViewModel(databasePath);
            Assert.Contains(viewModel.CabinOptions, x => x.RoomId == cabinId);

            viewModel.EmployeeCode = "F-SHARED-1";
            viewModel.FacultyName = "First faculty member";
            viewModel.SelectedCabin = viewModel.CabinOptions.Single(x => x.RoomId == cabinId);
            viewModel.SaveFacultyCommand.Execute(null);
            Assert.Contains("Saved", viewModel.FacultyMessage);
            Assert.Contains(viewModel.CabinOptions, x => x.RoomId == cabinId);

            viewModel.EmployeeCode = "F-SHARED-2";
            viewModel.FacultyName = "Second faculty member";
            viewModel.SelectedCabin = viewModel.CabinOptions.Single(x => x.RoomId == cabinId);
            viewModel.SaveFacultyCommand.Execute(null);
            Assert.Contains("Saved", viewModel.FacultyMessage);
            Assert.DoesNotContain(viewModel.CabinOptions, x => x.RoomId == cabinId);

            await using var verify = new AppDbContext(ProjectDatabase.CreateOptions(databasePath));
            Assert.Equal(2, await verify.Faculty.CountAsync(x => x.CabinRoomId == cabinId));
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    [Fact]
    public async Task NullAndStaleCabinSelectionsAreRejectedWithoutSavingFaculty()
    {
        var databasePath = TemporaryDatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(databasePath);
            Guid activeCabinId;
            Guid inactiveCabinId;
            Guid classroomId;
            Guid deletedCabinId;
            Guid facultyWithoutCabinId;
            await using (var setup = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
            {
                var building = new BuildingEntity { Name = "Main", Code = "MAIN" };
                var activeCabin = new RoomEntity { Name = "8113", Building = building, Capacity = 1, SpaceType = PhysicalSpaceType.Cabin };
                var inactiveCabin = new RoomEntity { Name = "8117", Building = building, Capacity = 1, SpaceType = PhysicalSpaceType.Cabin, IsActive = false };
                var classroom = new RoomEntity { Name = "A-101", Building = building, Capacity = 40, SpaceType = PhysicalSpaceType.Classroom };
                var deletedCabin = new RoomEntity { Name = "8119", Building = building, Capacity = 1, SpaceType = PhysicalSpaceType.Cabin };
                var faculty = new FacultyEntity { EmployeeCode = "F-301", Name = "Dr. Existing" };
                var cabinOwner = new FacultyEntity { EmployeeCode = "F-302", Name = "Dr. Cabin Owner" };
                setup.AddRange(building, activeCabin, inactiveCabin, classroom, deletedCabin, faculty, cabinOwner);
                await setup.SaveChangesAsync();
                activeCabinId = activeCabin.Id;
                inactiveCabinId = inactiveCabin.Id;
                classroomId = classroom.Id;
                deletedCabinId = deletedCabin.Id;
                facultyWithoutCabinId = faculty.Id;
            }

            var viewModel = new MainWindowViewModel(databasePath);
            Assert.Null(viewModel.SelectedCabin);
            viewModel.EmployeeCode = "F-303";
            viewModel.FacultyName = "Duplicate cabin test";
            viewModel.SelectedCabin = viewModel.CabinOptions.Single(x => x.RoomId == activeCabinId);
            await using (var concurrentUpdate = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
            {
                var cabinOwner = await concurrentUpdate.Faculty.SingleAsync(x => x.EmployeeCode == "F-302");
                cabinOwner.CabinRoomId = activeCabinId;
                await concurrentUpdate.SaveChangesAsync();
            }
            viewModel.SaveFacultyCommand.Execute(null);
            Assert.Contains("reached its faculty capacity", viewModel.FacultyMessage);
            Assert.DoesNotContain(viewModel.CabinOptions, x => x.RoomId == activeCabinId);
            Assert.Equal("8113", viewModel.FacultyDirectory.Single(x => x.EmployeeCode == "F-302").DesignatedCabin);

            viewModel.SelectedFaculty = viewModel.Faculty.Single(x => x.Id == facultyWithoutCabinId);
            Assert.Null(viewModel.SelectedCabin);
            viewModel.SelectedCabin = null;
            viewModel.RefreshFacultyCabinData();
            Assert.Null(viewModel.SelectedCabin);
            viewModel.FacultyName = "Changed but not saved";
            viewModel.SaveFacultyCommand.Execute(null);
            Assert.Contains("Select an active cabin", viewModel.FacultyMessage);

            await using (var verify = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
            {
                Assert.Equal("Dr. Existing", (await verify.Faculty.SingleAsync(x => x.Id == facultyWithoutCabinId)).Name);
                verify.Rooms.Single(x => x.Id == deletedCabinId).IsActive = false;
                verify.Rooms.Single(x => x.Id == activeCabinId).SpaceType = PhysicalSpaceType.Classroom;
                verify.Rooms.Remove(verify.Rooms.Single(x => x.Id == classroomId));
                await verify.SaveChangesAsync();
            }

            foreach (var staleSelection in new[]
                     {
                         new CabinOption(inactiveCabinId, "stale inactive cabin"),
                         new CabinOption(activeCabinId, "stale non-cabin"),
                         new CabinOption(classroomId, "deleted room"),
                         new CabinOption(deletedCabinId, "deactivated cabin")
                     })
            {
                viewModel.SelectedFaculty = null;
                viewModel.EmployeeCode = $"F-{Guid.NewGuid():N}";
                viewModel.FacultyName = "Invalid cabin test";
                viewModel.SelectedCabin = staleSelection;
                viewModel.SaveFacultyCommand.Execute(null);
                Assert.Contains("no longer active or is not a cabin", viewModel.FacultyMessage);
            }

            await using var final = new AppDbContext(ProjectDatabase.CreateOptions(databasePath));
            Assert.Equal(2, await final.Faculty.CountAsync());
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    [Fact]
    public async Task RoomLabChangesAutomaticallyRefreshFacultyCabinsWithoutRestarting()
    {
        var databasePath = TemporaryDatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(databasePath);
            var facultyViewModel = new MainWindowViewModel(databasePath);
            var roomViewModel = new RoomLabsViewModel(databasePath);
            roomViewModel.RoomCatalogChanged += (_, _) => facultyViewModel.RefreshFacultyCabinData();

            roomViewModel.SelectedType = PhysicalSpaceType.Cabin;
            roomViewModel.RoomSpaceNumber = "8113";
            roomViewModel.Capacity = "1";
            roomViewModel.SaveCommand.Execute(null);
            var cabin = Assert.Single(facultyViewModel.CabinOptions);
            var cabinId = cabin.RoomId;
            Assert.Contains("8113", cabin.Label, StringComparison.Ordinal);

            roomViewModel.SelectedRoom = roomViewModel.Rooms.Single(x => x.Id == cabinId);
            roomViewModel.ToggleActiveCommand.Execute(null);
            Assert.Empty(facultyViewModel.CabinOptions);

            roomViewModel.SelectedRoom = roomViewModel.Rooms.Single(x => x.Id == cabinId);
            roomViewModel.ToggleActiveCommand.Execute(null);
            Assert.Contains(facultyViewModel.CabinOptions, x => x.RoomId == cabinId);

            facultyViewModel.SelectedCabin = facultyViewModel.CabinOptions.Single();
            roomViewModel.SelectedRoom = roomViewModel.Rooms.Single(x => x.Id == cabinId);
            roomViewModel.RoomSpaceNumber = "8117";
            roomViewModel.SaveCommand.Execute(null);
            Assert.Equal(cabinId, facultyViewModel.SelectedCabin?.RoomId);
            Assert.Contains("8117", Assert.Single(facultyViewModel.CabinOptions).Label, StringComparison.Ordinal);

            roomViewModel.SelectedRoom = roomViewModel.Rooms.Single(x => x.Id == cabinId);
            roomViewModel.DeleteCommand.Execute(null);
            Assert.Empty(facultyViewModel.CabinOptions);
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    [Fact]
    public async Task FacultySubjectSelectionSupportsBatchAddRemoveAndDoesNotLeakBetweenFaculty()
    {
        var databasePath = TemporaryDatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(databasePath);
            Guid facultyOneId;
            Guid facultyTwoId;
            Guid subjectOneId;
            Guid subjectTwoId;
            await using (var setup = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
            {
                var facultyOne = new FacultyEntity { EmployeeCode = "F-201", Name = "Dr. One" };
                var facultyTwo = new FacultyEntity { EmployeeCode = "F-202", Name = "Dr. Two" };
                var subjectOne = new SubjectEntity { Code = "CS101", Name = "Programming" };
                var subjectTwo = new SubjectEntity { Code = "CS102", Name = "Data Structures" };
                setup.AddRange(facultyOne, facultyTwo, subjectOne, subjectTwo);
                await setup.SaveChangesAsync();
                facultyOneId = facultyOne.Id;
                facultyTwoId = facultyTwo.Id;
                subjectOneId = subjectOne.Id;
                subjectTwoId = subjectTwo.Id;
            }

            var viewModel = new MainWindowViewModel(databasePath);
            viewModel.SelectedFaculty = viewModel.Faculty.Single(x => x.Id == facultyOneId);
            viewModel.SetAvailableSubjectSelection(viewModel.AvailableFacultySubjects);
            viewModel.AddFacultySubjectCommand.Execute(null);
            await using (var verify = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
                Assert.Equal(2, await verify.FacultySubjects.CountAsync(x => x.FacultyId == facultyOneId));
            viewModel.SetAvailableSubjectSelection(new[]
            {
                new SubjectEntity { Id = subjectOneId, Code = "CS101", Name = "Programming" },
                new SubjectEntity { Id = subjectTwoId, Code = "CS102", Name = "Data Structures" }
            });
            viewModel.AddFacultySubjectCommand.Execute(null);
            await using (var verify = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
                Assert.Equal(2, await verify.FacultySubjects.CountAsync(x => x.FacultyId == facultyOneId));

            viewModel.SetAssignedSubjectSelection(viewModel.AssignedFacultySubjects);
            viewModel.RemoveFacultySubjectCommand.Execute(null);
            await using (var verify = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
                Assert.Empty(await verify.FacultySubjects.Where(x => x.FacultyId == facultyOneId).ToListAsync());

            viewModel.SetAvailableSubjectSelection(viewModel.AvailableFacultySubjects.Where(x => x.Id == subjectOneId));
            viewModel.SelectedFaculty = viewModel.Faculty.Single(x => x.Id == facultyTwoId);
            Assert.Empty(viewModel.SelectedAvailableSubjects);
            viewModel.AddFacultySubjectCommand.Execute(null);
            Assert.Contains("Select", viewModel.FacultyMessage);
            await using (var verify = new AppDbContext(ProjectDatabase.CreateOptions(databasePath)))
                Assert.Empty(await verify.FacultySubjects.ToListAsync());

            viewModel.SetAvailableSubjectSelection(viewModel.AvailableFacultySubjects);
            viewModel.AddFacultySubjectCommand.Execute(null);
            viewModel.SetAssignedSubjectSelection(viewModel.AssignedFacultySubjects.Where(x => x.SubjectId == subjectTwoId));
            viewModel.RemoveFacultySubjectCommand.Execute(null);
            await using var final = new AppDbContext(ProjectDatabase.CreateOptions(databasePath));
            Assert.Equal(subjectOneId, await final.FacultySubjects.Where(x => x.FacultyId == facultyTwoId).Select(x => x.SubjectId).SingleAsync());
        }
        finally
        {
            DeleteTemporaryDatabase(databasePath);
        }
    }

    private static string TemporaryDatabasePath()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"faculty-workflow-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, "test.db");
    }

    private static void DeleteTemporaryDatabase(string databasePath)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        var directory = Path.GetDirectoryName(databasePath)!;
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }
}

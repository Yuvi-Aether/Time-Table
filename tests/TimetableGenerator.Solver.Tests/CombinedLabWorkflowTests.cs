using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Core;
using TimetableGenerator.Data;
using TimetableGenerator.Solver;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class CombinedLabWorkflowTests
{
    [Theory]
    [InlineData(false, 1, false)]
    [InlineData(true, 1, false)]
    [InlineData(false, 2, false)]
    [InlineData(true, 2, false)]
    [InlineData(true, 3, true)]
    public async Task GenerationAndLockedRegenerationRespectRoomSharing(bool allowSharing, int roomCount, bool sharingRoomUnavailable)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"combined-lab-{Guid.NewGuid():N}");
        var database = Path.Combine(directory, "test.db");
        try
        {
            await ProjectDatabase.InitializeAsync(database);
            await using var db = new AppDbContext(ProjectDatabase.CreateOptions(database));
            var year = new AcademicYearEntity { Name = "2026-27", IsActive = true };
            var branch = new BranchEntity { Name = "Computing", Code = "CE" };
            var semester = new SemesterEntity { Name = "Semester 1", Number = 1, AcademicYear = year, Branch = branch };
            var subject = new SubjectEntity { Code = "CS101", Name = "Computing Lab" };
            var first = new FacultyEntity { EmployeeCode = "F1", Name = "First Teacher", MaximumWeeklyHours = 20 };
            var second = new FacultyEntity { EmployeeCode = "F2", Name = "Second Teacher", MaximumWeeklyHours = 20 };
            var building = new BuildingEntity { Name = "Main", Code = "MAIN" };
            var rooms = Enumerable.Range(1, roomCount).Select(number => new RoomEntity
            {
                Name = $"Lab {number}", Building = building, SpaceType = PhysicalSpaceType.Lab,
                IsLab = true, Type = RoomType.ComputerLab, AllowCombinedLab = allowSharing && number == 1
            }).ToArray();
            var periods = Enumerable.Range(1, 2).Select(number => new TimePeriodEntity
            {
                Day = "Monday", PeriodNumber = number, StartTime = new TimeOnly(8 + number, 0),
                EndTime = new TimeOnly(9 + number, 0)
            }).ToArray();
            db.AddRange(rooms);
            db.AddRange(periods);
            db.Add(new ProgramSemesterSubjectEntity { Branch = branch, Semester = semester, Subject = subject });
            foreach (var letter in new[] { "A", "B" })
            {
                var section = new SectionEntity { Name = "Division " + letter, Semester = semester };
                db.Add(new CourseOfferingEntity
                {
                    AcademicYear = year, Section = section, Subject = subject, Faculty = first, SecondFaculty = second, LabHours = 2
                });
                db.Add(new LabBatchEntity { Section = section, Name = letter + "1" });
            }
            if (sharingRoomUnavailable)
                db.Availability.AddRange(periods.Select(period => new AvailabilityEntity
                {
                    ResourceId = rooms[0].Id, TimePeriodId = period.Id, Type = AvailabilityType.Unavailable
                }));
            await db.SaveChangesAsync();

            var problem = new PersistedTimetableProblemFactory(db).Create(year.Id);
            Assert.Equal(allowSharing, problem.Rooms.Single(room => room.Id == rooms[0].Id).AllowCombinedLab);
            var result = TimetableSolver.Solve(problem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));
            if (!allowSharing && roomCount == 1)
            {
                Assert.Equal(GenerationStatus.Infeasible, result.Status);
                Assert.Empty(result.Entries);
                return;
            }

            Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible, string.Join(Environment.NewLine, result.Diagnostics));
            Assert.True(result.Validation.IsValid);
            Assert.Single(result.Entries.Select(entry => entry.StartPeriod.Id).Distinct());
            var sharingExpected = allowSharing && !sharingRoomUnavailable;
            Assert.Equal(sharingExpected ? 1 : 2, result.Entries.Count);
            Assert.All(result.Entries, entry =>
            {
                if (entry.CoveredOfferings.Count > 1) Assert.True(entry.Room.AllowCombinedLab);
            });

            var invalidRoom = problem.Rooms[0] with { AllowCombinedLab = false };
            var invalidCombined = new TimetableEntry(Guid.NewGuid(), problem.Offerings[0], invalidRoom, problem.Periods[0], 2,
                SessionType.Lab, CombinedBatches: problem.BatchLabOfferings.Select(x => x.Batch).ToArray(),
                SharedOfferings: problem.Offerings);
            Assert.Contains(SolutionValidator.Validate(problem, [invalidCombined]).Issues, issue => issue.Code == "lab-sharing");

            var service = new TimetableEntryService(db);
            await service.ReplaceEntriesForAcademicYearAsync(year.Id, result.Entries);
            Assert.Equal(2, await db.TimetableEntries.CountAsync());
            Assert.Empty(new RoomConflictService(db).GetConflictingEntryIds(year.Id));
            Assert.All(await service.GetEntriesByAcademicYearAsync(year.Id), entry =>
                Assert.Equal(allowSharing && entry.Room.Id == rooms[0].Id, entry.Room.AllowCombinedLab));

            await db.TimetableEntries.ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.IsLocked, true));
            db.ChangeTracker.Clear();
            var lockedProblem = new PersistedTimetableProblemFactory(db).Create(year.Id);
            var regenerated = TimetableSolver.Solve(lockedProblem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));
            Assert.True(regenerated.Status is GenerationStatus.Optimal or GenerationStatus.Feasible, string.Join(Environment.NewLine, regenerated.Diagnostics));
            Assert.True(regenerated.Validation.IsValid);
            await service.ReplaceEntriesForAcademicYearAsync(year.Id, regenerated.Entries);
            Assert.Empty(new RoomConflictService(db).GetConflictingEntryIds(year.Id));
            Assert.Equal(2, await db.TimetableEntries.CountAsync(entry => entry.IsLocked));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}

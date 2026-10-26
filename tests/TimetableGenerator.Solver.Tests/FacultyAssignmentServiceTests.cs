using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Core;
using TimetableGenerator.Data;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class FacultyAssignmentServiceTests
{
    [Fact]
    public async Task EligibilityUsesSubjectMappingPreferenceOrderAndLiveConflictState()
    {
        var path = DatabasePath();
        try
        {
            await ProjectDatabase.InitializeAsync(path);
            Guid dbmsEntryId, osEntryId;
            Guid patelId, shahId, mehtaId, unrankedId;
            TimetableEntry dbmsDomainEntry, osDomainEntry;
            await using (var setup = new AppDbContext(ProjectDatabase.CreateOptions(path)))
            {
                var year = new AcademicYearEntity { Name = "2026-27", IsActive = true };
                var branch = new BranchEntity { Name = "Computer Engineering", Code = "CE" };
                var semester = new SemesterEntity { Name = "Semester 1", Number = 1, Branch = branch, AcademicYear = year };
                var sectionA = new SectionEntity { Name = "Division A", Capacity = 30, Semester = semester };
                var sectionB = new SectionEntity { Name = "Division B", Capacity = 30, Semester = semester };
                var dbms = new SubjectEntity { Code = "DBMS", Name = "Database Systems" };
                var os = new SubjectEntity { Code = "OS", Name = "Operating Systems" };
                var patel = new FacultyEntity { EmployeeCode = "F-P", Name = "Prof. Patel" };
                var shah = new FacultyEntity { EmployeeCode = "F-S", Name = "Prof. Shah" };
                var mehta = new FacultyEntity { EmployeeCode = "F-M", Name = "Prof. Mehta" };
                var unranked = new FacultyEntity { EmployeeCode = "F-U", Name = "Prof. Unranked" };
                var irrelevant = new FacultyEntity { EmployeeCode = "F-X", Name = "Prof. Elsewhere" };
                var building = new BuildingEntity { Name = "Main", Code = "MAIN" };
                var roomA = new RoomEntity { Name = "201", Type = RoomType.Classroom, Capacity = 40, Building = building };
                var roomB = new RoomEntity { Name = "202", Type = RoomType.Classroom, Capacity = 40, Building = building };
                var period = new TimePeriodEntity { Day = "Monday", PeriodNumber = 1, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(10, 0) };
                setup.AddRange(year, branch, semester, sectionA, sectionB, dbms, os, patel, shah, mehta, unranked, irrelevant, building, roomA, roomB, period);
                await setup.SaveChangesAsync();

                var dbmsOffering = new CourseOfferingEntity { AcademicYearId = year.Id, SubjectId = dbms.Id, SectionId = sectionA.Id, FacultyId = patel.Id, LectureHours = 1 };
                var osOffering = new CourseOfferingEntity { AcademicYearId = year.Id, SubjectId = os.Id, SectionId = sectionB.Id, FacultyId = patel.Id, LectureHours = 1 };
                setup.CourseOfferings.AddRange(dbmsOffering, osOffering);
                setup.FacultySubjects.AddRange(
                    new FacultySubjectEntity { FacultyId = patel.Id, SubjectId = dbms.Id },
                    new FacultySubjectEntity { FacultyId = shah.Id, SubjectId = dbms.Id },
                    new FacultySubjectEntity { FacultyId = mehta.Id, SubjectId = dbms.Id },
                    new FacultySubjectEntity { FacultyId = unranked.Id, SubjectId = dbms.Id },
                    new FacultySubjectEntity { FacultyId = irrelevant.Id, SubjectId = os.Id },
                    new FacultySubjectEntity { FacultyId = patel.Id, SubjectId = os.Id },
                    new FacultySubjectEntity { FacultyId = shah.Id, SubjectId = os.Id });
                setup.ProgramSemesterSubjects.AddRange(
                    new ProgramSemesterSubjectEntity { BranchId = branch.Id, SemesterId = semester.Id, SubjectId = dbms.Id },
                    new ProgramSemesterSubjectEntity { BranchId = branch.Id, SemesterId = semester.Id, SubjectId = os.Id });
                setup.FacultyPreferences.AddRange(
                    new FacultyPreferenceEntity { FacultyId = patel.Id, Preference1SubjectId = dbms.Id },
                    new FacultyPreferenceEntity { FacultyId = shah.Id, Preference1SubjectId = dbms.Id },
                    new FacultyPreferenceEntity { FacultyId = mehta.Id, Preference2SubjectId = dbms.Id });
                await setup.SaveChangesAsync();

                dbmsEntryId = Guid.NewGuid();
                osEntryId = Guid.NewGuid();
                setup.TimetableEntries.AddRange(
                    new TimetableEntryEntity { Id = dbmsEntryId, CourseOfferingId = dbmsOffering.Id, RoomId = roomA.Id, StartTimePeriodId = period.Id, Duration = 1, SessionType = SessionType.Lecture, Source = "Generated" },
                    new TimetableEntryEntity { Id = osEntryId, CourseOfferingId = osOffering.Id, RoomId = roomB.Id, StartTimePeriodId = period.Id, Duration = 1, SessionType = SessionType.Lecture, Source = "Generated" });
                await setup.SaveChangesAsync();

                patelId = patel.Id;
                shahId = shah.Id;
                mehtaId = mehta.Id;
                unrankedId = unranked.Id;
                var domainFaculty = new Faculty(patel.Id, patel.EmployeeCode, patel.Name, 0, 8, 16);
                var domainSubjectDbms = new Subject(dbms.Id, dbms.Code, dbms.Name, 1, false);
                var domainSubjectOs = new Subject(os.Id, os.Code, os.Name, 1, false);
                var domainSectionA = new Section(sectionA.Id, sectionA.Name, sectionA.Capacity);
                var domainSectionB = new Section(sectionB.Id, sectionB.Name, sectionB.Capacity);
                var domainRoomA = new Room(roomA.Id, roomA.Name, roomA.Type, roomA.Capacity, roomA.IsLab);
                var domainRoomB = new Room(roomB.Id, roomB.Name, roomB.Type, roomB.Capacity, roomB.IsLab);
                var domainPeriod = new TimePeriod(period.Id, period.Day, period.PeriodNumber, period.StartTime, period.EndTime);
                dbmsDomainEntry = new TimetableEntry(dbmsEntryId, new CourseOffering(dbmsOffering.Id, domainSubjectDbms, domainSectionA, domainFaculty, 1, 0, 0), domainRoomA, domainPeriod, 1, SessionType.Lecture);
                osDomainEntry = new TimetableEntry(osEntryId, new CourseOffering(osOffering.Id, domainSubjectOs, domainSectionB, domainFaculty, 1, 0, 0), domainRoomB, domainPeriod, 1, SessionType.Lecture);
            }

            await using (var db = new AppDbContext(ProjectDatabase.CreateOptions(path)))
            {
                var service = new FacultyAssignmentService(db);
                var choices = service.GetEligibleFaculty(dbmsEntryId);
                Assert.Equal(new[] { patelId, shahId, mehtaId, unrankedId }, choices.Select(x => x.FacultyId));
                Assert.Equal(new int?[] { 1, 1, 2, null }, choices.Select(x => x.SubjectPreferenceRank));
                Assert.DoesNotContain(choices, x => x.Name == "Prof. Elsewhere");

                service.AssignFaculty(dbmsEntryId, patelId);
                service.AssignFaculty(osEntryId, patelId);
                Assert.Equal(new HashSet<Guid> { dbmsEntryId, osEntryId }, service.GetConflictingEntryIds());

                service.AssignFaculty(osEntryId, shahId);
                Assert.Empty(service.GetConflictingEntryIds());
                service.AssignFaculty(osEntryId, null);
                Assert.Empty(service.GetConflictingEntryIds());
                Assert.Null(await db.TimetableEntries.Where(x => x.Id == osEntryId).Select(x => x.FacultyOverrideId).SingleAsync());

                service.AssignFaculty(osEntryId, patelId);
                await new TimetableEntryService(db).ReplaceAllEntriesAsync([dbmsDomainEntry, osDomainEntry]);
                Assert.All(await db.TimetableEntries.ToListAsync(), entry => Assert.Null(entry.FacultyOverrideId));
                Assert.Empty(service.GetConflictingEntryIds());
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            var directory = Path.GetDirectoryName(path)!;
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    private static string DatabasePath()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"faculty-assignment-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, "test.db");
    }
}

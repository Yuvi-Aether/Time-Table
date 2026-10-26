using System.Diagnostics.CodeAnalysis;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Core;
using TimetableGenerator.Data;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

[SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance")]
public class TimetableEntryPersistenceTests : IAsyncLifetime, IDisposable
{
    private SqliteConnection? _connection;
    private AppDbContext _context = null!;

    public async Task InitializeAsync()
    {
        // Keep a persistent connection to in-memory SQLite database
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new AppDbContext(options);
        await _context.Database.EnsureCreatedAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        if (_context != null)
        {
            await _context.DisposeAsync();
        }
        if (_connection != null)
        {
            await _connection.CloseAsync();
            await _connection.DisposeAsync();
        }
    }

    void IDisposable.Dispose()
    {
        _context?.Dispose();
        _connection?.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task SaveAndRetrieveTimetableEntriesPreservesAllProperties()
    {
        // Arrange: Create test data
        var academicYear = new AcademicYearEntity { Name = "2026-27", IsActive = true };
        var department = new DepartmentEntity { Name = "CS", Code = "CSE" };
        var building = new BuildingEntity { Name = "Block A", Code = "BLK-A" };
        
        _context.AcademicYears.Add(academicYear);
        _context.Departments.Add(department);
        _context.Buildings.Add(building);
        await _context.SaveChangesAsync();

        var faculty = new FacultyEntity
        {
            EmployeeCode = "F-101",
            Name = "Dr. Ada",
            MinimumWeeklyHours = 3,
            TargetWeeklyHours = 5,
            MaximumWeeklyHours = 8,
            IsActive = true
        };
        var ruleFaculty = new FacultyEntity
        {
            EmployeeCode = "F-102",
            Name = "Dr. Grace",
            MinimumWeeklyHours = 3,
            TargetWeeklyHours = 5,
            MaximumWeeklyHours = 8,
            IsActive = true
        };

        var subject = new SubjectEntity
        {
            Code = "CS301",
            Name = "Data Structures",
            DefaultSessionDuration = 1,
            RequiresConsecutivePeriods = false
        };

        var branch = new BranchEntity { Name = "CSE", Code = "CSE", DepartmentId = department.Id };
        var semester = new SemesterEntity { Name = "Sem 5", Number = 5, BranchId = branch.Id, AcademicYearId = academicYear.Id };
        var section = new SectionEntity { Name = "CSE-A", Capacity = 35, SemesterId = semester.Id };
        var room = new RoomEntity { Name = "A-101", Type = RoomType.Classroom, Capacity = 45, IsLab = false, BuildingId = building.Id };
        var timePeriod = new TimePeriodEntity { Day = "Monday", PeriodNumber = 1, StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(9, 0) };

        _context.Faculty.AddRange(faculty, ruleFaculty);
        _context.Subjects.Add(subject);
        _context.Branches.Add(branch);
        _context.Semesters.Add(semester);
        _context.Sections.Add(section);
        _context.Rooms.Add(room);
        _context.TimePeriods.Add(timePeriod);
        await _context.SaveChangesAsync();

        var offering = new CourseOfferingEntity
        {
            AcademicYearId = academicYear.Id,
            SubjectId = subject.Id,
            SectionId = section.Id,
            FacultyId = faculty.Id,
            LectureHours = 3,
            LabHours = 0,
            TutorialHours = 0
        };

        _context.CourseOfferings.Add(offering);
        await _context.SaveChangesAsync();

        // Create domain objects for the solver
        var domainFaculty = new Faculty(faculty.Id, faculty.EmployeeCode, faculty.Name, faculty.MinimumWeeklyHours, faculty.TargetWeeklyHours, faculty.MaximumWeeklyHours);
        var domainRuleFaculty = new Faculty(ruleFaculty.Id, ruleFaculty.EmployeeCode, ruleFaculty.Name, ruleFaculty.MinimumWeeklyHours, ruleFaculty.TargetWeeklyHours, ruleFaculty.MaximumWeeklyHours);
        var domainSubject = new Subject(subject.Id, subject.Code, subject.Name, subject.DefaultSessionDuration, subject.RequiresConsecutivePeriods);
        var domainSection = new Section(section.Id, section.Name, section.Capacity);
        var domainCourseOffering = new CourseOffering(offering.Id, domainSubject, domainSection, domainFaculty, offering.LectureHours, offering.LabHours, offering.TutorialHours);
        var domainRoom = new Room(room.Id, room.Name, room.Type, room.Capacity, room.IsLab);
        var domainTimePeriod = new TimePeriod(timePeriod.Id, timePeriod.Day, timePeriod.PeriodNumber, timePeriod.StartTime, timePeriod.EndTime, timePeriod.IsBreak);
        var domainBatch = new LabBatch(Guid.NewGuid(), section.Id, "A1", 15);

        var timetableEntry = new TimetableEntry(
            Guid.NewGuid(),
            domainCourseOffering,
            domainRoom,
            domainTimePeriod,
            1,  // duration
            SessionType.Lab,
            false,  // isLocked
            "Generated",  // source
            Batch: domainBatch,
            AssignedFaculty: domainRuleFaculty
        );

        var service = new TimetableEntryService(_context);

        // Act: Save the entry
        await service.SaveEntriesAsync([timetableEntry]);
        Assert.Equal(ruleFaculty.Id, (await _context.TimetableEntries.SingleAsync()).FacultyOverrideId);
        Assert.Equal("[\"A1\"]", (await _context.TimetableEntries.SingleAsync()).BatchNamesJson);

        // Assert: Retrieve and verify all properties
        var retrievedEntries = await service.GetAllEntriesAsync();

        Assert.Single(retrievedEntries);
        var retrieved = retrievedEntries[0];

        Assert.Equal(timetableEntry.Id, retrieved.Id);
        Assert.Equal(timetableEntry.Offering.Id, retrieved.Offering.Id);
        Assert.Equal(timetableEntry.Room.Id, retrieved.Room.Id);
        Assert.Equal(timetableEntry.StartPeriod.Id, retrieved.StartPeriod.Id);
        Assert.Equal(timetableEntry.Duration, retrieved.Duration);
        Assert.Equal(timetableEntry.SessionType, retrieved.SessionType);
        Assert.Equal(timetableEntry.IsLocked, retrieved.IsLocked);
        Assert.Equal(timetableEntry.Source, retrieved.Source);

        // Verify nested properties
        Assert.Equal(timetableEntry.Faculty!.Id, retrieved.Faculty!.Id);
        Assert.Equal(timetableEntry.Faculty.EmployeeCode, retrieved.Faculty.EmployeeCode);
        Assert.Equal(timetableEntry.Faculty.Name, retrieved.Faculty.Name);

        Assert.Equal(timetableEntry.Section.Id, retrieved.Section.Id);
        Assert.Equal(timetableEntry.Section.Name, retrieved.Section.Name);

        Assert.Equal(timetableEntry.Subject.Id, retrieved.Subject.Id);
        Assert.Equal(timetableEntry.Subject.Code, retrieved.Subject.Code);

        Assert.Equal(timetableEntry.Room.Name, retrieved.Room.Name);
        Assert.Equal(timetableEntry.Room.Type, retrieved.Room.Type);

        Assert.Equal(timetableEntry.StartPeriod.Day, retrieved.StartPeriod.Day);
        Assert.Equal(timetableEntry.StartPeriod.PeriodNumber, retrieved.StartPeriod.PeriodNumber);
    }

    [Fact]
    public async Task SaveAndRetrieveLockedEntryPreservesLockedFlag()
    {
        // Arrange: Setup minimal test data
        var academicYear = new AcademicYearEntity { Name = "2026-27" };
        var department = new DepartmentEntity { Name = "CS", Code = "CSE" };
        var building = new BuildingEntity { Name = "Block A", Code = "BLK-A" };

        _context.Add(academicYear);
        _context.Add(department);
        _context.Add(building);
        await _context.SaveChangesAsync();

        var faculty = new FacultyEntity { EmployeeCode = "F-101", Name = "Dr. Test" };
        var subject = new SubjectEntity { Code = "CS301", Name = "Test Subject" };
        var branch = new BranchEntity { Name = "CSE", Code = "CSE", DepartmentId = department.Id };
        var semester = new SemesterEntity { Name = "Sem 5", Number = 5, BranchId = branch.Id, AcademicYearId = academicYear.Id };
        var section = new SectionEntity { Name = "A", Capacity = 30, SemesterId = semester.Id };
        var room = new RoomEntity { Name = "Room1", Type = RoomType.Classroom, Capacity = 40, BuildingId = building.Id };
        var timePeriod = new TimePeriodEntity { Day = "Monday", PeriodNumber = 1, StartTime = TimeOnly.MinValue, EndTime = TimeOnly.MinValue };

        _context.Add(faculty);
        _context.Add(subject);
        _context.Add(branch);
        _context.Add(semester);
        _context.Add(section);
        _context.Add(room);
        _context.Add(timePeriod);
        await _context.SaveChangesAsync();

        var offering = new CourseOfferingEntity { AcademicYearId = academicYear.Id, SubjectId = subject.Id, SectionId = section.Id, FacultyId = faculty.Id };
        _context.Add(offering);
        await _context.SaveChangesAsync();

        // Create locked domain entry
        var domainFaculty = new Faculty(faculty.Id, faculty.EmployeeCode, faculty.Name, 0, 10, 20);
        var domainSubject = new Subject(subject.Id, subject.Code, subject.Name, 1, false);
        var domainSection = new Section(section.Id, section.Name, section.Capacity);
        var domainOffering = new CourseOffering(offering.Id, domainSubject, domainSection, domainFaculty, 1, 0, 0);
        var domainRoom = new Room(room.Id, room.Name, room.Type, room.Capacity, room.IsLab);
        var domainPeriod = new TimePeriod(timePeriod.Id, timePeriod.Day, timePeriod.PeriodNumber, timePeriod.StartTime, timePeriod.EndTime);

        var lockedEntry = new TimetableEntry(Guid.NewGuid(), domainOffering, domainRoom, domainPeriod, 1, SessionType.Lecture, true, "Manual");

        var service = new TimetableEntryService(_context);

        // Act
        await service.SaveEntriesAsync([lockedEntry]);
        var retrieved = await service.GetAllEntriesAsync();

        // Assert
        Assert.True(retrieved[0].IsLocked);
        Assert.Equal("Manual", retrieved[0].Source);
    }

    [Fact]
    public async Task ClearEntriesRemovesEntriesForAcademicYear()
    {
        // Arrange
        var academicYear1 = new AcademicYearEntity { Name = "2026-27" };
        var academicYear2 = new AcademicYearEntity { Name = "2027-28" };
        var department = new DepartmentEntity { Name = "CS", Code = "CSE" };
        var building = new BuildingEntity { Name = "Block A", Code = "BLK-A" };

        _context.Add(academicYear1);
        _context.Add(academicYear2);
        _context.Add(department);
        _context.Add(building);
        await _context.SaveChangesAsync();

        // Create offerings for both years
        var faculty = new FacultyEntity { EmployeeCode = "F-101", Name = "Dr. Test" };
        var subject = new SubjectEntity { Code = "CS301", Name = "Test" };
        var branch = new BranchEntity { Name = "CSE", Code = "CSE", DepartmentId = department.Id };
        var sem1 = new SemesterEntity { Name = "S5", Number = 5, BranchId = branch.Id, AcademicYearId = academicYear1.Id };
        var sem2 = new SemesterEntity { Name = "S5", Number = 5, BranchId = branch.Id, AcademicYearId = academicYear2.Id };
        var sec1 = new SectionEntity { Name = "A", Capacity = 30, SemesterId = sem1.Id };
        var sec2 = new SectionEntity { Name = "A", Capacity = 30, SemesterId = sem2.Id };
        var room = new RoomEntity { Name = "R1", Type = RoomType.Classroom, Capacity = 40, BuildingId = building.Id };
        var period = new TimePeriodEntity { Day = "Monday", PeriodNumber = 1, StartTime = TimeOnly.MinValue, EndTime = TimeOnly.MinValue };

        _context.AddRange(faculty, subject, branch, sem1, sem2, sec1, sec2, room, period);
        await _context.SaveChangesAsync();

        var offering1 = new CourseOfferingEntity { AcademicYearId = academicYear1.Id, SubjectId = subject.Id, SectionId = sec1.Id, FacultyId = faculty.Id };
        var offering2 = new CourseOfferingEntity { AcademicYearId = academicYear2.Id, SubjectId = subject.Id, SectionId = sec2.Id, FacultyId = faculty.Id };
        _context.AddRange(offering1, offering2);
        await _context.SaveChangesAsync();

        var domainFaculty = new Faculty(faculty.Id, faculty.EmployeeCode, faculty.Name, 0, 10, 20);
        var domainSubject = new Subject(subject.Id, subject.Code, subject.Name, 1, false);
        var domainSec1 = new Section(sec1.Id, sec1.Name, sec1.Capacity);
        var domainSec2 = new Section(sec2.Id, sec2.Name, sec2.Capacity);
        var domainRoom = new Room(room.Id, room.Name, room.Type, room.Capacity, room.IsLab);
        var domainPeriod = new TimePeriod(period.Id, period.Day, period.PeriodNumber, period.StartTime, period.EndTime);

        var entry1 = new TimetableEntry(Guid.NewGuid(), new CourseOffering(offering1.Id, domainSubject, domainSec1, domainFaculty, 1, 0, 0), domainRoom, domainPeriod, 1, SessionType.Lecture);
        var entry2 = new TimetableEntry(Guid.NewGuid(), new CourseOffering(offering2.Id, domainSubject, domainSec2, domainFaculty, 1, 0, 0), domainRoom, domainPeriod, 1, SessionType.Lecture);

        var service = new TimetableEntryService(_context);
        await service.SaveEntriesAsync([entry1, entry2]);

        // Act: Clear entries for year 1
        await service.ClearEntriesAsync(academicYear1.Id);

        // Assert: Only year 2 entries remain
        var remaining = await service.GetAllEntriesAsync();
        Assert.Single(remaining);
        // Verify the remaining entry belongs to the second academic year
        var remainingEntry = remaining[0];
        Assert.Equal(offering2.Id, remainingEntry.Offering.Id);
    }
}

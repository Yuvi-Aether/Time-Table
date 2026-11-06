using TimetableGenerator.Core;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;

namespace TimetableGenerator.Data;

/// <summary>The physical purpose of a record in the shared Rooms/Labs master.</summary>
public enum PhysicalSpaceType { Classroom, Lab, Cabin }

public sealed class AcademicYearEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public bool IsActive { get; set; }
}

public sealed class DepartmentEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public required string Code { get; set; }
}

/// <summary>A department-level student division used to organize its batches.</summary>
public sealed class AcademicDivisionEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DepartmentId { get; set; }
    public required string Name { get; set; }
    public DepartmentEntity Department { get; set; } = null!;
    public List<AcademicBatchEntity> Batches { get; } = [];
}

/// <summary>A named student batch within one academic division.</summary>
public sealed class AcademicBatchEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DivisionId { get; set; }
    public required string Name { get; set; }
    public AcademicDivisionEntity Division { get; set; } = null!;
}

public sealed class BuildingEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public required string Code { get; set; }
}

public sealed class FacultyEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string EmployeeCode { get; set; }
    public required string Name { get; set; }
    public string? ShortName { get; set; }
    /// <summary>Optional future reference to a cabin/office in the Rooms/Labs master.</summary>
    public Guid? CabinRoomId { get; set; }
    public Guid? DepartmentId { get; set; }
    public DepartmentEntity? Department { get; set; }
    public Guid? BaseBuildingId { get; set; }
    public BuildingEntity? BaseBuilding { get; set; }
    public int MinimumWeeklyHours { get; set; }
    public int TargetWeeklyHours { get; set; }
    public int MaximumWeeklyHours { get; set; }
    public bool IsActive { get; set; } = true;
    public List<FacultySubjectEntity> Subjects { get; } = [];
}

public sealed class SubjectEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string ShortForm { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public Guid? DepartmentId { get; set; }
    public DepartmentEntity? Department { get; set; }
    public int? OfficialSemesterNumber { get; set; }
    public int LectureHoursPerWeek { get; set; }
    public int LabHoursPerWeek { get; set; }
    public int TutorialHoursPerWeek { get; set; }
    public RoomType? RequiredRoomType { get; set; }
    public int DefaultSessionDuration { get; set; } = 1;
    public bool RequiresConsecutivePeriods { get; set; }
    public List<FacultySubjectEntity> Faculty { get; } = [];
}

/// <summary>Maps a reusable global subject to one program and one of its semesters.</summary>
public sealed class ProgramSemesterSubjectEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BranchId { get; set; }
    public BranchEntity Branch { get; set; } = null!;
    public Guid SemesterId { get; set; }
    public SemesterEntity Semester { get; set; } = null!;
    public Guid SubjectId { get; set; }
    public SubjectEntity Subject { get; set; } = null!;
}

public sealed class FacultySubjectEntity
{
    public Guid FacultyId { get; set; }
    public FacultyEntity Faculty { get; set; } = null!;
    public Guid SubjectId { get; set; }
    public SubjectEntity Subject { get; set; } = null!;
}

public sealed class BranchEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public required string Code { get; set; }
    // Kept for compatibility with existing data. A program may optionally be
    // associated with an organisational department, but it is not its parent
    // in the timetable setup hierarchy.
    public Guid? DepartmentId { get; set; }
    public DepartmentEntity? Department { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class SemesterEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public int Number { get; set; }
    public Guid BranchId { get; set; }
    public BranchEntity Branch { get; set; } = null!;
    public Guid AcademicYearId { get; set; }
    public AcademicYearEntity AcademicYear { get; set; } = null!;
    public DateTime? TermStartDate { get; set; }
    public DateTime? TermEndDate { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class SectionEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    [NotMapped]
    public string DisplayName => AcademicNameDisplay.Division(Name);
    public Guid SemesterId { get; set; }
    public SemesterEntity Semester { get; set; } = null!;
    public bool IsActive { get; set; } = true;
}

/// <summary>A small practical batch belonging to one large class section.</summary>
public sealed class LabBatchEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SectionId { get; set; }
    public SectionEntity Section { get; set; } = null!;
    public required string Name { get; set; }
    [NotMapped]
    public string DisplayName => AcademicNameDisplay.Batch(Name);
    public bool IsActive { get; set; } = true;
}

internal static class AcademicNameDisplay
{
    public static string Division(string? name) => RemovePrefix(name, "Division");

    public static string Batch(string? name) => RemovePrefix(name, "Batch");

    private static string RemovePrefix(string? name, string prefix)
    {
        var value = name?.Trim() ?? string.Empty;
        if (!value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return value;

        var remainder = value[prefix.Length..];
        return remainder.Length > 0 && (char.IsWhiteSpace(remainder[0]) || remainder[0] == '-')
            ? remainder.Trim(' ', '-')
            : value;
    }
}

public sealed class RoomEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public Guid BuildingId { get; set; }
    public BuildingEntity Building { get; set; } = null!;
    public RoomType Type { get; set; }
    public int CabinCapacity { get; set; } = 1;
    public bool IsLab { get; set; }
    /// <summary>
    /// UI-facing classification for the shared physical-space master. Type and IsLab
    /// remain for compatibility with the existing timetable model.
    /// </summary>
    public PhysicalSpaceType SpaceType { get; set; } = PhysicalSpaceType.Classroom;
    [NotMapped]
    public bool CanAllowCombinedLab => SpaceType == PhysicalSpaceType.Lab;
    /// <summary>Optional soft preference only; it is not a teaching-allocation restriction.</summary>
    public Guid? PreferredDepartmentId { get; set; }
    public DepartmentEntity? PreferredDepartment { get; set; }
    public bool IsActive { get; set; } = true;
    public bool AllowCombinedLab { get; set; }
    [NotMapped]
    public string CabinCapacityDisplay => SpaceType == PhysicalSpaceType.Cabin ? CabinCapacity.ToString(CultureInfo.InvariantCulture) : "—";
}

/// <summary>Five ranked, optional subject preferences for a faculty member.</summary>
public sealed class FacultyPreferenceEntity
{
    public Guid FacultyId { get; set; }
    public FacultyEntity Faculty { get; set; } = null!;
    public Guid? Preference1SubjectId { get; set; }
    public SubjectEntity? Preference1Subject { get; set; }
    public Guid? Preference2SubjectId { get; set; }
    public SubjectEntity? Preference2Subject { get; set; }
    public Guid? Preference3SubjectId { get; set; }
    public SubjectEntity? Preference3Subject { get; set; }
    public Guid? Preference4SubjectId { get; set; }
    public SubjectEntity? Preference4Subject { get; set; }
    public Guid? Preference5SubjectId { get; set; }
    public SubjectEntity? Preference5Subject { get; set; }
}

/// <summary>Soft lecture-room preference for one department, semester, and class section.</summary>
public sealed class SectionLectureRoomPreferenceEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DepartmentId { get; set; }
    public DepartmentEntity Department { get; set; } = null!;
    public Guid SemesterId { get; set; }
    public SemesterEntity Semester { get; set; } = null!;
    public Guid SectionId { get; set; }
    public SectionEntity Section { get; set; } = null!;
    /// <summary>Must be a RoomEntity whose SpaceType is Classroom.</summary>
    public Guid RoomId { get; set; }
    public RoomEntity Room { get; set; } = null!;
}

/// <summary>Soft lab-room number zone preference for one department.</summary>
public sealed class DepartmentLabZonePreferenceEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DepartmentId { get; set; }
    public DepartmentEntity Department { get; set; } = null!;
    public required string ZonePrefix { get; set; }
}

public sealed class TimePeriodEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Day { get; set; }
    public int PeriodNumber { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public bool IsBreak { get; set; }
}

public sealed class CourseOfferingEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AcademicYearId { get; set; }
    public AcademicYearEntity AcademicYear { get; set; } = null!;
    public Guid SubjectId { get; set; }
    public SubjectEntity Subject { get; set; } = null!;
    public Guid SectionId { get; set; }
    public SectionEntity Section { get; set; } = null!;
    public Guid FacultyId { get; set; }
    public FacultyEntity Faculty { get; set; } = null!;
    /// <summary>Optional alternate instructor who may be assigned to a scheduled session.</summary>
    public Guid? SecondFacultyId { get; set; }
    public FacultyEntity? SecondFaculty { get; set; }
    public int LectureHours { get; set; }
    public int LabHours { get; set; }
    public int TutorialHours { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class AvailabilityEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ResourceId { get; set; }
    public Guid TimePeriodId { get; set; }
    public AvailabilityType Type { get; set; }
}

/// <summary>A faculty assignment or no-teaching rule attached to one configured time period.</summary>
public sealed class TimeSlotRuleEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TimePeriodId { get; set; }
    public TimePeriodEntity TimePeriod { get; set; } = null!;
    public Guid? FacultyId { get; set; }
    public FacultyEntity? Faculty { get; set; }
    public Guid? BranchId { get; set; }
    public BranchEntity? Branch { get; set; }
    public Guid? SemesterId { get; set; }
    public SemesterEntity? Semester { get; set; }
    public Guid? SectionId { get; set; }
    public SectionEntity? Section { get; set; }
    public Guid? SubjectId { get; set; }
    public SubjectEntity? Subject { get; set; }
    public bool IsNoTeaching { get; set; }
    public bool IsLocked { get; set; }
    public int? PreviousAvailabilityType { get; set; }
}

public sealed class TimetableEntryEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CourseOfferingId { get; set; }
    public CourseOfferingEntity CourseOffering { get; set; } = null!;
    /// <summary>Optional post-solver faculty assignment for this timetable entry.</summary>
    public Guid? FacultyOverrideId { get; set; }
    public FacultyEntity? FacultyOverride { get; set; }
    public Guid RoomId { get; set; }
    public RoomEntity Room { get; set; } = null!;
    public Guid StartTimePeriodId { get; set; }
    public TimePeriodEntity StartTimePeriod { get; set; } = null!;
    public int Duration { get; set; }
    public SessionType SessionType { get; set; }
    /// <summary>Lab batch names assigned by the solver, scoped to this offering's section.</summary>
    public string? BatchNamesJson { get; set; }
    public bool IsLocked { get; set; }
    public required string Source { get; set; } = "Generated";
}

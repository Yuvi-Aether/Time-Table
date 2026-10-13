using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Core;

namespace TimetableGenerator.Data;

/// <summary>Builds solver input exclusively from the configured project database.</summary>
public sealed class PersistedTimetableProblemFactory(AppDbContext context)
{
    public TimetableProblem Create()
    {
        var offeringEntities = context.CourseOfferings.AsNoTracking().Where(x => x.IsActive)
            .Include(x => x.Subject)
            .Include(x => x.Section)
            .Include(x => x.Faculty)
            .Include(x => x.SecondFaculty)
            .ToList();
        if (offeringEntities.Count == 0)
            throw new InvalidOperationException("Add at least one active course offering before generating a timetable.");

        var qualificationKeys = context.FacultySubjects.AsNoTracking()
            .Select(x => new { x.FacultyId, x.SubjectId })
            .ToHashSet();
        var unqualified = offeringEntities.FirstOrDefault(x =>
            !qualificationKeys.Contains(new { FacultyId = x.FacultyId, SubjectId = x.SubjectId }) ||
            (x.SecondFacultyId.HasValue && !qualificationKeys.Contains(new { FacultyId = x.SecondFacultyId.Value, SubjectId = x.SubjectId })));
        if (unqualified != null)
            throw new InvalidOperationException($"{(unqualified.SecondFacultyId.HasValue && !qualificationKeys.Contains(new { FacultyId = unqualified.SecondFacultyId.Value, SubjectId = unqualified.SubjectId }) ? unqualified.SecondFaculty?.Name : unqualified.Faculty.Name)} is not qualified to teach {unqualified.Subject.Code}.");

        var roomEntities = context.Rooms.AsNoTracking()
            .Where(x => x.IsActive && x.SpaceType != PhysicalSpaceType.Cabin)
            .ToList();
        if (roomEntities.Count == 0)
            throw new InvalidOperationException("Add at least one active classroom or lab before generating a timetable.");

        var periodEntities = context.TimePeriods.AsNoTracking().OrderBy(x => x.Day).ThenBy(x => x.PeriodNumber).ToList();
        if (periodEntities.Count == 0)
            throw new InvalidOperationException("Add teaching time periods before generating a timetable.");

        var offerings = offeringEntities.Select(x => new CourseOffering(
            x.Id,
            new Subject(x.Subject.Id, x.Subject.Code, x.Subject.Name, x.Subject.DefaultSessionDuration, x.Subject.RequiresConsecutivePeriods, x.Subject.RequiredRoomType),
            new Section(x.Section.Id, x.Section.Name, x.Section.Capacity, x.Section.IsActive, x.Section.SemesterId.ToString()),
            new Faculty(x.Faculty.Id, x.Faculty.EmployeeCode, x.Faculty.Name, x.Faculty.MinimumWeeklyHours, x.Faculty.TargetWeeklyHours, x.Faculty.MaximumWeeklyHours, x.Faculty.IsActive),
            x.LectureHours, x.LabHours, x.TutorialHours,
            x.SecondFaculty is { } second
                ? new Faculty(second.Id, second.EmployeeCode, second.Name, second.MinimumWeeklyHours, second.TargetWeeklyHours, second.MaximumWeeklyHours, second.IsActive)
                : null)).ToList();
        var batchesBySection = context.LabBatches.AsNoTracking().Where(x => x.IsActive)
            .ToList().Select(x => new LabBatch(x.Id, x.SectionId, x.Name, x.Capacity, x.IsActive))
            .GroupBy(x => x.SectionId).ToDictionary(x => x.Key, x => x.ToList());
        var batchLabOfferings = offerings.Where(x => x.LabHours > 0 && batchesBySection.ContainsKey(x.Section.Id))
            .SelectMany(x => batchesBySection[x.Section.Id].Select(batch => new BatchLabOffering(x.Id, batch, x.LabHours))).ToList();
        var rooms = roomEntities.Select(x => new Room(x.Id, x.Name, x.Type, x.Capacity, x.IsLab, x.IsActive)).ToList();
        var periods = periodEntities.Select(x => new TimePeriod(x.Id, x.Day, x.PeriodNumber, x.StartTime, x.EndTime, x.IsBreak)).ToList();
        var faculty = context.Faculty.AsNoTracking().Where(x => x.IsActive)
            .Select(x => new Faculty(x.Id, x.EmployeeCode, x.Name, x.MinimumWeeklyHours, x.TargetWeeklyHours, x.MaximumWeeklyHours, x.IsActive)).ToList();
        var sectionIds = offerings.Select(x => x.Section.Id).ToHashSet();
        var roomIds = rooms.Select(x => x.Id).ToHashSet();
        var facultyIds = faculty.Select(x => x.Id).ToHashSet();

        var availability = context.Availability.AsNoTracking().ToList();
        var slotRules = context.TimeSlotRules.AsNoTracking().Where(x => !x.IsNoTeaching && x.SubjectId.HasValue && x.SectionId.HasValue)
            .Select(x => new TimeSlotRule(x.TimePeriodId, x.SubjectId!.Value, x.SectionId!.Value, x.FacultyId, x.IsLocked)).ToList();
        var preferredLectureRooms = context.SectionLectureRoomPreferences.AsNoTracking()
            .Where(x => sectionIds.Contains(x.SectionId) && roomIds.Contains(x.RoomId) &&
                        x.Room.SpaceType == PhysicalSpaceType.Classroom &&
                        x.Section.SemesterId == x.SemesterId &&
                        x.Semester.Branch.DepartmentId == x.DepartmentId)
            .ToDictionary(x => x.SectionId, x => x.RoomId);
        var sectionDepartmentIds = context.Sections.AsNoTracking()
            .Include(x => x.Semester)
                .ThenInclude(x => x.Branch)
            .Where(x => sectionIds.Contains(x.Id))
            .ToDictionary(x => x.Id, x => x.Semester.Branch.DepartmentId);
        var labZoneByDepartment = context.DepartmentLabZonePreferences.AsNoTracking()
            .Where(x => !string.IsNullOrWhiteSpace(x.ZonePrefix))
            .ToDictionary(x => x.DepartmentId, x => x.ZonePrefix);
        var preferredLabRoomPrefixes = sectionDepartmentIds
            .Where(x => x.Value.HasValue && labZoneByDepartment.ContainsKey(x.Value.Value))
            .ToDictionary(x => x.Key, x => labZoneByDepartment[x.Value!.Value]);

        return new TimetableProblem
        {
            Faculty = faculty,
            Rooms = rooms,
            Periods = periods,
            Offerings = offerings,
            BatchLabOfferings = batchLabOfferings,
            FacultyAvailability = availability.Where(x => facultyIds.Contains(x.ResourceId)).Select(x => new Availability(x.ResourceId, x.TimePeriodId, x.Type)).ToList(),
            TimeSlotRules = slotRules,
            RoomAvailability = availability.Where(x => roomIds.Contains(x.ResourceId)).Select(x => new Availability(x.ResourceId, x.TimePeriodId, x.Type)).ToList(),
            SectionAvailability = availability.Where(x => sectionIds.Contains(x.ResourceId)).Select(x => new Availability(x.ResourceId, x.TimePeriodId, x.Type)).ToList(),
            PreferredLectureRoomBySection = preferredLectureRooms,
            PreferredLabRoomPrefixBySection = preferredLabRoomPrefixes
        };
    }
}

using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using TimetableGenerator.Core;

namespace TimetableGenerator.Data;

/// <summary>Builds solver input exclusively from the configured project database.</summary>
public sealed class PersistedTimetableProblemFactory(AppDbContext context)
{
    public TimetableProblem Create(Guid academicYearId)
    {
        var offeringEntities = context.CourseOfferings.AsNoTracking()
            .Where(x => x.AcademicYearId == academicYearId && x.AcademicYear.IsActive
                && x.IsActive && x.Subject.IsActive && x.Section.IsActive
                && x.Section.Semester.AcademicYearId == academicYearId
                && x.Section.Semester.IsActive && x.Section.Semester.Branch.IsActive)
            .Include(x => x.Subject)
            .Include(x => x.Section).ThenInclude(x => x.Semester).ThenInclude(x => x.Branch)
            .Include(x => x.Faculty)
            .Include(x => x.SecondFaculty)
            .ToList();
        if (offeringEntities.Count == 0)
            throw new InvalidOperationException("Add at least one active course offering before generating a timetable.");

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
            new Section(x.Section.Id, x.Section.Name, x.Section.IsActive, x.Section.SemesterId.ToString(), x.Section.Semester.Branch.Code, x.Section.Semester.Number),
            new Faculty(x.Faculty.Id, x.Faculty.EmployeeCode, x.Faculty.Name, x.Faculty.MinimumWeeklyHours, x.Faculty.TargetWeeklyHours, x.Faculty.MaximumWeeklyHours, x.Faculty.IsActive),
            x.LectureHours, x.LabHours, x.TutorialHours,
            x.SecondFaculty is { } second
                ? new Faculty(second.Id, second.EmployeeCode, second.Name, second.MinimumWeeklyHours, second.TargetWeeklyHours, second.MaximumWeeklyHours, second.IsActive)
                : null)).ToList();
        var batchesBySection = context.LabBatches.AsNoTracking().Where(x => x.IsActive)
            .ToList().Select(x => new LabBatch(x.Id, x.SectionId, x.Name, x.IsActive))
            .GroupBy(x => x.SectionId).ToDictionary(x => x.Key, x => x.ToList());
        var batchLabOfferings = offerings.Where(x => x.LabHours > 0 && batchesBySection.ContainsKey(x.Section.Id))
            .SelectMany(x => batchesBySection[x.Section.Id].Select(batch => new BatchLabOffering(x.Id, batch, x.LabHours))).ToList();
        var rooms = roomEntities.Select(x => new Room(x.Id, x.Name, x.Type, x.IsLab, x.IsActive, x.AllowCombinedLab)).ToList();
        var periods = periodEntities.Select(x => new TimePeriod(x.Id, x.Day, x.PeriodNumber, x.StartTime, x.EndTime, x.IsBreak)).ToList();
        var faculty = context.Faculty.AsNoTracking().Where(x => x.IsActive)
            .Select(x => new Faculty(x.Id, x.EmployeeCode, x.Name, x.MinimumWeeklyHours, x.TargetWeeklyHours, x.MaximumWeeklyHours, x.IsActive)).ToList();
        var activeFacultyIds = faculty.Select(x => x.Id).ToHashSet();
        foreach (var offering in offeringEntities.Where(x => x.LectureHours + x.LabHours + x.TutorialHours > 0))
        {
            var label = $"{offering.Subject.Code} in {offering.Section.Name}";
            if (offering.SecondFacultyId is not Guid secondFacultyId || secondFacultyId == offering.FacultyId)
                throw new InvalidOperationException($"Course Assignments must have two different faculty members selected for {label}. Save that assignment before generating the master timetable.");
            if (!activeFacultyIds.Contains(offering.FacultyId) || !activeFacultyIds.Contains(secondFacultyId))
                throw new InvalidOperationException($"Course Assignments for {label} include inactive faculty. Select two active faculty members and save before generating the master timetable.");
        }
        var cabinRoomIds = context.Faculty.AsNoTracking().Where(x => x.IsActive && x.CabinRoomId.HasValue).Select(x => new { x.Id, CabinRoomId = x.CabinRoomId!.Value }).ToList();
        var cabinRoomNames = context.Rooms.AsNoTracking().Where(x => cabinRoomIds.Select(c => c.CabinRoomId).Contains(x.Id))
            .ToDictionary(x => x.Id, x => x.Name);
        var facultyCabinNumbers = cabinRoomIds
            .Where(x => cabinRoomNames.ContainsKey(x.CabinRoomId))
            .Select(x => (x.Id, Number: System.Text.RegularExpressions.Regex.Match(cabinRoomNames[x.CabinRoomId], @"\d+").Value))
            .Where(x => !string.IsNullOrEmpty(x.Number))
            .ToDictionary(x => x.Id, x => x.Number);
        var sectionIds = offerings.Select(x => x.Section.Id).ToHashSet();
        var roomIds = rooms.Select(x => x.Id).ToHashSet();
        var facultyIds = faculty.Select(x => x.Id).ToHashSet();
        var facultyPreferences = context.FacultyPreferences.AsNoTracking().ToList();
        var facultyPreferenceById = facultyPreferences.ToDictionary(x => x.FacultyId);
        var facultySubjects = context.FacultySubjects.AsNoTracking()
            .Where(x => facultyIds.Contains(x.FacultyId))
            .ToList();
        var programSemesterMappings = context.ProgramSemesterSubjects.AsNoTracking()
            .Select(x => new { x.BranchId, x.SemesterId, x.SubjectId })
            .ToList();
        foreach (var offering in offeringEntities.Where(x => x.LectureHours + x.LabHours + x.TutorialHours > 0))
        {
            var isInCurriculum = programSemesterMappings.Any(mapping =>
                mapping.BranchId == offering.Section.Semester.BranchId &&
                mapping.SemesterId == offering.Section.SemesterId &&
                mapping.SubjectId == offering.SubjectId);
            if (!isInCurriculum)
                throw new InvalidOperationException($"{offering.Subject.Code} is not mapped to the curriculum for {offering.Section.Semester.Branch.Code} semester {offering.Section.Semester.Number}. Update Curriculum and Course Assignments before generating the master timetable.");
        }
        var facultyOfferingEligibilities = offeringEntities
            .Where(offering => programSemesterMappings.Any(mapping => mapping.BranchId == offering.Section.Semester.BranchId &&
                mapping.SemesterId == offering.Section.SemesterId && mapping.SubjectId == offering.SubjectId))
            .SelectMany(offering => facultySubjects.Where(x => x.SubjectId == offering.SubjectId).Select(x => x.FacultyId)
                .Concat(facultyPreferences
                    .Where(x => facultyIds.Contains(x.FacultyId) && PreferenceRank(x, offering.SubjectId).HasValue)
                    .Select(x => x.FacultyId))
                .Concat(new Guid?[] { offering.FacultyId, offering.SecondFacultyId }
                    .Where(facultyId => facultyId.HasValue && facultyIds.Contains(facultyId.Value))
                    .Select(facultyId => facultyId!.Value))
                .Distinct()
                .Select(facultyId => new FacultyOfferingEligibility(
                    facultyId,
                    offering.Id,
                    facultyPreferenceById.TryGetValue(facultyId, out var preference)
                        ? PreferenceRank(preference, offering.SubjectId)
                        : null)))
            .ToList();

        var availability = context.Availability.AsNoTracking().ToList();
        var offeringPairs = offerings.Where(x => x.LectureHours + x.LabHours + x.TutorialHours > 0)
            .Select(x => (x.Section.Id, x.Subject.Id)).ToHashSet();
        var slotRules = context.TimeSlotRules.AsNoTracking().Where(x => !x.IsNoTeaching &&
                x.SubjectId.HasValue && x.SectionId.HasValue && sectionIds.Contains(x.SectionId.Value))
            .Select(x => new TimeSlotRule(x.TimePeriodId, x.SubjectId!.Value, x.SectionId!.Value, x.FacultyId, x.IsLocked))
            .AsEnumerable().Where(x => offeringPairs.Contains((x.SectionId, x.SubjectId))).ToList();
        var offeringIds = offeringEntities.Select(x => x.Id).ToHashSet();
        var lockedEntries = context.TimetableEntries.AsNoTracking()
            .Where(x => x.IsLocked && offeringIds.Contains(x.CourseOfferingId))
            .Include(x => x.CourseOffering).ThenInclude(x => x.Subject)
            .Include(x => x.CourseOffering).ThenInclude(x => x.Section).ThenInclude(x => x.Semester).ThenInclude(x => x.Branch)
            .Include(x => x.CourseOffering).ThenInclude(x => x.Faculty)
            .Include(x => x.FacultyOverride)
            .Include(x => x.Room).Include(x => x.StartTimePeriod).ToList()
            .Select(x =>
            {
                var facultyMember = x.FacultyOverride ?? x.CourseOffering.Faculty;
                var offering = new CourseOffering(x.CourseOffering.Id,
                    new Subject(x.CourseOffering.Subject.Id, x.CourseOffering.Subject.Code, x.CourseOffering.Subject.Name, x.CourseOffering.Subject.DefaultSessionDuration, x.CourseOffering.Subject.RequiresConsecutivePeriods, x.CourseOffering.Subject.RequiredRoomType),
                    new Section(x.CourseOffering.Section.Id, x.CourseOffering.Section.Name, x.CourseOffering.Section.IsActive, x.CourseOffering.Section.SemesterId.ToString(), x.CourseOffering.Section.Semester.Branch.Code, x.CourseOffering.Section.Semester.Number),
                    new Faculty(facultyMember.Id, facultyMember.EmployeeCode, facultyMember.Name, facultyMember.MinimumWeeklyHours, facultyMember.TargetWeeklyHours, facultyMember.MaximumWeeklyHours, facultyMember.IsActive),
                    x.CourseOffering.LectureHours, x.CourseOffering.LabHours, x.CourseOffering.TutorialHours);
                var room = new Room(x.Room.Id, x.Room.Name, x.Room.Type, x.Room.IsLab, x.Room.IsActive, x.Room.AllowCombinedLab);
                var period = new TimePeriod(x.StartTimePeriod.Id, x.StartTimePeriod.Day, x.StartTimePeriod.PeriodNumber, x.StartTimePeriod.StartTime, x.StartTimePeriod.EndTime, x.StartTimePeriod.IsBreak);
                var lockedBatches = ResolveLockedBatches(x, batchesBySection);
                return new TimetableEntry(x.Id, offering, room, period, x.Duration, x.SessionType, true, x.Source,
                    Batch: lockedBatches.Count == 1 ? lockedBatches[0] : null,
                    CombinedBatches: lockedBatches.Count > 1 ? lockedBatches : null);
            }).ToList();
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
            EnforceFacultyQualifications = true,
            FacultyOfferingEligibilities = facultyOfferingEligibilities,
            Rooms = rooms,
            Periods = periods,
            Offerings = offerings,
            BatchLabOfferings = batchLabOfferings,
            FacultyAvailability = availability.Where(x => facultyIds.Contains(x.ResourceId)).Select(x => new Availability(x.ResourceId, x.TimePeriodId, x.Type)).ToList(),
            TimeSlotRules = slotRules,
            LockedEntries = lockedEntries,
            RoomAvailability = availability.Where(x => roomIds.Contains(x.ResourceId)).Select(x => new Availability(x.ResourceId, x.TimePeriodId, x.Type)).ToList(),
            SectionAvailability = availability.Where(x => sectionIds.Contains(x.ResourceId)).Select(x => new Availability(x.ResourceId, x.TimePeriodId, x.Type)).ToList(),
            PreferredLectureRoomBySection = preferredLectureRooms,
            PreferredLabRoomPrefixBySection = preferredLabRoomPrefixes,
            FacultyCabinNumberById = facultyCabinNumbers
        };
    }

    private static int? PreferenceRank(FacultyPreferenceEntity preference, Guid subjectId)
    {
        if (preference.Preference1SubjectId == subjectId) return 1;
        if (preference.Preference2SubjectId == subjectId) return 2;
        if (preference.Preference3SubjectId == subjectId) return 3;
        if (preference.Preference4SubjectId == subjectId) return 4;
        if (preference.Preference5SubjectId == subjectId) return 5;
        return null;
    }

    private static List<LabBatch> ResolveLockedBatches(TimetableEntryEntity entry, Dictionary<Guid, List<LabBatch>> batchesBySection)
    {
        if (entry.SessionType != SessionType.Lab || !batchesBySection.TryGetValue(entry.CourseOffering.SectionId, out var sectionBatches)) return [];
        if (string.IsNullOrWhiteSpace(entry.BatchNamesJson))
            return sectionBatches.Count == 1 ? [sectionBatches[0]] : [];

        try
        {
            var names = JsonSerializer.Deserialize<string[]>(entry.BatchNamesJson) ?? [];
            return names.Select(name => sectionBatches.FirstOrDefault(batch => string.Equals(batch.Name, name, StringComparison.OrdinalIgnoreCase)))
                .Where(batch => batch is not null)
                .Cast<LabBatch>()
                .DistinctBy(batch => batch.Id)
                .ToList();
        }
        catch (JsonException)
        {
            return sectionBatches.Count == 1 ? [sectionBatches[0]] : [];
        }
    }
}

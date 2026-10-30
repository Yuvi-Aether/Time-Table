using Microsoft.EntityFrameworkCore;

namespace TimetableGenerator.Data;

/// <summary>SQLite persistence boundary for a single timetable project.</summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AcademicYearEntity> AcademicYears => Set<AcademicYearEntity>();
    public DbSet<DepartmentEntity> Departments => Set<DepartmentEntity>();
    public DbSet<AcademicDivisionEntity> AcademicDivisions => Set<AcademicDivisionEntity>();
    public DbSet<AcademicBatchEntity> AcademicBatches => Set<AcademicBatchEntity>();
    public DbSet<BuildingEntity> Buildings => Set<BuildingEntity>();
    public DbSet<BranchEntity> Branches => Set<BranchEntity>();
    public DbSet<SemesterEntity> Semesters => Set<SemesterEntity>();
    public DbSet<SectionEntity> Sections => Set<SectionEntity>();
    public DbSet<LabBatchEntity> LabBatches => Set<LabBatchEntity>();
    public DbSet<FacultyEntity> Faculty => Set<FacultyEntity>();
    public DbSet<SubjectEntity> Subjects => Set<SubjectEntity>();
    public DbSet<ProgramSemesterSubjectEntity> ProgramSemesterSubjects => Set<ProgramSemesterSubjectEntity>();
    public DbSet<FacultySubjectEntity> FacultySubjects => Set<FacultySubjectEntity>();
    public DbSet<FacultyPreferenceEntity> FacultyPreferences => Set<FacultyPreferenceEntity>();
    public DbSet<RoomEntity> Rooms => Set<RoomEntity>();
    public DbSet<SectionLectureRoomPreferenceEntity> SectionLectureRoomPreferences => Set<SectionLectureRoomPreferenceEntity>();
    public DbSet<DepartmentLabZonePreferenceEntity> DepartmentLabZonePreferences => Set<DepartmentLabZonePreferenceEntity>();
    public DbSet<TimePeriodEntity> TimePeriods => Set<TimePeriodEntity>();
    public DbSet<CourseOfferingEntity> CourseOfferings => Set<CourseOfferingEntity>();
    public DbSet<AvailabilityEntity> Availability => Set<AvailabilityEntity>();
    public DbSet<TimeSlotRuleEntity> TimeSlotRules => Set<TimeSlotRuleEntity>();
    public DbSet<TimetableEntryEntity> TimetableEntries => Set<TimetableEntryEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<AcademicYearEntity>().HasIndex(x => x.Name).IsUnique();
        modelBuilder.Entity<DepartmentEntity>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<BuildingEntity>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<FacultyEntity>().HasIndex(x => x.EmployeeCode).IsUnique();
        modelBuilder.Entity<SubjectEntity>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<RoomEntity>().HasIndex(x => new { x.Name, x.SpaceType }).IsUnique();
        modelBuilder.Entity<RoomEntity>().HasIndex(x => x.PreferredDepartmentId);
        modelBuilder.Entity<SectionLectureRoomPreferenceEntity>().HasIndex(x => new { x.DepartmentId, x.SemesterId, x.SectionId }).IsUnique();
        modelBuilder.Entity<DepartmentLabZonePreferenceEntity>().HasIndex(x => x.DepartmentId).IsUnique();
        modelBuilder.Entity<TimePeriodEntity>().HasIndex(x => new { x.Day, x.PeriodNumber }).IsUnique();
        modelBuilder.Entity<FacultySubjectEntity>().HasKey(x => new { x.FacultyId, x.SubjectId });
        modelBuilder.Entity<FacultyPreferenceEntity>().HasKey(x => x.FacultyId);
        modelBuilder.Entity<AvailabilityEntity>().HasIndex(x => new { x.ResourceId, x.TimePeriodId }).IsUnique();

        // These names are part of the established SQLite schema. Keep them explicit
        // so EF conventions cannot create similarly named parallel tables.
        modelBuilder.Entity<AcademicYearEntity>().ToTable("AcademicYears");
        modelBuilder.Entity<DepartmentEntity>().ToTable("Departments");
        modelBuilder.Entity<AcademicDivisionEntity>().ToTable("AcademicDivisions");
        modelBuilder.Entity<AcademicBatchEntity>().ToTable("AcademicBatches");
        modelBuilder.Entity<BuildingEntity>().ToTable("Buildings");
        modelBuilder.Entity<BranchEntity>().ToTable("Branches");
        modelBuilder.Entity<SemesterEntity>().ToTable("Semesters");
        modelBuilder.Entity<SectionEntity>().ToTable("Sections");
        modelBuilder.Entity<SubjectEntity>().ToTable("Subjects");
        modelBuilder.Entity<RoomEntity>().ToTable("Room", t => t.HasCheckConstraint("CK_Room_CabinCapacity", "CabinCapacity > 0"));
        modelBuilder.Entity<CourseOfferingEntity>().ToTable("CourseOfferings");
        modelBuilder.Entity<TimePeriodEntity>().ToTable("TimePeriods");
        modelBuilder.Entity<TimetableEntryEntity>().ToTable("TimetableEntries");
        modelBuilder.Entity<AvailabilityEntity>().ToTable("Availability");
        modelBuilder.Entity<TimeSlotRuleEntity>().ToTable("TimeSlotRules");
        modelBuilder.Entity<FacultySubjectEntity>().ToTable("FacultySubjects");
        modelBuilder.Entity<FacultyPreferenceEntity>().ToTable("FacultyPreferences");

        modelBuilder.Entity<FacultyEntity>().ToTable(t => t.HasCheckConstraint("CK_Faculty_LoadRange", "MinimumWeeklyHours <= TargetWeeklyHours AND TargetWeeklyHours <= MaximumWeeklyHours"));
        modelBuilder.Entity<LabBatchEntity>().ToTable("LabBatch");
        modelBuilder.Entity<SectionLectureRoomPreferenceEntity>().ToTable("SectionLectureRoomPreference");
        modelBuilder.Entity<DepartmentLabZonePreferenceEntity>().ToTable("DepartmentLabZonePreference");
        modelBuilder.Entity<CourseOfferingEntity>().ToTable(t => t.HasCheckConstraint("CK_Offering_Hours", "LectureHours >= 0 AND LabHours >= 0 AND TutorialHours >= 0"));

        modelBuilder.Entity<FacultySubjectEntity>().HasOne(x => x.Faculty).WithMany(x => x.Subjects).HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<TimeSlotRuleEntity>().HasOne(x => x.Faculty).WithMany().HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Cascade).IsRequired(false);
        modelBuilder.Entity<FacultySubjectEntity>().HasOne(x => x.Subject).WithMany(x => x.Faculty).HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<FacultyPreferenceEntity>().HasOne(x => x.Faculty).WithOne().HasForeignKey<FacultyPreferenceEntity>(x => x.FacultyId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<FacultyPreferenceEntity>().HasOne(x => x.Preference1Subject).WithMany().HasForeignKey(x => x.Preference1SubjectId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<FacultyPreferenceEntity>().HasOne(x => x.Preference2Subject).WithMany().HasForeignKey(x => x.Preference2SubjectId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<FacultyPreferenceEntity>().HasOne(x => x.Preference3Subject).WithMany().HasForeignKey(x => x.Preference3SubjectId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<FacultyPreferenceEntity>().HasOne(x => x.Preference4Subject).WithMany().HasForeignKey(x => x.Preference4SubjectId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<FacultyPreferenceEntity>().HasOne(x => x.Preference5Subject).WithMany().HasForeignKey(x => x.Preference5SubjectId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<BranchEntity>().HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<AcademicDivisionEntity>().HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AcademicDivisionEntity>().HasIndex(x => new { x.DepartmentId, x.Name }).IsUnique();
        modelBuilder.Entity<AcademicBatchEntity>().HasOne(x => x.Division).WithMany(x => x.Batches).HasForeignKey(x => x.DivisionId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<AcademicBatchEntity>().HasIndex(x => new { x.DivisionId, x.Name }).IsUnique();
        modelBuilder.Entity<RoomEntity>().HasOne(x => x.PreferredDepartment).WithMany().HasForeignKey(x => x.PreferredDepartmentId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<SectionLectureRoomPreferenceEntity>().HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SectionLectureRoomPreferenceEntity>().HasOne(x => x.Semester).WithMany().HasForeignKey(x => x.SemesterId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SectionLectureRoomPreferenceEntity>().HasOne(x => x.Section).WithMany().HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SectionLectureRoomPreferenceEntity>().HasOne(x => x.Room).WithMany().HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DepartmentLabZonePreferenceEntity>().HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CourseOfferingEntity>().HasOne(x => x.Faculty).WithMany().HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CourseOfferingEntity>().HasOne(x => x.SecondFaculty).WithMany().HasForeignKey(x => x.SecondFacultyId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CourseOfferingEntity>().HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CourseOfferingEntity>().HasOne(x => x.Section).WithMany().HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CourseOfferingEntity>().HasOne(x => x.AcademicYear).WithMany().HasForeignKey(x => x.AcademicYearId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LabBatchEntity>().HasOne(x => x.Section).WithMany().HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<LabBatchEntity>().HasIndex(x => new { x.SectionId, x.Name }).IsUnique();
        modelBuilder.Entity<ProgramSemesterSubjectEntity>().HasIndex(x => new { x.BranchId, x.SemesterId, x.SubjectId }).IsUnique();
        modelBuilder.Entity<ProgramSemesterSubjectEntity>().HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ProgramSemesterSubjectEntity>().HasOne(x => x.Semester).WithMany().HasForeignKey(x => x.SemesterId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ProgramSemesterSubjectEntity>().HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        
        modelBuilder.Entity<TimetableEntryEntity>().HasOne(x => x.CourseOffering).WithMany().HasForeignKey(x => x.CourseOfferingId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<TimetableEntryEntity>().HasOne(x => x.FacultyOverride).WithMany().HasForeignKey(x => x.FacultyOverrideId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<TimetableEntryEntity>().HasOne(x => x.Room).WithMany().HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<TimetableEntryEntity>().HasOne(x => x.StartTimePeriod).WithMany().HasForeignKey(x => x.StartTimePeriodId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<TimeSlotRuleEntity>().HasOne(x => x.TimePeriod).WithMany().HasForeignKey(x => x.TimePeriodId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<TimeSlotRuleEntity>().HasOne(x => x.Faculty).WithMany().HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<TimeSlotRuleEntity>().HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<TimeSlotRuleEntity>().HasOne(x => x.Semester).WithMany().HasForeignKey(x => x.SemesterId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<TimeSlotRuleEntity>().HasOne(x => x.Section).WithMany().HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<TimeSlotRuleEntity>().HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<TimeSlotRuleEntity>().HasIndex(x => new { x.TimePeriodId, x.FacultyId });
        modelBuilder.Entity<TimetableEntryEntity>().HasIndex(x => new { x.CourseOfferingId, x.SessionType, x.StartTimePeriodId }).IsUnique(false);
        modelBuilder.Entity<TimetableEntryEntity>().ToTable(t => t.HasCheckConstraint("CK_TimetableEntry_Duration", "Duration > 0"));
    }
}

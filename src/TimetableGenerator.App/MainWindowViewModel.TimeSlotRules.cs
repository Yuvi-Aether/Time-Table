using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public sealed partial class MainWindowViewModel
{
    private RuleAudienceOption? _selectedRuleAudience;
    private SemesterEntity? _selectedRuleSemester;
    private FacultyEntity? _selectedRuleFaculty;
    private SlotRuleSubjectOption? _selectedRuleSubject;
    private FacultyEntity? _selectedRuleTeacher;
    private bool _updatingRuleFaculty;
    private SlotRuleSectionOption? _selectedRuleSection;
    private SlotRuleDisplay? _selectedSavedSlotRule;
    private SlotTimetableEntryOption? _selectedSlotAssignmentEntry;
    private FacultyAssignmentOption? _selectedSlotAssignmentFaculty;
    private string _selectedRuleKind = "Soft";
    private string _selectedRuleDay = "Monday";
    private string _slotAssignmentMessage = "Choose a scheduled cell to assign faculty here.";

    public ObservableCollection<RuleAudienceOption> RuleAudiences { get; } = [];
    public ObservableCollection<SemesterEntity> RuleSemesters { get; } = [];
    public ObservableCollection<FacultyEntity> RuleFacultyMembers { get; } = [];
    public ObservableCollection<SlotRuleSectionOption> RuleSections { get; } = [];
    public ObservableCollection<SlotRuleSubjectOption> RuleSubjects { get; } = [];
    public ObservableCollection<SlotRuleDisplay> SavedSlotRules { get; } = [];
    public ObservableCollection<SlotTimetableEntryOption> SlotAssignmentEntries { get; } = [];
    public ObservableCollection<FacultyAssignmentOption> SlotAssignmentFacultyOptions { get; } = [];
    public IReadOnlyList<string> RuleKinds { get; } = ["Soft", "Lock"];
    public IReadOnlyList<string> RuleDays { get; } = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];
    public ICommand SaveSlotRuleCommand { get; private set; } = null!;
    public ICommand DeleteSlotRuleCommand { get; private set; } = null!;
    public ICommand SaveSlotFacultyAssignmentCommand { get; private set; } = null!;
    public ICommand RemoveSlotFacultyAssignmentCommand { get; private set; } = null!;

    public RuleAudienceOption? SelectedRuleAudience
    {
        get => _selectedRuleAudience;
        set
        {
            if (ReferenceEquals(_selectedRuleAudience, value)) return;
            _selectedRuleAudience = value;
            NotifyRuleSelectionChanged();
            SelectedRuleSemester = null;
            SelectedRuleFaculty = null;
            RuleSemesters.Clear();
            RuleFacultyMembers.Clear();
            RuleSections.Clear();
            RuleSubjects.Clear();
            if (value?.Kind == "Branch")
            {
                LoadSemesters(value.BranchId);
            }
            else if (value?.Kind == "Faculty")
                foreach (var faculty in LoadActiveFaculty()) RuleFacultyMembers.Add(faculty);
            LoadSavedSlotRules();
            RefreshSlotContextDisplay();
            RefreshSlotFacultyAssignmentOptions();
        }
    }

    public SemesterEntity? SelectedRuleSemester
    {
        get => _selectedRuleSemester;
        set
        {
            if (Equals(_selectedRuleSemester?.Id, value?.Id)) return;
            _selectedRuleSemester = value;
            PropertyChanged?.Invoke(this, new(nameof(SelectedRuleSemester)));
            PropertyChanged?.Invoke(this, new(nameof(RuleContextLabel)));
            PropertyChanged?.Invoke(this, new(nameof(ShowRuleSubject)));
            PropertyChanged?.Invoke(this, new(nameof(ShowRuleTeacher)));
            PropertyChanged?.Invoke(this, new(nameof(RuleTeacherLabel)));
            LoadBranchRuleSubjects();
            LoadSectionsForRule();
            SelectedRuleTeacher = null;
            SelectedRuleSection = RuleSections.Count == 1 ? RuleSections[0] : null;
            RefreshSlotContextDisplay();
            RefreshSlotFacultyAssignmentOptions();
        }
    }

    public FacultyEntity? SelectedRuleFaculty
    {
        get => _selectedRuleFaculty;
        set
        {
            if (Equals(_selectedRuleFaculty?.Id, value?.Id)) return;
            _selectedRuleFaculty = value;
            PropertyChanged?.Invoke(this, new(nameof(SelectedRuleFaculty)));
            PropertyChanged?.Invoke(this, new(nameof(RuleContextLabel)));
            PropertyChanged?.Invoke(this, new(nameof(ShowRuleSubject)));
            LoadFacultyRuleSubjects();
            LoadSectionsForRule();
            SelectedRuleSection = null;
            SelectedRuleTeacher = null;
            RefreshSlotContextDisplay();
            RefreshSlotFacultyAssignmentOptions();
        }
    }

    private void RefreshBranchRuleFaculty()
    {
        if (!IsBranchRuleScope) return;
        if (SelectedRuleSemester == null || SelectedRuleSection == null || SelectedRuleSubject?.SubjectId is not Guid subjectId)
        {
            _updatingRuleFaculty = true;
            try { RuleFacultyMembers.Clear(); SelectedRuleTeacher = null; }
            finally { _updatingRuleFaculty = false; }
            return;
        }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var assignments = db.CourseOfferings.AsNoTracking()
            .Where(x => x.IsActive && x.Subject.IsActive && x.SectionId == SelectedRuleSection.Id && x.SubjectId == subjectId)
            .Select(x => new { x.FacultyId, x.SecondFacultyId }).ToList();
        var facultyIds = assignments.SelectMany(x => x.SecondFacultyId is Guid second
                ? new[] { x.FacultyId, second }
                : new[] { x.FacultyId }).ToHashSet();
        var eligible = db.Faculty.AsNoTracking().Where(x => x.IsActive && facultyIds.Contains(x.Id)).OrderBy(x => x.Name).ToList();
        _updatingRuleFaculty = true;
        try
        {
            RuleFacultyMembers.Clear();
            foreach (var faculty in eligible) RuleFacultyMembers.Add(faculty);
            if (SelectedRuleTeacher == null || !facultyIds.Contains(SelectedRuleTeacher.Id)) SelectedRuleTeacher = eligible.FirstOrDefault();
        }
        finally { _updatingRuleFaculty = false; }
    }

    public SlotRuleSubjectOption? SelectedRuleSubject
    {
        get => _selectedRuleSubject;
        set
        {
            if (Equals(_selectedRuleSubject, value)) return;
            _selectedRuleSubject = value;
            PropertyChanged?.Invoke(this, new(nameof(SelectedRuleSubject)));
            PropertyChanged?.Invoke(this, new(nameof(IsNoTeachingRule)));
            PropertyChanged?.Invoke(this, new(nameof(ShowRuleTeacher)));
            PropertyChanged?.Invoke(this, new(nameof(RuleTeacherLabel)));
            PropertyChanged?.Invoke(this, new(nameof(ShowRuleSection)));
            PropertyChanged?.Invoke(this, new(nameof(HighlightedRuleSubjectId)));
            if (value?.IsNoTeaching == true)
            {
                SelectedRuleSection = null;
                if (IsBranchRuleScope)
                {
                    RuleFacultyMembers.Clear();
                    foreach (var faculty in LoadActiveFaculty()) RuleFacultyMembers.Add(faculty);
                }
            }
            else if (IsBranchRuleScope) RefreshBranchRuleFaculty();
            RefreshSlotContextDisplay();
            RefreshSlotFacultyAssignmentOptions();
        }
    }

    public FacultyEntity? SelectedRuleTeacher { get => _selectedRuleTeacher; set { _selectedRuleTeacher = value; PropertyChanged?.Invoke(this, new(nameof(SelectedRuleTeacher))); if (!_updatingRuleFaculty) { RefreshSlotContextDisplay(); RefreshSlotFacultyAssignmentOptions(); } } }
    public SlotRuleSectionOption? SelectedRuleSection { get => _selectedRuleSection; set { _selectedRuleSection = value; PropertyChanged?.Invoke(this, new(nameof(SelectedRuleSection))); if (IsBranchRuleScope) RefreshBranchRuleFaculty(); RefreshSlotContextDisplay(); RefreshSlotFacultyAssignmentOptions(); } }
    public SlotRuleDisplay? SelectedSavedSlotRule { get => _selectedSavedSlotRule; set { _selectedSavedSlotRule = value; PropertyChanged?.Invoke(this, new(nameof(SelectedSavedSlotRule))); } }
    public string SelectedRuleKind { get => _selectedRuleKind; set { _selectedRuleKind = value; PropertyChanged?.Invoke(this, new(nameof(SelectedRuleKind))); } }
    public string SelectedRuleDay { get => _selectedRuleDay; set { _selectedRuleDay = value; PropertyChanged?.Invoke(this, new(nameof(SelectedRuleDay))); PropertyChanged?.Invoke(this, new(nameof(SelectedSlotDescription))); RefreshSlotFacultyAssignmentOptions(); } }
    public SlotTimetableEntryOption? SelectedSlotAssignmentEntry
    {
        get => _selectedSlotAssignmentEntry;
        set
        {
            if (_selectedSlotAssignmentEntry?.EntryId == value?.EntryId) return;
            _selectedSlotAssignmentEntry = value;
            PropertyChanged?.Invoke(this, new(nameof(SelectedSlotAssignmentEntry)));
            LoadSlotAssignmentFacultyOptions();
        }
    }
    public FacultyAssignmentOption? SelectedSlotAssignmentFaculty
    {
        get => _selectedSlotAssignmentFaculty;
        set
        {
            if (_selectedSlotAssignmentFaculty?.FacultyId == value?.FacultyId) return;
            _selectedSlotAssignmentFaculty = value;
            PropertyChanged?.Invoke(this, new(nameof(SelectedSlotAssignmentFaculty)));
            PropertyChanged?.Invoke(this, new(nameof(CanSaveSlotFacultyAssignment)));
        }
    }
    public string SlotAssignmentMessage { get => _slotAssignmentMessage; private set { _slotAssignmentMessage = value; PropertyChanged?.Invoke(this, new(nameof(SlotAssignmentMessage))); } }
    public bool CanSaveSlotFacultyAssignment => CanEditTimeSlots && SelectedSlotAssignmentEntry is not null && SelectedSlotAssignmentFaculty is not null;
    public bool CanRemoveSlotFacultyAssignment => CanEditTimeSlots && SelectedSlotAssignmentEntry?.FacultyId is not null;
    public bool IsMainRuleScope => _selectedRuleAudience?.Kind == "Main";
    public bool IsBranchRuleScope => _selectedRuleAudience?.Kind == "Branch";
    public bool IsFacultyRuleScope => _selectedRuleAudience?.Kind == "Faculty";
    public bool ShowRuleSemester => IsBranchRuleScope;
    public bool ShowRuleFaculty => IsFacultyRuleScope;
    public bool IsNoTeachingRule => _selectedRuleSubject?.IsNoTeaching == true;
    public bool ShowRuleSubject => (IsBranchRuleScope && _selectedRuleSemester != null) || (IsFacultyRuleScope && _selectedRuleFaculty != null);
    public bool ShowRuleTeacher => IsBranchRuleScope && _selectedRuleSemester != null && IsNoTeachingRule;
    public string RuleTeacherLabel => IsNoTeachingRule ? "Faculty member" : "";
    public bool ShowRuleSection => !IsNoTeachingRule && _selectedRuleSubject != null && ((IsBranchRuleScope && _selectedRuleSemester != null) || (IsFacultyRuleScope && _selectedRuleFaculty != null));
    public Guid? HighlightedRuleSubjectId => IsNoTeachingRule ? null : SelectedRuleSubject?.SubjectId;
    public bool CanEditTimeSlots => !IsMainRuleScope;
    public string RuleContextLabel => IsBranchRuleScope
        ? $"{SelectedRuleAudience?.Label} · {SelectedRuleSemester?.Name ?? "Select semester"}"
        : IsFacultyRuleScope
            ? $"Faculty · {SelectedRuleFaculty?.EmployeeCode ?? "—"} · {SelectedRuleFaculty?.Name ?? "Select faculty"}"
            : "Main schedule";
    public string SelectedSlotDescription => SelectedTimeSlot == null
        ? "No slot selected"
        : $"{SelectedRuleDay} · {SelectedTimeSlot.TimeRange}";

    public void SelectTimeSlotCell(TimeSlotRow row, string day)
    {
        SelectedTimeSlot = row;
        SelectedRuleDay = day;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedSlotDescription)));
        RefreshSlotFacultyAssignmentOptions();
    }

    private void InitializeTimeSlotRules()
    {
        SaveSlotRuleCommand = new DelegateCommand(SaveSlotRule);
        DeleteSlotRuleCommand = new DelegateCommand(DeleteSelectedSlotRule);
        SaveSlotFacultyAssignmentCommand = new DelegateCommand(SaveSlotFacultyAssignment);
        RemoveSlotFacultyAssignmentCommand = new DelegateCommand(RemoveSlotFacultyAssignment);
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        RuleAudiences.Add(new RuleAudienceOption("Main", "Main", null));
        foreach (var branch in db.Branches.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name))
            RuleAudiences.Add(new RuleAudienceOption("Branch", branch.Name, branch.Id));
        RuleAudiences.Add(new RuleAudienceOption("Faculty", "Faculty", null));
        SelectedRuleAudience = RuleAudiences.FirstOrDefault();
        LoadSavedSlotRules();
    }

    private void RefreshSlotFacultyAssignmentOptions()
    {
        var previousEntryId = _selectedSlotAssignmentEntry?.EntryId;
        SlotAssignmentEntries.Clear();
        SlotAssignmentFacultyOptions.Clear();
        _selectedSlotAssignmentEntry = null;
        _selectedSlotAssignmentFaculty = null;
        PropertyChanged?.Invoke(this, new(nameof(SelectedSlotAssignmentEntry)));
        PropertyChanged?.Invoke(this, new(nameof(SelectedSlotAssignmentFaculty)));
        PropertyChanged?.Invoke(this, new(nameof(CanSaveSlotFacultyAssignment)));
        PropertyChanged?.Invoke(this, new(nameof(CanRemoveSlotFacultyAssignment)));

        if (!CanEditTimeSlots)
        {
            SlotAssignmentMessage = "Select a branch or faculty context to assign faculty to a timetable cell.";
            return;
        }
        if (SelectedTimeSlot is null)
        {
            SlotAssignmentMessage = "Select a day and time cell in the grid first.";
            return;
        }
        if (IsNoTeachingRule)
        {
            SlotAssignmentMessage = "Choose a subject, not No teaching, to assign faculty.";
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var period = db.TimePeriods.AsNoTracking().FirstOrDefault(x => x.Day == SelectedRuleDay && x.PeriodNumber == SelectedTimeSlot.Number && !x.IsBreak);
        if (period is null)
        {
            SlotAssignmentMessage = "The selected time cell is not a teaching period.";
            return;
        }

        var academicYearId = SelectedRuleSemester?.AcademicYearId ?? SelectedTimetableAcademicYear?.Id;
        var query = db.TimetableEntries.AsNoTracking()
            .Where(x => x.StartTimePeriodId == period.Id && x.CourseOffering.AcademicYearId == academicYearId
                && x.CourseOffering.AcademicYear.IsActive && x.CourseOffering.IsActive
                && x.CourseOffering.Subject.IsActive && x.CourseOffering.Section.IsActive);
        if (IsBranchRuleScope && SelectedRuleAudience?.BranchId is Guid branchId)
            query = query.Where(x => x.CourseOffering.Section.Semester.BranchId == branchId);
        if (SelectedRuleSemester is not null)
            query = query.Where(x => x.CourseOffering.Section.SemesterId == SelectedRuleSemester.Id);
        if (SelectedRuleSection is not null)
            query = query.Where(x => x.CourseOffering.SectionId == SelectedRuleSection.Id);
        if (SelectedRuleSubject?.SubjectId is Guid subjectId)
            query = query.Where(x => x.CourseOffering.SubjectId == subjectId);

        var entries = query
            .Include(x => x.CourseOffering).ThenInclude(x => x.Subject)
            .Include(x => x.CourseOffering).ThenInclude(x => x.Section).ThenInclude(x => x.Semester).ThenInclude(x => x.Branch)
            .Include(x => x.CourseOffering).ThenInclude(x => x.Faculty)
            .Include(x => x.FacultyOverride)
            .Include(x => x.Room)
            .ToList();
        foreach (var entry in entries)
        {
            var section = entry.CourseOffering.Section;
            var facultyName = entry.FacultyOverride?.Name ?? "Unassigned";
            var branch = section.Semester.Branch.Code;
            var label = $"{branch} S{section.Semester.Number} {section.Name} · {entry.CourseOffering.Subject.Code} — {entry.CourseOffering.Subject.Name} · {entry.Room.Name} · {facultyName}";
            SlotAssignmentEntries.Add(new SlotTimetableEntryOption(entry.Id, entry.FacultyOverrideId, label));
        }

        var preferredEntry = SlotAssignmentEntries.FirstOrDefault(x => x.EntryId == previousEntryId)
            ?? (SlotAssignmentEntries.Count == 1 ? SlotAssignmentEntries[0] : null);
        if (preferredEntry is not null) SelectedSlotAssignmentEntry = preferredEntry;
        else SlotAssignmentMessage = SlotAssignmentEntries.Count == 0
            ? "No scheduled class matches this day, time, branch, class, and subject. Generate a timetable first or adjust the filters."
            : "Choose the scheduled class to assign faculty.";
    }

    private void LoadSlotAssignmentFacultyOptions()
    {
        SlotAssignmentFacultyOptions.Clear();
        var entry = _selectedSlotAssignmentEntry;
        if (entry is null)
        {
            SlotAssignmentMessage = "Choose a scheduled class to assign faculty here.";
            PropertyChanged?.Invoke(this, new(nameof(CanSaveSlotFacultyAssignment)));
            PropertyChanged?.Invoke(this, new(nameof(CanRemoveSlotFacultyAssignment)));
            return;
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var option in new FacultyAssignmentService(db).GetEligibleFaculty(entry.EntryId))
            SlotAssignmentFacultyOptions.Add(option);
        var preferredId = entry.FacultyId ?? SelectedRuleFaculty?.Id ?? SelectedRuleTeacher?.Id;
        SelectedSlotAssignmentFaculty = SlotAssignmentFacultyOptions.FirstOrDefault(x => x.FacultyId == preferredId);
        PropertyChanged?.Invoke(this, new(nameof(CanRemoveSlotFacultyAssignment)));
        SlotAssignmentMessage = SlotAssignmentFacultyOptions.Count == 0
            ? "No eligible faculty are mapped to this subject. Add a subject qualification before assigning faculty."
            : entry.FacultyId is null ? "Choose an eligible faculty member, then save the assignment." : "Choose a faculty member to change the assignment, or remove it.";
    }

    private void SaveSlotFacultyAssignment()
    {
        if (SelectedSlotAssignmentEntry is null || SelectedSlotAssignmentFaculty is null)
        {
            SlotAssignmentMessage = "Select a scheduled class and an eligible faculty member first.";
            return;
        }
        if (!SaveFacultyAssignment(SelectedSlotAssignmentEntry.EntryId, SelectedSlotAssignmentFaculty.FacultyId, out var message))
        {
            SlotAssignmentMessage = message;
            return;
        }
        TimeSlotMessage = message;
        LoadTimetableEntries();
        RefreshSlotContextDisplay();
        RefreshSlotFacultyAssignmentOptions();
    }

    private void RemoveSlotFacultyAssignment()
    {
        if (SelectedSlotAssignmentEntry is not { FacultyId: not null } entry)
        {
            SlotAssignmentMessage = "The selected timetable cell has no faculty assignment to remove.";
            return;
        }
        if (!SaveFacultyAssignment(entry.EntryId, null, out var message))
        {
            SlotAssignmentMessage = message;
            return;
        }
        TimeSlotMessage = message;
        LoadTimetableEntries();
        RefreshSlotContextDisplay();
        RefreshSlotFacultyAssignmentOptions();
    }

    private void NotifyRuleSelectionChanged()
    {
        foreach (var property in new[] { nameof(SelectedRuleAudience), nameof(IsMainRuleScope), nameof(IsBranchRuleScope), nameof(IsFacultyRuleScope), nameof(ShowRuleSemester), nameof(ShowRuleFaculty), nameof(ShowRuleSubject), nameof(ShowRuleTeacher), nameof(ShowRuleSection), nameof(CanEditTimeSlots), nameof(RuleContextLabel) })
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }

    private void LoadSemesters(Guid? branchId)
    {
        if (branchId == null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var semester in db.Semesters.AsNoTracking().Include(x => x.AcademicYear)
                     .Where(x => x.BranchId == branchId && x.IsActive && x.AcademicYear.IsActive).OrderBy(x => x.Number))
            RuleSemesters.Add(semester);
    }

    private List<FacultyEntity> LoadActiveFaculty()
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        return db.Faculty.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).ToList();
    }

    private void LoadBranchRuleSubjects()
    {
        RuleSubjects.Clear();
        if (!IsBranchRuleScope || SelectedRuleAudience?.BranchId is not Guid branchId || SelectedRuleSemester is null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var subject in db.ProgramSemesterSubjects.AsNoTracking().Include(x => x.Subject)
                     .Where(x => x.BranchId == branchId && x.SemesterId == SelectedRuleSemester.Id && x.Subject.IsActive)
                     .OrderBy(x => x.Subject.Code).Select(x => x.Subject).Distinct())
            RuleSubjects.Add(new SlotRuleSubjectOption(subject.Id, subject.Code, subject.Name, false));
        RuleSubjects.Add(SlotRuleSubjectOption.NoTeaching);
        SelectedRuleSubject = null;
    }

    private void LoadFacultyRuleSubjects()
    {
        RuleSubjects.Clear();
        if (!IsFacultyRuleScope || SelectedRuleFaculty is null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var preference = db.FacultyPreferences.AsNoTracking().Where(x => x.FacultyId == SelectedRuleFaculty.Id)
            .Select(x => new { x.Preference1SubjectId, x.Preference2SubjectId, x.Preference3SubjectId, x.Preference4SubjectId, x.Preference5SubjectId }).FirstOrDefault();
        if (preference != null)
        {
            var ids = new[] { preference.Preference1SubjectId, preference.Preference2SubjectId, preference.Preference3SubjectId, preference.Preference4SubjectId, preference.Preference5SubjectId }
                .Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToArray();
            foreach (var subject in db.Subjects.AsNoTracking().Where(x => ids.Contains(x.Id) && x.IsActive).OrderBy(x => x.Code))
                RuleSubjects.Add(new SlotRuleSubjectOption(subject.Id, subject.Code, subject.Name, false));
        }
        RuleSubjects.Add(SlotRuleSubjectOption.NoTeaching);
        SelectedRuleSubject = null;
    }

    private void LoadSectionsForRule()
    {
        RuleSections.Clear();
        if (IsBranchRuleScope && SelectedRuleSemester != null)
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            foreach (var section in db.Sections.AsNoTracking()
                         .Include(x => x.Semester).ThenInclude(x => x.Branch)
                         .Where(x => x.SemesterId == SelectedRuleSemester.Id && x.IsActive).OrderBy(x => x.Name))
                RuleSections.Add(CreateRuleSectionOption(section));
            if (RuleSections.Count == 1) SelectedRuleSection = RuleSections[0];
        }
        else if (IsFacultyRuleScope && SelectedRuleFaculty != null)
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            foreach (var section in db.Sections.AsNoTracking()
                         .Include(x => x.Semester).ThenInclude(x => x.Branch)
                         .Where(x => x.IsActive && x.Semester.IsActive && x.Semester.AcademicYear.IsActive)
                         .OrderBy(x => x.Semester.Branch.Code).ThenBy(x => x.Semester.Number).ThenBy(x => x.Semester.AcademicYear.Name).ThenBy(x => x.Name))
                RuleSections.Add(CreateRuleSectionOption(section));
        }
    }

    private static SlotRuleSectionOption CreateRuleSectionOption(SectionEntity section)
    {
        var semester = section.Semester;
        var label = semester is null || semester.Branch is null
            ? section.Name
            : $"{semester.Branch.Code} · Semester {semester.Number} · {section.Name}";
        return new SlotRuleSectionOption(section, label);
    }

    private void SaveSlotRule()
    {
        if (IsMainRuleScope) { TimeSlotMessage = "Main schedule is read-only. Select a branch or faculty to add a rule."; return; }
        if (SelectedTimeSlot == null) { TimeSlotMessage = "Select a period row in the grid first."; return; }
        if (SelectedRuleSubject == null) { TimeSlotMessage = "Select a subject or No teaching."; return; }
        var isNoTeaching = SelectedRuleSubject.IsNoTeaching;
        FacultyEntity? faculty;
        SectionEntity? section;
        if (IsBranchRuleScope)
        {
            if (SelectedRuleSemester == null) { TimeSlotMessage = "Select an active semester first."; return; }
            faculty = isNoTeaching ? SelectedRuleTeacher : null;
            section = isNoTeaching ? null : SelectedRuleSection?.Section;
            if (isNoTeaching && faculty == null) { TimeSlotMessage = "Select the faculty member for this no-teaching rule."; return; }
            if (!isNoTeaching && section == null) { TimeSlotMessage = "Select the section this subject rule applies to."; return; }
        }
        else
        {
            faculty = SelectedRuleFaculty;
            section = isNoTeaching ? null : SelectedRuleSection?.Section;
            if (faculty == null) { TimeSlotMessage = "Select a faculty member first."; return; }
            if (!isNoTeaching && section == null) { TimeSlotMessage = "Select the class this faculty rule applies to."; return; }
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var branchId = IsBranchRuleScope ? SelectedRuleAudience?.BranchId : section?.Semester?.BranchId;
        var semesterId = IsBranchRuleScope ? SelectedRuleSemester?.Id : section?.SemesterId;
        var period = db.TimePeriods.FirstOrDefault(x => x.Day == SelectedRuleDay && x.PeriodNumber == SelectedTimeSlot.Number);
        if (period == null) { TimeSlotMessage = "This day does not have the selected period configured."; return; }
        var isLocked = SelectedRuleKind == "Lock";
        if (period.IsBreak) { TimeSlotMessage = "A lock or subject rule cannot be saved to a break period."; return; }
        if (isNoTeaching)
        {
            var rule = db.TimeSlotRules.FirstOrDefault(x => x.TimePeriodId == period.Id && x.FacultyId == faculty!.Id && x.IsNoTeaching);
            var availability = db.Availability.FirstOrDefault(x => x.ResourceId == faculty!.Id && x.TimePeriodId == period.Id);
            var previousType = availability == null ? null : (int?)availability.Type;
            var type = isLocked ? TimetableGenerator.Core.AvailabilityType.Unavailable : TimetableGenerator.Core.AvailabilityType.Avoid;
            if (availability == null) db.Availability.Add(new AvailabilityEntity { ResourceId = faculty!.Id, TimePeriodId = period.Id, Type = type });
            else availability.Type = type;
            if (rule == null)
                db.TimeSlotRules.Add(new TimeSlotRuleEntity { TimePeriodId = period.Id, FacultyId = faculty!.Id, BranchId = branchId, SemesterId = semesterId, IsNoTeaching = true, IsLocked = isLocked, PreviousAvailabilityType = previousType });
            else { rule.BranchId = branchId; rule.SemesterId = semesterId; rule.IsLocked = isLocked; }
        }
        else
        {
            var hasOffering = db.CourseOfferings.Any(x => x.IsActive && x.SectionId == section!.Id && x.SubjectId == SelectedRuleSubject!.SubjectId);
            hasOffering = hasOffering && db.Subjects.Any(x => x.Id == SelectedRuleSubject!.SubjectId && x.IsActive);
            if (!hasOffering) { TimeSlotMessage = "No active course offering exists for this subject and section."; return; }
            if (faculty is not null && !db.FacultySubjects.Any(x => x.FacultyId == faculty.Id && x.SubjectId == SelectedRuleSubject!.SubjectId))
            { TimeSlotMessage = $"{faculty.Name} is not qualified for {SelectedRuleSubject!.Code}."; return; }
            var rule = db.TimeSlotRules.FirstOrDefault(x => x.TimePeriodId == period.Id && x.SectionId == section!.Id && x.SubjectId == SelectedRuleSubject!.SubjectId && !x.IsNoTeaching);
            if (rule == null)
                db.TimeSlotRules.Add(new TimeSlotRuleEntity { TimePeriodId = period.Id, FacultyId = faculty?.Id, BranchId = branchId, SemesterId = semesterId, SectionId = section!.Id, SubjectId = SelectedRuleSubject!.SubjectId, IsNoTeaching = false, IsLocked = isLocked });
            else { rule.FacultyId = faculty?.Id; rule.BranchId = branchId; rule.SemesterId = semesterId; rule.IsNoTeaching = false; rule.IsLocked = isLocked; }
        }
        try
        {
            db.SaveChanges();
            TimeSlotMessage = isNoTeaching
                ? $"{SelectedRuleKind} no-teaching rule saved for {faculty!.Name} on {SelectedRuleDay}."
                : faculty is null
                    ? $"{SelectedRuleKind} location rule saved for {SelectedRuleSubject!.Label} / {CreateRuleSectionOption(section!).Label} on {SelectedRuleDay}."
                    : $"{SelectedRuleKind} rule saved for {SelectedRuleSubject!.Label} / {CreateRuleSectionOption(section!).Label} / {faculty.Name} on {SelectedRuleDay}.";
            LoadSavedSlotRules();
            RefreshSlotContextDisplay();
        }
        catch (Exception exception) { TimeSlotMessage = $"Could not save rule: {exception.GetBaseException().Message}"; }
    }

    private void DeleteSelectedSlotRule()
    {
        if (SelectedSavedSlotRule == null) { TimeSlotMessage = "Select a saved rule first."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (SelectedSavedSlotRule.IsNoTeaching)
        {
            var periodId = SelectedSavedSlotRule.TimePeriodId;
            var facultyId = SelectedSavedSlotRule.FacultyId;
            var rule = db.TimeSlotRules.FirstOrDefault(x => x.Id == SelectedSavedSlotRule.Id);
            var availability = facultyId is Guid id ? db.Availability.FirstOrDefault(x => x.ResourceId == id && x.TimePeriodId == periodId) : null;
            if (availability != null)
            {
                if (rule?.PreviousAvailabilityType is int priorType) availability.Type = (TimetableGenerator.Core.AvailabilityType)priorType;
                else db.Availability.Remove(availability);
            }
            if (rule != null) db.TimeSlotRules.Remove(rule);
        }
        else
        {
            var rule = db.TimeSlotRules.FirstOrDefault(x => x.Id == SelectedSavedSlotRule.Id);
            if (rule != null) db.TimeSlotRules.Remove(rule);
        }
        db.SaveChanges();
        TimeSlotMessage = "Saved rule removed.";
        SelectedSavedSlotRule = null;
        LoadSavedSlotRules();
        RefreshSlotContextDisplay();
    }

    private void LoadSavedSlotRules()
    {
        SavedSlotRules.Clear();
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var rows = db.TimeSlotRules.AsNoTracking().Include(x => x.TimePeriod).Include(x => x.Faculty).Include(x => x.Branch)
            .Include(x => x.Section).ThenInclude(x => x!.Semester).ThenInclude(x => x.Branch)
            .Include(x => x.Subject).ToList()
            .Where(x => x.IsNoTeaching || x.Subject?.IsActive == true)
            .Select(x => new SlotRuleDisplay(x.Id, x.TimePeriodId, x.FacultyId, x.BranchId, x.SemesterId, x.TimePeriod.Day, x.TimePeriod.StartTime, x.TimePeriod.EndTime,
                x.IsNoTeaching ? "No teaching" : x.Subject?.Code ?? "",
                x.Section is null ? "All classes" : CreateRuleSectionOption(x.Section).Label,
                x.Faculty is null ? "No faculty constraint" : $"{x.Faculty.EmployeeCode} · {x.Faculty.Name}", x.IsLocked, x.IsNoTeaching))
            .ToList();
        if (IsBranchRuleScope && SelectedRuleAudience?.BranchId is Guid branchId)
            rows = rows.Where(x => x.BranchId == branchId && (SelectedRuleSemester == null || x.SemesterId == SelectedRuleSemester.Id)).ToList();
        else if (IsFacultyRuleScope && SelectedRuleFaculty is not null)
            rows = rows.Where(x => x.FacultyId == SelectedRuleFaculty.Id).ToList();
        var all = rows.OrderBy(x => x.Day).ThenBy(x => x.StartTime).ThenBy(x => x.Subject).ToList();
        foreach (var row in all) SavedSlotRules.Add(row);
    }

    private void RefreshSlotContextDisplay()
    {
        if (TimeSlots.Count == 0) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var periods = db.TimePeriods.AsNoTracking().ToList();
        var academicYearId = SelectedRuleSemester?.AcademicYearId ?? SelectedTimetableAcademicYear?.Id;
        var entries = db.TimetableEntries.AsNoTracking().Include(x => x.StartTimePeriod).Include(x => x.CourseOffering).ThenInclude(x => x.Subject)
            .Include(x => x.CourseOffering).ThenInclude(x => x.Faculty).Include(x => x.FacultyOverride)
            .Include(x => x.CourseOffering).ThenInclude(x => x.Section).ThenInclude(x => x.Semester).ThenInclude(x => x.Branch)
            .Where(x => x.CourseOffering.AcademicYearId == academicYearId && x.CourseOffering.IsActive && x.CourseOffering.Subject.IsActive).ToList();
        foreach (var row in TimeSlots)
        foreach (var day in RuleDays)
        {
            var period = periods.FirstOrDefault(x => x.Day == day && x.PeriodNumber == row.Number);
            if (period == null) { row.SetScheduleText(day, "—", CanEditTimeSlots); continue; }
            if (period.IsBreak) { row.SetScheduleText(day, "BREAK", CanEditTimeSlots); continue; }
            var scheduled = entries.Where(x => x.StartTimePeriodId == period.Id && MatchesRuleContext(x) &&
                    (SelectedRuleSubject?.SubjectId == null || x.CourseOffering.SubjectId == SelectedRuleSubject.SubjectId))
                .Select(x => IsFacultyRuleScope
                    ? $"{x.CourseOffering.Subject.Code} · {CreateRuleSectionOption(x.CourseOffering.Section).Label}\n{(x.FacultyOverride is null ? "Unassigned" : $"{x.FacultyOverride.EmployeeCode} · {x.FacultyOverride.Name}")}"
                    : $"{x.CourseOffering.Subject.Code} · {(x.FacultyOverride is null ? "Unassigned" : $"{x.FacultyOverride.EmployeeCode} · {x.FacultyOverride.Name}")}")
                .Distinct().Select(text => SelectedRuleSubject?.SubjectId != null ? $"▶ {text}" : text).ToList();
            var rules = db.TimeSlotRules.AsNoTracking().Include(x => x.Subject).Include(x => x.Faculty)
                .Include(x => x.Section).ThenInclude(x => x!.Semester).ThenInclude(x => x.Branch)
                .Where(x => x.TimePeriodId == period.Id && (x.IsNoTeaching || x.Subject != null && x.Subject.IsActive
                    && x.Section != null && x.Section.Semester.AcademicYearId == academicYearId)).ToList()
                .Where(MatchesRuleContext).Select(x => x.IsNoTeaching
                    ? x.IsLocked ? $"🔒 LOCKED\nNO TEACHING · {x.Faculty?.Name ?? "Faculty"}" : $"SOFT NO TEACHING · {x.Faculty?.Name ?? "Faculty"}"
                    : x.IsLocked
                        ? $"🔒 LOCKED · {x.Subject?.Code} · {(x.Section is null ? "Class" : CreateRuleSectionOption(x.Section).Label)}"
                        : $"SOFT {x.Subject?.Code} · {(x.Section is null ? "Class" : CreateRuleSectionOption(x.Section).Label)}").ToList();
            scheduled.AddRange(rules);
            row.SetScheduleText(day, scheduled.Count > 0 ? string.Join(Environment.NewLine, scheduled) : "—", CanEditTimeSlots);
        }
        PropertyChanged?.Invoke(this, new(nameof(IsMainRuleScope)));
    }

    private bool MatchesRuleContext(TimetableEntryEntity entry)
    {
        if (IsMainRuleScope) return true;
        if (IsBranchRuleScope)
            return SelectedRuleAudience?.BranchId == entry.CourseOffering.Section.Semester.BranchId &&
                   SelectedRuleSemester?.Id == entry.CourseOffering.Section.SemesterId;
        return IsFacultyRuleScope && SelectedRuleFaculty?.Id == entry.FacultyOverrideId &&
               (SelectedRuleSection == null || SelectedRuleSection.Id == entry.CourseOffering.SectionId);
    }

    private bool MatchesRuleContext(TimeSlotRuleEntity rule)
    {
        if (IsMainRuleScope) return true;
        if (IsBranchRuleScope)
            return SelectedRuleAudience?.BranchId == rule.BranchId && (SelectedRuleSemester == null || SelectedRuleSemester.Id == rule.SemesterId);
        return IsFacultyRuleScope && SelectedRuleFaculty?.Id == rule.FacultyId &&
               (SelectedRuleSection == null || SelectedRuleSection.Id == rule.SectionId);
    }
}

public sealed record RuleAudienceOption(string Kind, string Label, Guid? BranchId);
public sealed record SlotRuleSectionOption(SectionEntity Section, string Label)
{
    public Guid Id => Section.Id;
}
public sealed record SlotRuleSubjectOption(Guid? SubjectId, string Code, string Name, bool IsNoTeaching)
{
    public string Label => IsNoTeaching ? "No teaching" : $"{Code} — {Name}";
    public static SlotRuleSubjectOption NoTeaching { get; } = new(null, "", "No teaching", true);
}
public sealed record SlotRuleDisplay(Guid Id, Guid TimePeriodId, Guid? FacultyId, Guid? BranchId, Guid? SemesterId, string Day, TimeOnly StartTime, TimeOnly EndTime, string Subject, string Section, string Faculty, bool IsLocked, bool IsNoTeaching)
{
    public string RuleType => IsLocked ? "Lock" : "Soft";
    public string Time => $"{StartTime:h:mm}–{EndTime:h:mm}";
}
public sealed record SlotTimetableEntryOption(Guid EntryId, Guid? FacultyId, string Label);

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
    private SectionEntity? _selectedRuleSection;
    private SlotRuleDisplay? _selectedSavedSlotRule;
    private string _selectedRuleKind = "Soft";
    private string _selectedRuleDay = "Monday";

    public ObservableCollection<RuleAudienceOption> RuleAudiences { get; } = [];
    public ObservableCollection<SemesterEntity> RuleSemesters { get; } = [];
    public ObservableCollection<FacultyEntity> RuleFacultyMembers { get; } = [];
    public ObservableCollection<SectionEntity> RuleSections { get; } = [];
    public ObservableCollection<SlotRuleSubjectOption> RuleSubjects { get; } = [];
    public ObservableCollection<SlotRuleDisplay> SavedSlotRules { get; } = [];
    public IReadOnlyList<string> RuleKinds { get; } = ["Soft", "Lock"];
    public IReadOnlyList<string> RuleDays { get; } = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];
    public ICommand SaveSlotRuleCommand { get; private set; } = null!;
    public ICommand DeleteSlotRuleCommand { get; private set; } = null!;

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
                foreach (var faculty in LoadActiveFaculty()) RuleFacultyMembers.Add(faculty);
            }
            else if (value?.Kind == "Faculty")
                foreach (var faculty in LoadActiveFaculty()) RuleFacultyMembers.Add(faculty);
            LoadSavedSlotRules();
            RefreshSlotContextDisplay();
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
            PropertyChanged?.Invoke(this, new(nameof(ShowRuleSubject)));
            PropertyChanged?.Invoke(this, new(nameof(ShowRuleTeacher)));
            LoadBranchRuleSubjects();
            LoadSectionsForRule();
            SelectedRuleTeacher = null;
            SelectedRuleSection = RuleSections.Count == 1 ? RuleSections[0] : null;
            RefreshSlotContextDisplay();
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
            PropertyChanged?.Invoke(this, new(nameof(ShowRuleSubject)));
            LoadFacultyRuleSubjects();
            LoadSectionsForRule();
            SelectedRuleSection = null;
            SelectedRuleTeacher = null;
            RefreshSlotContextDisplay();
        }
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
            PropertyChanged?.Invoke(this, new(nameof(ShowRuleSection)));
            if (value?.IsNoTeaching == true) SelectedRuleSection = null;
        }
    }

    public FacultyEntity? SelectedRuleTeacher { get => _selectedRuleTeacher; set { _selectedRuleTeacher = value; PropertyChanged?.Invoke(this, new(nameof(SelectedRuleTeacher))); RefreshSlotContextDisplay(); } }
    public SectionEntity? SelectedRuleSection { get => _selectedRuleSection; set { _selectedRuleSection = value; PropertyChanged?.Invoke(this, new(nameof(SelectedRuleSection))); RefreshSlotContextDisplay(); } }
    public SlotRuleDisplay? SelectedSavedSlotRule { get => _selectedSavedSlotRule; set { _selectedSavedSlotRule = value; PropertyChanged?.Invoke(this, new(nameof(SelectedSavedSlotRule))); } }
    public string SelectedRuleKind { get => _selectedRuleKind; set { _selectedRuleKind = value; PropertyChanged?.Invoke(this, new(nameof(SelectedRuleKind))); } }
    public string SelectedRuleDay { get => _selectedRuleDay; set { _selectedRuleDay = value; PropertyChanged?.Invoke(this, new(nameof(SelectedRuleDay))); } }
    public bool IsMainRuleScope => _selectedRuleAudience?.Kind == "Main";
    public bool IsBranchRuleScope => _selectedRuleAudience?.Kind == "Branch";
    public bool IsFacultyRuleScope => _selectedRuleAudience?.Kind == "Faculty";
    public bool ShowRuleSemester => IsBranchRuleScope;
    public bool ShowRuleFaculty => IsFacultyRuleScope;
    public bool IsNoTeachingRule => _selectedRuleSubject?.IsNoTeaching == true;
    public bool ShowRuleSubject => (IsBranchRuleScope && _selectedRuleSemester != null) || (IsFacultyRuleScope && _selectedRuleFaculty != null);
    public bool ShowRuleTeacher => IsBranchRuleScope && _selectedRuleSemester != null && _selectedRuleSubject != null;
    public bool ShowRuleSection => !IsNoTeachingRule && _selectedRuleSubject != null && ((IsBranchRuleScope && _selectedRuleSemester != null) || (IsFacultyRuleScope && _selectedRuleFaculty != null));
    public bool CanEditTimeSlots => !IsMainRuleScope;
    public string RuleContextLabel => IsBranchRuleScope ? "Branch / semester" : IsFacultyRuleScope ? "Faculty" : "Main schedule";
    public string SelectedSlotDescription => SelectedTimeSlot == null
        ? "No slot selected"
        : $"{SelectedRuleDay} · {SelectedTimeSlot.TimeRange}";

    public void SelectTimeSlotCell(TimeSlotRow row, string day)
    {
        SelectedTimeSlot = row;
        SelectedRuleDay = day;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedSlotDescription)));
    }

    private void InitializeTimeSlotRules()
    {
        SaveSlotRuleCommand = new DelegateCommand(SaveSlotRule);
        DeleteSlotRuleCommand = new DelegateCommand(DeleteSelectedSlotRule);
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        RuleAudiences.Add(new RuleAudienceOption("Main", "Main", null));
        foreach (var branch in db.Branches.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name))
            RuleAudiences.Add(new RuleAudienceOption("Branch", branch.Name, branch.Id));
        RuleAudiences.Add(new RuleAudienceOption("Faculty", "Faculty", null));
        SelectedRuleAudience = RuleAudiences.FirstOrDefault();
        LoadSavedSlotRules();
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
            .Select(x => new { x.Preference1SubjectId, x.Preference2SubjectId, x.Preference3SubjectId }).FirstOrDefault();
        if (preference != null)
        {
            var ids = new[] { preference.Preference1SubjectId, preference.Preference2SubjectId, preference.Preference3SubjectId }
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
            foreach (var section in db.Sections.AsNoTracking().Where(x => x.SemesterId == SelectedRuleSemester.Id && x.IsActive).OrderBy(x => x.Name)) RuleSections.Add(section);
        }
        else if (IsFacultyRuleScope && SelectedRuleFaculty != null)
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            foreach (var section in db.Sections.AsNoTracking().Include(x => x.Semester).ThenInclude(x => x.Branch)
                         .Where(x => x.IsActive && x.Semester.IsActive && x.Semester.AcademicYear.IsActive)
                         .OrderBy(x => x.Semester.Branch.Code).ThenBy(x => x.Semester.Number).ThenBy(x => x.Name)) RuleSections.Add(section);
        }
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
            faculty = SelectedRuleTeacher;
            section = isNoTeaching ? null : SelectedRuleSection;
            if (faculty == null) { TimeSlotMessage = "Select the faculty member for this rule."; return; }
            if (!isNoTeaching && section == null) { TimeSlotMessage = "Select the section this subject rule applies to."; return; }
        }
        else
        {
            faculty = SelectedRuleFaculty;
            section = isNoTeaching ? null : SelectedRuleSection;
            if (faculty == null) { TimeSlotMessage = "Select a faculty member first."; return; }
            if (!isNoTeaching && section == null) { TimeSlotMessage = "Select the class this faculty rule applies to."; return; }
        }

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var branchId = IsBranchRuleScope ? SelectedRuleAudience?.BranchId : null;
        var semesterId = IsBranchRuleScope ? SelectedRuleSemester?.Id : null;
        var period = db.TimePeriods.FirstOrDefault(x => x.Day == SelectedRuleDay && x.PeriodNumber == SelectedTimeSlot.Number);
        if (period == null) { TimeSlotMessage = "This day does not have the selected period configured."; return; }
        var isLocked = SelectedRuleKind == "Lock";
        if (isNoTeaching)
        {
            var rule = db.TimeSlotRules.FirstOrDefault(x => x.TimePeriodId == period.Id && x.FacultyId == faculty.Id && x.IsNoTeaching);
            var availability = db.Availability.FirstOrDefault(x => x.ResourceId == faculty.Id && x.TimePeriodId == period.Id);
            var previousType = availability == null ? null : (int?)availability.Type;
            var type = isLocked ? TimetableGenerator.Core.AvailabilityType.Unavailable : TimetableGenerator.Core.AvailabilityType.Avoid;
            if (availability == null) db.Availability.Add(new AvailabilityEntity { ResourceId = faculty.Id, TimePeriodId = period.Id, Type = type });
            else availability.Type = type;
            if (rule == null)
                db.TimeSlotRules.Add(new TimeSlotRuleEntity { TimePeriodId = period.Id, FacultyId = faculty.Id, BranchId = branchId, SemesterId = semesterId, IsNoTeaching = true, IsLocked = isLocked, PreviousAvailabilityType = previousType });
            else { rule.BranchId = branchId; rule.SemesterId = semesterId; rule.IsLocked = isLocked; }
        }
        else
        {
            var hasOffering = db.CourseOfferings.Any(x => x.IsActive && x.SectionId == section!.Id && x.SubjectId == SelectedRuleSubject.SubjectId);
            if (!hasOffering) { TimeSlotMessage = "No active course offering exists for this subject and section."; return; }
            if (!db.FacultySubjects.Any(x => x.FacultyId == faculty.Id && x.SubjectId == SelectedRuleSubject.SubjectId))
            { TimeSlotMessage = $"{faculty.Name} is not qualified for {SelectedRuleSubject.Code}."; return; }
            var rule = db.TimeSlotRules.FirstOrDefault(x => x.TimePeriodId == period.Id && x.SectionId == section!.Id && x.SubjectId == SelectedRuleSubject.SubjectId && !x.IsNoTeaching);
            if (rule == null)
                db.TimeSlotRules.Add(new TimeSlotRuleEntity { TimePeriodId = period.Id, FacultyId = faculty.Id, BranchId = branchId, SemesterId = semesterId, SectionId = section!.Id, SubjectId = SelectedRuleSubject.SubjectId, IsNoTeaching = false, IsLocked = isLocked });
            else { rule.FacultyId = faculty.Id; rule.BranchId = branchId; rule.SemesterId = semesterId; rule.IsNoTeaching = false; rule.IsLocked = isLocked; }
        }
        try
        {
            db.SaveChanges();
            TimeSlotMessage = isNoTeaching
                ? $"{SelectedRuleKind} no-teaching rule saved for {faculty.Name} on {SelectedRuleDay}."
                : $"{SelectedRuleKind} rule saved for {SelectedRuleSubject.Label} / {section!.Name} / {faculty.Name} on {SelectedRuleDay}.";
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
            var availability = db.Availability.FirstOrDefault(x => x.ResourceId == facultyId && x.TimePeriodId == periodId);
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
        var rows = db.TimeSlotRules.AsNoTracking().Include(x => x.TimePeriod).Include(x => x.Faculty).Include(x => x.Branch).Include(x => x.Semester)
            .Include(x => x.Section).ThenInclude(x => x!.Semester).ThenInclude(x => x.Branch).Include(x => x.Subject).ToList()
            .Select(x => new SlotRuleDisplay(x.Id, x.TimePeriodId, x.FacultyId, x.BranchId, x.SemesterId, x.TimePeriod.Day, x.TimePeriod.StartTime, x.TimePeriod.EndTime,
                x.IsNoTeaching ? "No teaching" : x.Subject?.Code ?? "", x.Section?.Name ?? "All classes", x.Faculty.Name, x.IsLocked, x.IsNoTeaching))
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
        var entries = db.TimetableEntries.AsNoTracking().Include(x => x.StartTimePeriod).Include(x => x.CourseOffering).ThenInclude(x => x.Subject)
            .Include(x => x.CourseOffering).ThenInclude(x => x.Faculty).Include(x => x.FacultyOverride)
            .Include(x => x.CourseOffering).ThenInclude(x => x.Section).ThenInclude(x => x.Semester).ThenInclude(x => x.Branch).ToList();
        foreach (var row in TimeSlots)
        foreach (var day in RuleDays)
        {
            var period = periods.FirstOrDefault(x => x.Day == day && x.PeriodNumber == row.Number);
            if (period == null) { row.SetScheduleText(day, "—", CanEditTimeSlots); continue; }
            if (period.IsBreak) { row.SetScheduleText(day, "BREAK", CanEditTimeSlots); continue; }
            var scheduled = entries.Where(x => x.StartTimePeriodId == period.Id && MatchesRuleContext(x)).Select(x => IsFacultyRuleScope
                ? $"{x.CourseOffering.Subject.Code} · {x.CourseOffering.Section.Name}"
                : $"{x.CourseOffering.Subject.Code} · {(x.FacultyOverride ?? x.CourseOffering.Faculty).Name}").Distinct().ToList();
            var rules = db.TimeSlotRules.AsNoTracking().Include(x => x.Subject).Include(x => x.Faculty).Where(x => x.TimePeriodId == period.Id).ToList()
                .Where(MatchesRuleContext).Select(x => x.IsNoTeaching
                    ? $"{(x.IsLocked ? "LOCK" : "SOFT")} NO TEACHING · {x.Faculty.Name}"
                    : $"{(x.IsLocked ? "LOCK" : "SOFT")} {x.Subject?.Code} · {x.Faculty.Name}").ToList();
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
        return IsFacultyRuleScope && SelectedRuleFaculty?.Id == (entry.FacultyOverrideId ?? entry.CourseOffering.FacultyId) &&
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
public sealed record SlotRuleSubjectOption(Guid? SubjectId, string Code, string Name, bool IsNoTeaching)
{
    public string Label => IsNoTeaching ? "No teaching" : $"{Code} — {Name}";
    public static SlotRuleSubjectOption NoTeaching { get; } = new(null, "", "No teaching", true);
}
public sealed record SlotRuleDisplay(Guid Id, Guid TimePeriodId, Guid FacultyId, Guid? BranchId, Guid? SemesterId, string Day, TimeOnly StartTime, TimeOnly EndTime, string Subject, string Section, string Faculty, bool IsLocked, bool IsNoTeaching)
{
    public string RuleType => IsLocked ? "Lock" : "Soft";
    public string Time => $"{StartTime:h:mm}–{EndTime:h:mm}";
}

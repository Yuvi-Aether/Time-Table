using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

/// <summary>Creates the explicit subject/section/faculty records consumed by the solver.</summary>
public sealed class CourseAssignmentsViewModel : INotifyPropertyChanged
{
    private readonly string _databasePath;
    private BranchOption? _selectedBranch;
    private SemesterOption? _selectedSemester;
    private string _message = "Choose a branch and semester to prepare its course assignments.";
    private int _activeRoomCount;
    private int _sectionCount;

    public ObservableCollection<BranchOption> Branches { get; } = [];
    public ObservableCollection<SemesterOption> Semesters { get; } = [];
    public ObservableCollection<SectionOption> Sections { get; } = [];
    public ObservableCollection<CourseAssignmentRow> Assignments { get; } = [];
    public ICommand SaveCommand { get; }
    public event PropertyChangedEventHandler? PropertyChanged;

    public BranchOption? SelectedBranch
    {
        get => _selectedBranch;
        set
        {
            if (!Set(ref _selectedBranch, value)) return;
            LoadSemesters();
        }
    }

    public SemesterOption? SelectedSemester
    {
        get => _selectedSemester;
        set
        {
            if (!Set(ref _selectedSemester, value)) return;
            LoadSections();
        }
    }

    public string Message { get => _message; private set => Set(ref _message, value); }
    public int ActiveRoomCount { get => _activeRoomCount; private set { if (Set(ref _activeRoomCount, value)) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoRooms))); } }
    public bool HasNoRooms => ActiveRoomCount == 0;
    public int SectionCount { get => _sectionCount; private set { if (Set(ref _sectionCount, value)) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SectionSummary))); } }
    public string SectionSummary => SectionCount == 1 ? "Assignments apply to 1 section." : $"Assignments apply to all {SectionCount} sections in this semester.";

    public CourseAssignmentsViewModel(string? databasePath = null)
    {
        _databasePath = databasePath ?? ProjectDatabase.DefaultDatabasePath;
        SaveCommand = new DelegateCommand(Save);
        ProjectDatabase.InitializeAsync(_databasePath).GetAwaiter().GetResult();
        Refresh();
    }

    public void Refresh()
    {
        var branchId = SelectedBranch?.Id;
        var semesterId = SelectedSemester?.Id;
        SelectedBranch = null;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var branches = db.Branches.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Code).ToList();
        Branches.Clear();
        foreach (var branch in branches)
            Branches.Add(new BranchOption(branch.Id, branch.Name, branch.Code, branch.DepartmentId));
        SelectedBranch = Branches.FirstOrDefault(x => x.Id == branchId)
            ?? Branches.FirstOrDefault(x => x.Code == "07")
            ?? Branches.FirstOrDefault();
        if (semesterId is Guid oldSemesterId && Semesters.FirstOrDefault(x => x.Id == oldSemesterId) is { } oldSemester)
            SelectedSemester = oldSemester;
        ActiveRoomCount = db.Rooms.AsNoTracking().Count(x => x.IsActive && x.SpaceType != PhysicalSpaceType.Cabin);
        if (ActiveRoomCount == 0)
            Message = "No active classrooms or labs are set up yet. You can save assignments now, but the generator also needs rooms.";
    }

    private void LoadSemesters()
    {
        Semesters.Clear();
        Sections.Clear();
        Assignments.Clear();
        SelectedSemester = null;
        if (SelectedBranch == null) return;

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var item in db.Semesters.AsNoTracking()
                     .Where(x => x.IsActive && x.BranchId == SelectedBranch.Id)
                     .OrderBy(x => x.Number)
                     .Select(x => new SemesterOption(x.Id, x.Name, x.Number, x.AcademicYearId)))
            Semesters.Add(item);
        SelectedSemester = Semesters.FirstOrDefault();
        if (SelectedSemester == null) Message = "No active semesters exist for this branch. Add one under Academic Structure first.";
    }

    private void LoadSections()
    {
        Sections.Clear();
        Assignments.Clear();
        SectionCount = 0;
        if (SelectedSemester == null) return;

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var item in db.Sections.AsNoTracking()
                     .Where(x => x.IsActive && x.SemesterId == SelectedSemester.Id)
                     .OrderBy(x => x.Name)
                     .Select(x => new SectionOption(x.Id, x.Name)))
            Sections.Add(item);
        SectionCount = Sections.Count;
        if (SectionCount == 0)
        {
            var hasInactiveSections = db.Sections.AsNoTracking().Any(x => x.SemesterId == SelectedSemester.Id);
            Message = hasInactiveSections
                ? "Sections exist but are inactive. Activate this semester or its academic year to restore its divisions and batches."
                : "No sections exist for this semester. Add a section under Academic Structure first.";
            return;
        }
        LoadAssignments();
    }

    private void LoadAssignments()
    {
        Assignments.Clear();
        if (SelectedBranch == null || SelectedSemester == null || Sections.Count == 0) return;

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var subjects = db.ProgramSemesterSubjects.AsNoTracking()
            .Where(x => x.BranchId == SelectedBranch.Id && x.SemesterId == SelectedSemester.Id)
            .Select(x => x.Subject)
            .Where(x => x.IsActive)
            .OrderBy(x => x.Code)
            .ToList();
        // Faculty can teach outside their home department. Keep every active
        // instructor available and make the home department visible in the picker.
        var faculty = db.Faculty.AsNoTracking().Include(x => x.Department).Where(x => x.IsActive).ToList();
        var preferenceRows = db.FacultyPreferences.AsNoTracking().ToList();
        var preferenceRank = new Dictionary<(Guid FacultyId, Guid SubjectId), int>();
        foreach (var preference in preferenceRows)
        {
            AddPreference(preference.Preference1SubjectId, 1);
            AddPreference(preference.Preference2SubjectId, 2);
            AddPreference(preference.Preference3SubjectId, 3);
            AddPreference(preference.Preference4SubjectId, 4);
            AddPreference(preference.Preference5SubjectId, 5);

            void AddPreference(Guid? subjectId, int rank)
            {
                if (subjectId is Guid id)
                    preferenceRank[(preference.FacultyId, id)] = rank;
            }
        }

        var sectionIds = Sections.Select(x => x.Id).ToHashSet();
        var subjectIds = subjects.Select(x => x.Id).ToHashSet();
        var offerings = db.CourseOfferings.AsNoTracking()
            .Where(x => x.AcademicYearId == SelectedSemester.AcademicYearId &&
                sectionIds.Contains(x.SectionId) && subjectIds.Contains(x.SubjectId))
            .ToList()
            .GroupBy(x => x.SubjectId)
            .ToDictionary(x => x.Key, x => x.ToList());
        foreach (var subject in subjects)
        {
            var choices = faculty
                .Select(x => new FacultyChoice(x.Id, x.EmployeeCode, x.Name, x.Department?.Name,
                    preferenceRank.TryGetValue((x.Id, subject.Id), out var rank) ? rank : null))
                .OrderBy(x => x.PreferenceRank ?? int.MaxValue)
                .ThenBy(x => x.EmployeeCode)
                .ToList();
            offerings.TryGetValue(subject.Id, out var existingRows);
            var existing = existingRows?.FirstOrDefault();
            var existingPairs = existingRows?.Select(x => (x.FacultyId, x.SecondFacultyId)).Distinct().Count() ?? 0;
            var hasInconsistentAssignments = (existingRows?.Count ?? 0) > 0 &&
                (existingRows!.Count != Sections.Count || existingPairs > 1);
            var row = new CourseAssignmentRow(
                subject.Id, subject.Code, subject.Name,
                subject.LectureHoursPerWeek,
                subject.TutorialHoursPerWeek,
                subject.LabHoursPerWeek,
                choices,
                existing?.FacultyId,
                existing?.SecondFacultyId,
                (existingRows?.Count ?? 0) > 0,
                hasInconsistentAssignments);
            Assignments.Add(row);
        }

        var noHours = Assignments.Count(x => x.TotalHours == 0);
        var withoutRecommendation = Assignments.Count(x => x.TotalHours > 0 && x.SelectedFaculty?.PreferenceRank == null);
        Message = Assignments.Count == 0
            ? "This semester has no subjects assigned in Curriculum. Map its subjects there first."
            : $"Loaded {Assignments.Count} curriculum subject(s) for {SelectedSemester.Name}. The same two eligible instructors will be available for every section; one is assigned to each lecture or tutorial, while lab batches can use them in parallel. Faculty preferences are suggestions; review the selections before saving." +
              (noHours > 0 ? $" {noHours} subject(s) have 0 weekly hours and will be skipped." : string.Empty) +
              (withoutRecommendation > 0 ? $" {withoutRecommendation} scheduled subject(s) lack a preference match." : string.Empty);
    }

    private void Save()
    {
        if (SelectedBranch == null || SelectedSemester == null || Sections.Count == 0)
        {
            Message = "Select a branch and semester with at least one active section first.";
            return;
        }
        if (Assignments.Count == 0)
        {
            Message = "No curriculum subjects are loaded. Map subjects in the Curriculum tab first.";
            return;
        }
        if (Assignments.Any(x => x.LectureHours < 0 || x.TutorialHours < 0 || x.LabHours < 0))
        {
            Message = "Weekly subject hours cannot be negative.";
            return;
        }
        var missingFaculty = Assignments.FirstOrDefault(x => x.TotalHours > 0 && (x.SelectedFaculty == null || x.SelectedCoFaculty == null));
        if (missingFaculty != null)
        {
            Message = $"Choose two faculty members for {missingFaculty.Code} before saving.";
            return;
        }
        var duplicateFaculty = Assignments.FirstOrDefault(x => x.TotalHours > 0 && x.SelectedFaculty?.Id == x.SelectedCoFaculty?.Id);
        if (duplicateFaculty != null) { Message = $"Choose two different faculty members for {duplicateFaculty.Code}."; return; }

        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            using var transaction = db.Database.BeginTransaction();
            var toSave = Assignments.Where(x => x.TotalHours > 0).ToList();
            if (toSave.Count == 0) { Message = "There are no subjects with scheduled weekly hours in this semester."; return; }
            var subjectIds = toSave.Select(x => x.SubjectId).ToHashSet();
            var activeSubjectIds = db.Subjects.AsNoTracking().Where(x => x.IsActive).Select(x => x.Id).ToHashSet();
            if (subjectIds.Any(id => !activeSubjectIds.Contains(id)))
            {
                Message = "One or more selected subjects have been deactivated. Reload the assignments before saving.";
                LoadAssignments();
                return;
            }
            var mappedSubjectIds = db.ProgramSemesterSubjects
                .Where(mapping => mapping.BranchId == SelectedBranch.Id && mapping.SemesterId == SelectedSemester.Id)
                .Select(mapping => mapping.SubjectId).ToHashSet();
            if (subjectIds.Any(id => !mappedSubjectIds.Contains(id)))
            {
                LoadAssignments();
                Message = "Curriculum subjects changed. Review the reloaded assignments before saving.";
                return;
            }
            var sectionIds = Sections.Select(x => x.Id).ToHashSet();
            var existing = db.CourseOfferings
                .Where(x => x.AcademicYearId == SelectedSemester.AcademicYearId &&
                    sectionIds.Contains(x.SectionId) && subjectIds.Contains(x.SubjectId))
                .ToList()
                .GroupBy(x => (x.SubjectId, x.SectionId))
                .ToDictionary(x => x.Key, x => x.ToList());
            var duplicates = existing.FirstOrDefault(x => x.Value.Count > 1);
            if (duplicates.Value != null)
            {
                Message = "Duplicate course offerings already exist for a subject and section. Remove the duplicates before saving semester-wide assignments.";
                return;
            }
            var facultyIds = toSave.SelectMany(x => new[] { x.SelectedFaculty!.Id, x.SelectedCoFaculty!.Id }).Distinct().ToHashSet();
            var existingQualifications = db.FacultySubjects.AsNoTracking()
                .Where(x => facultyIds.Contains(x.FacultyId) && subjectIds.Contains(x.SubjectId))
                .Select(x => new { x.FacultyId, x.SubjectId })
                .AsEnumerable()
                .Select(x => (x.FacultyId, x.SubjectId))
                .ToHashSet();

            foreach (var row in toSave)
            {
                var facultyId = row.SelectedFaculty!.Id;
                foreach (var section in Sections)
                {
                    if (existing.TryGetValue((row.SubjectId, section.Id), out var existingList))
                    {
                        var offering = existingList[0];
                        offering.FacultyId = facultyId;
                        offering.SecondFacultyId = row.SelectedCoFaculty!.Id;
                        offering.LectureHours = row.LectureHours;
                        offering.TutorialHours = row.TutorialHours;
                        offering.LabHours = row.LabHours;
                        offering.IsActive = true;
                    }
                    else
                    {
                        db.CourseOfferings.Add(new CourseOfferingEntity
                        {
                            AcademicYearId = SelectedSemester.AcademicYearId,
                            SubjectId = row.SubjectId,
                            SectionId = section.Id,
                            FacultyId = facultyId,
                            SecondFacultyId = row.SelectedCoFaculty!.Id,
                            LectureHours = row.LectureHours,
                            TutorialHours = row.TutorialHours,
                            LabHours = row.LabHours,
                            IsActive = true
                        });
                    }
                }

                if (!existingQualifications.Contains((facultyId, row.SubjectId)))
                    db.FacultySubjects.Add(new FacultySubjectEntity { FacultyId = facultyId, SubjectId = row.SubjectId });
                var coFacultyId = row.SelectedCoFaculty!.Id;
                if (!existingQualifications.Contains((coFacultyId, row.SubjectId)))
                    db.FacultySubjects.Add(new FacultySubjectEntity { FacultyId = coFacultyId, SubjectId = row.SubjectId });
            }

            db.SaveChanges();
            transaction.Commit();
            LoadAssignments();
            Message = $"Saved {toSave.Count * Sections.Count} co-taught course offering(s) across all {Sections.Count} section(s) in {SelectedSemester.Name}. Both faculty members will teach every session." +
                      (ActiveRoomCount == 0 ? " Add active classrooms/labs before generating the timetable." : string.Empty);
        }
        catch (Exception ex) when (ex is DbUpdateException or SqliteException or InvalidOperationException)
        {
            Message = $"Could not save course assignments: {ex.GetBaseException().Message}";
        }
    }

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }

    private sealed class DelegateCommand(Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }
}

public sealed record BranchOption(Guid Id, string Name, string Code, Guid? DepartmentId)
{
    public string Label => $"{Code} · {Name}";
}

public sealed record SemesterOption(Guid Id, string Name, int Number, Guid AcademicYearId);
public sealed record SectionOption(Guid Id, string Name);

public sealed record FacultyChoice(Guid Id, string EmployeeCode, string Name, string? DepartmentName, int? PreferenceRank)
{
    public string DisplayName
    {
        get
        {
            var department = string.IsNullOrWhiteSpace(DepartmentName) ? "Other" : DepartmentName;
            return PreferenceRank is int rank
                ? $"{EmployeeCode} · {Name} ({department}; Preference {rank})"
                : $"{EmployeeCode} · {Name} ({department})";
        }
    }
}

public sealed class CourseAssignmentRow : INotifyPropertyChanged
{
    private int _lectureHours;
    private int _tutorialHours;
    private int _labHours;
    private FacultyChoice? _selectedFaculty;
    private FacultyChoice? _selectedCoFaculty;

    public Guid SubjectId { get; }
    public string Code { get; }
    public string Name { get; }
    public IReadOnlyList<FacultyChoice> FacultyChoices { get; }
    public IReadOnlyList<FacultyChoice> CoFacultyChoices => FacultyChoices.Where(x => x.Id != SelectedFaculty?.Id).ToList();
    public bool WasAlreadyOffered { get; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public int LectureHours { get => _lectureHours; set { if (Set(ref _lectureHours, value)) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TotalHours))); } }
    public int TutorialHours { get => _tutorialHours; set { if (Set(ref _tutorialHours, value)) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TotalHours))); } }
    public int LabHours { get => _labHours; set { if (Set(ref _labHours, value)) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TotalHours))); } }
    public int TotalHours => LectureHours + TutorialHours + LabHours;
    public string HoursSummary => $"L {LectureHours} · T {TutorialHours} · Lab {LabHours}";
    public string Status => TotalHours == 0 ? "No scheduled hours" : HasInconsistentAssignments ? "Assignments differ by section" : WasAlreadyOffered ? "Existing in all sections" : "New for all sections";

    public FacultyChoice? SelectedFaculty
    {
        get => _selectedFaculty;
        set
        {
            if (!Set(ref _selectedFaculty, value)) return;
            if (_selectedCoFaculty?.Id == value?.Id)
                SelectedCoFaculty = CoFacultyChoices.Count > 0 ? CoFacultyChoices[0] : null;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CoFacultyChoices)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsFacultyPreferred)));
        }
    }
    public FacultyChoice? SelectedCoFaculty
    {
        get => _selectedCoFaculty;
        set
        {
            if (value?.Id == SelectedFaculty?.Id) return;
            if (!Set(ref _selectedCoFaculty, value)) return;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsCoFacultyPreferred)));
        }
    }
    public bool IsFacultyPreferred => SelectedFaculty?.PreferenceRank is not null;
    public bool IsCoFacultyPreferred => SelectedCoFaculty?.PreferenceRank is not null;
    public bool HasInconsistentAssignments { get; }

    public CourseAssignmentRow(Guid subjectId, string code, string name, int lectureHours, int tutorialHours,
        int labHours, IReadOnlyList<FacultyChoice> choices, Guid? existingFacultyId, Guid? existingCoFacultyId,
        bool wasAlreadyOffered, bool hasInconsistentAssignments)
    {
        SubjectId = subjectId;
        Code = code;
        Name = name;
        _lectureHours = lectureHours;
        _tutorialHours = tutorialHours;
        _labHours = labHours;
        FacultyChoices = choices;
        WasAlreadyOffered = wasAlreadyOffered;
        HasInconsistentAssignments = hasInconsistentAssignments;
        _selectedFaculty = (existingFacultyId is Guid id ? choices.FirstOrDefault(x => x.Id == id) : null)
                           ?? choices.FirstOrDefault(x => x.PreferenceRank.HasValue)
                           ?? (choices.Count > 0 ? choices[0] : null);
        _selectedCoFaculty = (existingCoFacultyId is Guid coId ? choices.FirstOrDefault(x => x.Id == coId) : null)
                             ?? choices.Where(x => x.Id != _selectedFaculty?.Id).FirstOrDefault(x => x.PreferenceRank.HasValue)
                             ?? choices.FirstOrDefault(x => x.Id != _selectedFaculty?.Id);
    }

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Data.Sqlite;
using TimetableGenerator.Core;
using TimetableGenerator.Solver;
using TimetableGenerator.Data;
using Microsoft.EntityFrameworkCore;

namespace TimetableGenerator.App;

public sealed partial class MainWindowViewModel : INotifyPropertyChanged
{
    private readonly string _databasePath;
    private string _status = "Ready — load the included demo configuration to test the solver.";
    private string _summary = "No timetable has been generated yet.";
    private string _employeeCode = string.Empty;
    private string _facultyName = string.Empty;
    private string _facultyShortName = string.Empty;
    private string _minimumHours = "0";
    private string _targetHours = "18";
    private string _maximumHours = "24";
    private string _facultyMessage = "Enter a faculty member, then select Save faculty.";
    private int _selectedSolveLimitMinutes = 5;
    private readonly DelegateCommand _generateCommand;
    private bool _isGenerating;
    private IReadOnlyList<AcademicYearEntity> _timetableAcademicYears = [];
    private AcademicYearEntity? _selectedTimetableAcademicYear;
    private FacultyEntity? _selectedFaculty;
    private FacultyDirectoryRow? _selectedFacultyRow;
    private CabinOption? _selectedCabin;
    public ObservableCollection<DaySchedule> Days { get; } = [];
    public ObservableCollection<TimeSlotRow> TimeSlots { get; } = [];
    public ObservableCollection<TimetableEntryRow> TimetableEntries { get; } = [];
    public ICommand SaveTimeSlotsCommand { get; }
    public ICommand AddTimeSlotCommand { get; }
    public ICommand RemoveTimeSlotCommand { get; }
    public ICommand ToggleTimetableEntryLockCommand { get; }
    private string _timeSlotMessage = "Edit time slots and working days, then save.";
    public string TimeSlotMessage { get => _timeSlotMessage; private set => Set(ref _timeSlotMessage, value); }
    private TimeSlotRow? _selectedTimeSlot;
    public TimeSlotRow? SelectedTimeSlot { get => _selectedTimeSlot; set => Set(ref _selectedTimeSlot, value); }
    private TimetableEntryRow? _selectedTimetableEntry;
    public TimetableEntryRow? SelectedTimetableEntry { get => _selectedTimetableEntry; set => Set(ref _selectedTimetableEntry, value); }
    public ObservableCollection<FacultyEntity> Faculty { get; } = [];
    public ObservableCollection<FacultyDirectoryRow> FacultyDirectory { get; } = [];
    public ObservableCollection<FacultyPreferenceDisplay> FacultyPreferences { get; } = [];
    public ObservableCollection<FacultyLoadRow> FacultyLoadRows { get; } = [];
    public ObservableCollection<CabinOption> CabinOptions { get; } = [];
    public ICommand GenerateCommand => _generateCommand;
    public bool IsGenerating => _isGenerating;
    public IReadOnlyList<AcademicYearEntity> TimetableAcademicYears => _timetableAcademicYears;
    public AcademicYearEntity? SelectedTimetableAcademicYear
    {
        get => _selectedTimetableAcademicYear;
        set
        {
            if (value is null || ReferenceEquals(_selectedTimetableAcademicYear, value)) return;
            Set(ref _selectedTimetableAcademicYear, value);
            RefreshSelectedTimetables();
        }
    }
    public ICommand SaveFacultyCommand { get; }
    public ICommand ToggleFacultyActiveCommand { get; }
    public ICommand DeleteFacultyCommand { get; }
    public ICommand CancelFacultyEditCommand { get; }
    public ICommand DownloadFacultyPreferenceTemplateCommand { get; }
    public ICommand ImportFacultyPreferencesCommand { get; }
    public ICommand RefreshFacultyLoadCommand { get; }
    public ICommand ExportFacultyReportCommand { get; }
    public bool IsEditingFaculty => SelectedFaculty != null;
    public string Status { get => _status; private set => Set(ref _status, value); }
    public string Summary { get => _summary; private set => Set(ref _summary, value); }
    public IReadOnlyList<int> SolveLimitOptions { get; } = [2, 5, 10];
    public int SelectedSolveLimitMinutes { get => _selectedSolveLimitMinutes; set => Set(ref _selectedSolveLimitMinutes, value); }
    public string EmployeeCode { get => _employeeCode; set => Set(ref _employeeCode, value); }
    public string FacultyName { get => _facultyName; set => Set(ref _facultyName, value); }
    public string FacultyShortName { get => _facultyShortName; set => Set(ref _facultyShortName, value); }
    public CabinOption? SelectedCabin { get => _selectedCabin; set => Set(ref _selectedCabin, value); }
    public FacultyDirectoryRow? SelectedFacultyRow
    {
        get => _selectedFacultyRow;
        set
        {
            Set(ref _selectedFacultyRow, value);
            SelectedFaculty = value?.Faculty;
        }
    }
    public string MinimumHours { get => _minimumHours; set => Set(ref _minimumHours, value); }
    public string TargetHours { get => _targetHours; set => Set(ref _targetHours, value); }
    public string MaximumHours { get => _maximumHours; set => Set(ref _maximumHours, value); }
    public string FacultyMessage { get => _facultyMessage; private set => Set(ref _facultyMessage, value); }
    private string _facultyLoadMessage = "Faculty load is based on the saved master timetable.";
    public string FacultyLoadMessage { get => _facultyLoadMessage; private set => Set(ref _facultyLoadMessage, value); }
    public FacultyEntity? SelectedFaculty
    {
        get => _selectedFaculty;
        set
        {
            Set(ref _selectedFaculty, value);
            var matchingRow = value == null ? null : FacultyDirectory.FirstOrDefault(x => x.Id == value.Id);
            if (!ReferenceEquals(_selectedFacultyRow, matchingRow))
            {
                _selectedFacultyRow = matchingRow;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedFacultyRow)));
            }
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEditingFaculty)));
            if (value != null)
            {
                EmployeeCode = value.EmployeeCode;
                FacultyName = value.Name;
                FacultyShortName = value.ShortName ?? string.Empty;
                RefreshCabins(value.CabinRoomId);
                SelectedCabin = value.CabinRoomId is Guid cabinId
                    ? CabinOptions.FirstOrDefault(x => x.RoomId == cabinId)
                    : null;
                MinimumHours = value.MinimumWeeklyHours.ToString(CultureInfo.InvariantCulture);
                TargetHours = value.TargetWeeklyHours.ToString(CultureInfo.InvariantCulture);
                MaximumHours = value.MaximumWeeklyHours.ToString(CultureInfo.InvariantCulture);
                FacultyMessage = value.CabinRoomId is Guid assignedId && SelectedCabin?.RoomId != assignedId
                    ? "The previous cabin is no longer an active cabin. Choose an active cabin before saving."
                    : value.CabinRoomId == null
                        ? "This faculty member has no cabin. Select an active cabin before saving."
                        : "Editing selected faculty details.";
            }
            else
            {
                RefreshCabins(null);
            }
            RefreshFacultyPreferences();
        }
    }
    public event EventHandler? DownloadFacultyPreferenceTemplateRequested;
    public event EventHandler? ImportFacultyPreferencesRequested;
    public event EventHandler? ExportFacultyReportRequested;

    public MainWindowViewModel(string? databasePath = null)
    {
        _databasePath = databasePath ?? ProjectDatabase.DefaultDatabasePath;
        _generateCommand = new DelegateCommand(Generate, () => !IsGenerating);
        SaveTimeSlotsCommand = new DelegateCommand(SaveTimeSlots);
        AddTimeSlotCommand = new DelegateCommand(AddTimeSlot);
        RemoveTimeSlotCommand = new DelegateCommand(RemoveTimeSlot);
        ToggleTimetableEntryLockCommand = new DelegateCommand(ToggleTimetableEntryLock);
        LoadTimeSlots();
        RefreshTimetableAcademicYears();
        LoadTimetableEntries();
        SaveFacultyCommand = new DelegateCommand(SaveFaculty);
        ToggleFacultyActiveCommand = new DelegateCommand(ToggleFacultyActive);
        DeleteFacultyCommand = new DelegateCommand(DeleteFaculty);
        CancelFacultyEditCommand = new DelegateCommand(CancelFacultyEdit);
        DownloadFacultyPreferenceTemplateCommand = new DelegateCommand(() => DownloadFacultyPreferenceTemplateRequested?.Invoke(this, EventArgs.Empty));
        ImportFacultyPreferencesCommand = new DelegateCommand(() => ImportFacultyPreferencesRequested?.Invoke(this, EventArgs.Empty));
        RefreshFacultyLoadCommand = new DelegateCommand(RefreshFacultyLoad);
        ExportFacultyReportCommand = new DelegateCommand(() => ExportFacultyReportRequested?.Invoke(this, EventArgs.Empty));
        RefreshFaculty();
        InitializeTimeSlotRules();
        RefreshMasterTimetable();
        InitializeIndividualTimetables();
    }

    public FacultyPreferenceImportPreview ValidateFacultyPreferenceImport(Stream stream)
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var preview = FacultyPreferenceWorkbook.Validate(db, stream);
            FacultyMessage = preview.CanImport
                ? $"Workbook validated: {preview.Rows.Count} faculty row(s) ready to review."
                : $"Workbook has {preview.Errors.Count} validation error(s); no preferences were changed.";
            return preview;
        }
        catch (Exception exception)
        {
            FacultyMessage = $"Could not validate preferences: {exception.GetBaseException().Message}";
            return new FacultyPreferenceImportPreview([], [FacultyMessage]);
        }
    }

    public void ReportFacultyPreferenceError(string message) => FacultyMessage = message;

    public void ConfirmFacultyPreferenceImport(FacultyPreferenceImportPreview preview)
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            FacultyPreferenceWorkbook.Apply(db, preview);
            RefreshFacultyPreferences();
            FacultyMessage = $"Imported ranked preferences for {preview.Rows.Count} faculty member(s).";
        }
        catch (Exception exception)
        {
            FacultyMessage = $"Import failed; no preferences were changed: {exception.GetBaseException().Message}";
        }
    }

    public byte[] CreateFacultyPreferenceTemplate()
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        return FacultyPreferenceWorkbook.GenerateTemplate(db);
    }

    public byte[] CreateFacultyDetailsTemplate()
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        return MasterDataWorkbook.CreateFacultyTemplate(db);
    }

    public void ImportFacultyDetails(Stream input)
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var count = MasterDataWorkbook.ImportFaculty(db, input);
        ClearFacultyForm();
        RefreshFaculty();
        RefreshFacultyLoad();
        FacultyMessage = $"Imported details for {count} faculty member(s). Preferences are unchanged.";
    }

    public byte[] CreateFacultyReportWorkbook()
    {
        RefreshFacultyLoad();
        if (FacultyLoadMessage.StartsWith("Could not load faculty hours:", StringComparison.Ordinal))
            throw new InvalidOperationException(FacultyLoadMessage);
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        return FacultyReportWorkbook.Generate(db, FacultyLoadRows.ToList());
    }

    public void ReportFacultyLoadExportError(string message) => FacultyLoadMessage = message;

    public void RefreshFacultyLoad()
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var faculty = db.Faculty.AsNoTracking().OrderBy(x => x.EmployeeCode)
                .Select(x => new { x.Id, x.EmployeeCode, x.Name, x.TargetWeeklyHours, x.MaximumWeeklyHours, x.IsActive })
                .ToList();
            var entries = TimetableEntriesForSelectedYear(db)
                .Where(x => x.FacultyOverrideId != null)
                .Select(x => new FacultyLoadEntry(x.Id, x.FacultyOverrideId!.Value, x.SessionType, x.Duration,
                    x.RoomId, x.Room.AllowCombinedLab, x.CourseOffering.SubjectId, x.StartTimePeriodId))
                .ToList();
            var uniqueEntries = entries
                .GroupBy(x => new FacultyLoadDeduplicationKey(
                    x.FacultyId, x.RoomId, x.StartTimePeriodId, x.Duration, x.SubjectId,
                    x.SessionType == SessionType.Lab && x.AllowCombinedLab ? null : x.EntryId))
                .Select(group => group.First())
                .GroupBy(x => x.FacultyId)
                .ToDictionary(group => group.Key, group => new
                {
                    LectureHours = group.Where(x => x.SessionType == SessionType.Lecture).Sum(x => x.Duration),
                    LabHours = group.Where(x => x.SessionType == SessionType.Lab).Sum(x => x.Duration),
                    TutorialHours = group.Where(x => x.SessionType == SessionType.Tutorial).Sum(x => x.Duration)
                });

            FacultyLoadRows.Clear();
            foreach (var member in faculty)
            {
                uniqueEntries.TryGetValue(member.Id, out var load);
                FacultyLoadRows.Add(new FacultyLoadRow(member.EmployeeCode, member.Name,
                    load?.LectureHours ?? 0, load?.LabHours ?? 0, load?.TutorialHours ?? 0,
                    member.TargetWeeklyHours, member.MaximumWeeklyHours, member.IsActive));
            }
            FacultyLoadMessage = entries.Count == 0
                ? "No faculty assignments are saved in the master timetable yet."
                : "Load hours reflect the saved timetable, including manual faculty and schedule edits.";
        }
        catch (Exception exception)
        {
            FacultyLoadRows.Clear();
            FacultyLoadMessage = $"Could not load faculty hours: {exception.GetBaseException().Message}";
        }
    }

    private void RefreshFacultyPreferences()
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var preferences = db.FacultyPreferences.AsNoTracking()
            .Include(x => x.Preference1Subject).Include(x => x.Preference2Subject).Include(x => x.Preference3Subject)
            .Include(x => x.Preference4Subject).Include(x => x.Preference5Subject)
            .ToDictionary(x => x.FacultyId);
        foreach (var row in FacultyDirectory)
        {
            preferences.TryGetValue(row.Id, out var pref);
            row.UpdatePreferences(
                pref?.Preference1Subject is { IsActive: true } first ? first.Name : null,
                pref?.Preference2Subject is { IsActive: true } second ? second.Name : null,
                pref?.Preference3Subject is { IsActive: true } third ? third.Name : null,
                pref?.Preference4Subject is { IsActive: true } fourth ? fourth.Name : null,
                pref?.Preference5Subject is { IsActive: true } fifth ? fifth.Name : null);
        }
        FacultyPreferences.Clear();
        if (SelectedFaculty != null && preferences.TryGetValue(SelectedFaculty.Id, out var selected))
        {
            FacultyPreferences.Add(new(1, selected.Preference1Subject is { IsActive: true } first ? first.Name : null));
            FacultyPreferences.Add(new(2, selected.Preference2Subject is { IsActive: true } second ? second.Name : null));
            FacultyPreferences.Add(new(3, selected.Preference3Subject is { IsActive: true } third ? third.Name : null));
            FacultyPreferences.Add(new(4, selected.Preference4Subject is { IsActive: true } fourth ? fourth.Name : null));
            FacultyPreferences.Add(new(5, selected.Preference5Subject is { IsActive: true } fifth ? fifth.Name : null));
        }
    }

    private void RefreshFaculty()
    {
        ProjectDatabase.InitializeAsync(_databasePath).GetAwaiter().GetResult();
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var assignedCabinNames = db.Rooms.AsNoTracking()
            .Where(x => x.IsActive && x.SpaceType == PhysicalSpaceType.Cabin)
            .ToDictionary(x => x.Id, x => x.Name);
        var facultyMembers = db.Faculty.AsNoTracking().OrderBy(x => x.EmployeeCode).ToList();
        Faculty.Clear();
        FacultyDirectory.Clear();
        foreach (var faculty in facultyMembers)
        {
            Faculty.Add(faculty);
            var cabinName = faculty.CabinRoomId is Guid cabinId && assignedCabinNames.TryGetValue(cabinId, out var name)
                ? name
                : "—";
            FacultyDirectory.Add(new FacultyDirectoryRow(faculty, cabinName));
        }
        RefreshFacultyPreferences();
        RefreshCabins(SelectedCabin?.RoomId);
    }

    private void RefreshCabins(Guid? preferredRoomId)
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var assignedByOthers = db.Faculty.AsNoTracking()
                .Where(x => x.CabinRoomId != null && (SelectedFaculty == null || x.Id != SelectedFaculty.Id))
                .GroupBy(x => x.CabinRoomId!.Value)
                .Select(x => new { RoomId = x.Key, AssignmentCount = x.Count() })
                .ToDictionary(x => x.RoomId, x => x.AssignmentCount);
            var activeCabins = db.Rooms.AsNoTracking().Include(x => x.Building)
                .Where(x => x.IsActive && x.SpaceType == PhysicalSpaceType.Cabin)
                .OrderBy(x => x.Building.Name).ThenBy(x => x.Name)
                .Select(x => new { x.Id, x.Name, x.CabinCapacity, BuildingName = x.Building.Name })
                .ToList()
                .Where(x => !assignedByOthers.TryGetValue(x.Id, out var assignmentCount) || assignmentCount < x.CabinCapacity)
                .DistinctBy(x => x.Id)
                .ToList();

            CabinOptions.Clear();
            foreach (var room in activeCabins)
                CabinOptions.Add(new CabinOption(room.Id, room.Name));
            SelectedCabin = preferredRoomId is Guid id
                ? CabinOptions.FirstOrDefault(x => x.RoomId == id)
                : null;
            if (preferredRoomId != null && SelectedCabin == null)
                FacultyMessage = "The selected cabin is no longer available. Choose an active, unassigned cabin.";
            else if (SelectedFaculty?.CabinRoomId != null && SelectedCabin == null)
                FacultyMessage = "The assigned cabin is no longer active or no longer a cabin. Select an available cabin before saving.";
        }
        catch (Exception exception)
        {
            FacultyMessage = $"Could not load cabins: {exception.GetBaseException().Message}";
        }
    }

    public void RefreshFacultyCabinData()
    {
        RefreshCabins(SelectedCabin?.RoomId);
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var assignedCabins = db.Faculty.AsNoTracking()
            .ToDictionary(x => x.Id, x => x.CabinRoomId);
        var activeCabinNames = db.Rooms.AsNoTracking()
            .Where(x => x.IsActive && x.SpaceType == PhysicalSpaceType.Cabin)
            .ToDictionary(x => x.Id, x => x.Name);
        foreach (var row in FacultyDirectory)
        {
            assignedCabins.TryGetValue(row.Id, out var assignedCabinId);
            row.Faculty.CabinRoomId = assignedCabinId;
            var cabinName = assignedCabinId is Guid id && activeCabinNames.TryGetValue(id, out var name)
                ? name
                : "—";
            row.UpdateDesignatedCabin(cabinName);
        }
    }

    private void SaveFaculty()
    {
        if (string.IsNullOrWhiteSpace(EmployeeCode) || string.IsNullOrWhiteSpace(FacultyName))
        {
            FacultyMessage = "Faculty ID and full name are required.";
            return;
        }
        if (!int.TryParse(MinimumHours, out var minimum) || !int.TryParse(TargetHours, out var target) || !int.TryParse(MaximumHours, out var maximum) || minimum < 0 || minimum > target || target > maximum)
        {
            FacultyMessage = "Use whole numbers where 0 ≤ minimum ≤ target ≤ maximum.";
            return;
        }
        if (SelectedCabin == null)
        {
            FacultyMessage = "Select an active cabin before saving this faculty member.";
            return;
        }
        var cabinRoomId = SelectedCabin.RoomId;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var cabin = db.Rooms.AsNoTracking()
            .Where(x => x.Id == cabinRoomId && x.IsActive && x.SpaceType == PhysicalSpaceType.Cabin)
            .Select(x => new { x.Id, x.CabinCapacity })
            .FirstOrDefault();
        if (cabin == null)
        {
            FacultyMessage = "The selected cabin is no longer active or is not a cabin. Refresh the cabin list and choose an active cabin.";
            return;
        }
        var assignmentCount = db.Faculty.Count(x => x.CabinRoomId == cabinRoomId && (SelectedFaculty == null || x.Id != SelectedFaculty.Id));
        if (assignmentCount >= cabin.CabinCapacity)
        {
            RefreshFacultyCabinData();
            FacultyMessage = "This cabin has reached its faculty capacity. Select another available cabin.";
            return;
        }
        if (db.Faculty.Any(x => x.EmployeeCode == EmployeeCode.Trim() && (SelectedFaculty == null || x.Id != SelectedFaculty.Id)))
        {
            FacultyMessage = $"Faculty code {EmployeeCode.Trim()} already exists.";
            return;
        }
        if (SelectedFaculty == null)
        {
            db.Faculty.Add(new FacultyEntity { EmployeeCode = EmployeeCode.Trim(), Name = FacultyName.Trim(), ShortName = string.IsNullOrWhiteSpace(FacultyShortName) ? null : FacultyShortName.Trim(), CabinRoomId = cabinRoomId, MinimumWeeklyHours = minimum, TargetWeeklyHours = target, MaximumWeeklyHours = maximum, IsActive = true });
        }
        else
        {
            var faculty = db.Faculty.First(x => x.Id == SelectedFaculty.Id);
            faculty.EmployeeCode = EmployeeCode.Trim();
            faculty.Name = FacultyName.Trim();
            faculty.ShortName = string.IsNullOrWhiteSpace(FacultyShortName) ? null : FacultyShortName.Trim();
            faculty.CabinRoomId = cabinRoomId;
            faculty.MinimumWeeklyHours = minimum;
            faculty.TargetWeeklyHours = target;
            faculty.MaximumWeeklyHours = maximum;
        }
        try
        {
            db.SaveChanges();
            var savedFacultyId = SelectedFaculty?.Id;
            var savedFacultyName = FacultyName.Trim();
            RefreshFaculty();
            if (savedFacultyId is Guid id)
                SelectedFacultyRow = FacultyDirectory.FirstOrDefault(x => x.Id == id);
            else
                ClearFacultyForm();
            FacultyMessage = $"Saved {savedFacultyName}.";
        }
        catch (Exception exception) when (exception is DbUpdateException or SqliteException or InvalidOperationException)
        {
            FacultyMessage = $"Could not save faculty: {exception.GetBaseException().Message}";
        }
    }

    public void CancelFacultyEdit()
    {
        SelectedFacultyRow = null;
        ClearFacultyForm();
        FacultyMessage = "Editing cancelled. Select a faculty member or enter details for a new one.";
    }

    private void ClearFacultyForm()
    {
        EmployeeCode = FacultyName = FacultyShortName = string.Empty;
        MinimumHours = "0";
        TargetHours = "18";
        MaximumHours = "24";
        SelectedCabin = null;
        SelectedFaculty = null;
    }

    private void ToggleFacultyActive()
    {
        if (SelectedFaculty == null) { FacultyMessage = "Select a faculty member to toggle."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var faculty = db.Faculty.FirstOrDefault(x => x.Id == SelectedFaculty.Id);
        if (faculty == null) return;
        faculty.IsActive = !faculty.IsActive;
        db.SaveChanges();
        FacultyMessage = faculty.IsActive ? "Activated." : "Deactivated.";
        SelectedFaculty = null;
        RefreshFaculty();
    }

    public void SetFacultyActive(FacultyDirectoryRow row, bool isActive)
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var faculty = db.Faculty.FirstOrDefault(x => x.Id == row.Id);
            if (faculty == null)
            {
                FacultyMessage = "This faculty member is no longer available.";
                return;
            }
            faculty.IsActive = isActive;
            db.SaveChanges();

            row.UpdateIsActive(isActive);
            var facultyInList = Faculty.FirstOrDefault(x => x.Id == row.Id);
            if (facultyInList != null) facultyInList.IsActive = isActive;
            FacultyMessage = isActive
                ? $"Activated {row.Name}."
                : $"Deactivated {row.Name}.";
            RefreshMasterTimetable();
        }
        catch (Exception exception)
        {
            FacultyMessage = $"Could not update faculty status: {exception.GetBaseException().Message}";
        }
    }

    private void DeleteFaculty()
    {
        if (SelectedFaculty == null) { FacultyMessage = "Select a faculty member to delete."; return; }
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var faculty = db.Faculty.FirstOrDefault(x => x.Id == SelectedFaculty.Id);
            if (faculty == null) return;
            if (db.CourseOfferings.Any(x => x.FacultyId == faculty.Id || x.SecondFacultyId == faculty.Id))
            {
                FacultyMessage = "Cannot delete a faculty member that is used by course offerings.";
                return;
            }
            db.Faculty.Remove(faculty);
            db.SaveChanges();
        }
        catch (Exception exception) when (exception is DbUpdateException or SqliteException)
        {
            FacultyMessage = $"Could not delete faculty: {exception.GetBaseException().Message}";
            return;
        }
        FacultyMessage = "Deleted.";
        SelectedFaculty = null;
        RefreshFaculty();
    }

    public bool RefreshTimetableAcademicYears()
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var years = db.AcademicYears.AsNoTracking().OrderByDescending(x => x.Name).ToList();
        if (_timetableAcademicYears.Select(x => (x.Id, x.Name, x.IsActive))
            .SequenceEqual(years.Select(x => (x.Id, x.Name, x.IsActive)))) return false;

        var selectedId = _selectedTimetableAcademicYear?.Id;
        Set(ref _timetableAcademicYears, years, nameof(TimetableAcademicYears));
        Set(ref _selectedTimetableAcademicYear,
            years.FirstOrDefault(x => x.Id == selectedId) ?? years.FirstOrDefault(x => x.IsActive) ?? years.FirstOrDefault(),
            nameof(SelectedTimetableAcademicYear));
        return true;
    }

    public void RefreshSelectedTimetables()
    {
        LoadTimetableEntries();
        RefreshSlotFacultyAssignmentOptions();
        RefreshMasterTimetable();
        RefreshIndividualTimetables();
    }

    private IQueryable<CourseOfferingEntity> TimetableOfferings(AppDbContext db)
    {
        var year = SelectedTimetableAcademicYear;
        var yearId = year?.Id;
        var offerings = db.CourseOfferings.AsNoTracking().Where(x => x.AcademicYearId == yearId);
        return year?.IsActive == true
            ? offerings.Where(x => x.IsActive && x.Subject.IsActive && x.Section.IsActive
                && x.Section.Semester.AcademicYearId == yearId
                && x.Section.Semester.IsActive && x.Section.Semester.Branch.IsActive)
            : offerings;
    }

    private IQueryable<TimetableEntryEntity> TimetableEntriesForSelectedYear(AppDbContext db)
    {
        var offeringIds = TimetableOfferings(db).Select(x => x.Id);
        return db.TimetableEntries.AsNoTracking().Where(entry => offeringIds.Contains(entry.CourseOfferingId));
    }

    private async void Generate()
    {
        if (IsGenerating) return;
        Set(ref _isGenerating, true, nameof(IsGenerating));
        _generateCommand.RaiseCanExecuteChanged();
        try
        {
            await GenerateAsync();
        }
        catch (Exception exception)
        {
            Status = "GENERATION FAILED";
            Summary = exception.GetBaseException().Message;
        }
        finally
        {
            Set(ref _isGenerating, false, nameof(IsGenerating));
            _generateCommand.RaiseCanExecuteChanged();
        }
    }

    private async Task GenerateAsync()
    {
        if (RefreshTimetableAcademicYears()) RefreshSelectedTimetables();
        if (SelectedTimetableAcademicYear is not { IsActive: true } year)
        {
            Status = "SETUP REQUIRED";
            Summary = "Select an active academic year before generating a timetable.";
            return;
        }

        var solveLimit = SelectedSolveLimitMinutes;
        Status = "GENERATING TIMETABLE";
        Summary = $"Searching for a valid schedule for {year.Name} for up to {solveLimit} minutes.";
        await using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        await db.Database.OpenConnectionAsync();
        var entryService = new TimetableEntryService(db);
        var dataVersion = await entryService.ReadDataVersionAsync();
        TimetableGenerator.Core.TimetableProblem problem;
        try
        {
            problem = new PersistedTimetableProblemFactory(db).Create(year.Id);
        }
        catch (InvalidOperationException exception)
        {
            Status = "SETUP REQUIRED";
            Summary = exception.Message;
            return;
        }
        var settings = new SolverSettings(MaximumSolveSeconds: solveLimit * 60);
        var result = await Task.Run(() => TimetableSolver.Solve(problem, settings));
        if (result.Status == GenerationStatus.TimedOut)
        {
            Status = "SOLVE TIME LIMIT REACHED";
            Summary = $"No complete timetable was found within {solveLimit} minutes. The saved timetable was not changed. Try a longer solve limit above, or review room availability, locked slots, and required teaching hours. A timeout does not prove that no valid timetable exists.";
            return;
        }
        if (result.Status is not (GenerationStatus.Optimal or GenerationStatus.Feasible))
        {
            Status = result.Status.ToString().ToUpperInvariant();
            Summary = $"No new timetable was generated. The last saved timetable is still shown.{Environment.NewLine}{string.Join(Environment.NewLine, result.Diagnostics)}";
            return;
        }

        Status = "SAVING TIMETABLE";
        try
        {
            if (!await entryService.TryReplaceEntriesForAcademicYearAsync(year.Id, result.Entries, dataVersion))
            {
                Status = "SETUP CHANGED";
                Summary = "The project changed during generation. Generate again to use the latest saved setup and timetable edits.";
                return;
            }
            var savedCount = result.Entries.Sum(entry => entry.CoveredOfferings.Count);
            RefreshSelectedTimetables();
            Status = "MASTER TIMETABLE GENERATED";
            var facultyAssigned = result.Entries.Count(x => x.Faculty is not null);
            Summary = $"{year.Name} · {facultyAssigned} of {result.Entries.Count} scheduled sessions assigned faculty where possible; {savedCount} division placements. Select a subject and room cell to change or clear an assignment.";
        }
        catch (Exception exception)
        {
            Status = "TIMETABLE SAVE FAILED";
            Summary = exception.GetBaseException().Message;
        }
    }

    private void LoadTimeSlots()
    {
        ProjectDatabase.InitializeAsync(_databasePath).GetAwaiter().GetResult();
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var entities = db.TimePeriods.OrderBy(x => x.Day).ThenBy(x => x.PeriodNumber).ToList();
        if (entities.Count == 0)
        {
            var periods = DefaultTimeSlots();
            foreach (var day in DayOrder)
                db.TimePeriods.AddRange(periods.Select(p => new TimePeriodEntity { Day = day, PeriodNumber = p.Number, StartTime = p.Start, EndTime = p.End, IsBreak = p.IsBreak }));
            db.SaveChanges();
            entities = db.TimePeriods.OrderBy(x => x.Day).ThenBy(x => x.PeriodNumber).ToList();
        }

        TimeSlots.Clear();
        var periodsByNumber = entities.GroupBy(x => x.PeriodNumber).OrderBy(x => x.Key).ToList();
        foreach (var periods in periodsByNumber)
        {
            var period = periods.First();
            TimeSlots.Add(new TimeSlotRow(period.PeriodNumber, DefaultName(period.PeriodNumber, period.IsBreak), period.StartTime, period.EndTime, period.IsBreak,
                periods.Select(x => x.Day).ToHashSet(StringComparer.Ordinal)) { SavedNumber = period.PeriodNumber });
        }
        RefreshSlotContextDisplay();
    }

    private void AddTimeSlot()
    {
        var ordered = TimeSlots.OrderBy(x => x.Number).ToList();
        var number = ordered.Count == 0 ? 1 : ordered[^1].Number + 1;
        var start = ordered.Count == 0 ? new TimeOnly(9, 0) : ordered[^1].EndTime;
        var end = start.AddHours(1);
        var activeDays = TimeSlots.SelectMany(x => x.WorkingDayNames).ToHashSet(StringComparer.Ordinal);
        if (activeDays.Count == 0) activeDays = DayOrder.ToHashSet(StringComparer.Ordinal);
        TimeSlotRow row = new(number, $"Lecture {number}", start, end, false, activeDays);
        TimeSlots.Add(row);
        SelectedTimeSlot = row;
        TimeSlotMessage = "New period added. Set its details and save.";
    }

    private void RemoveTimeSlot()
    {
        if (SelectedTimeSlot == null) { TimeSlotMessage = "Select a period to remove."; return; }
        TimeSlots.Remove(SelectedTimeSlot);
        var ordered = TimeSlots.OrderBy(x => x.Number).ToList();
        for (var index = 0; index < ordered.Count; index++) ordered[index].Number = index + 1;
        SelectedTimeSlot = null;
        TimeSlotMessage = "Period removed from the grid. Save to apply the change.";
    }

    private void SaveTimeSlots()
    {
        if (TimeSlots.Count == 0) { TimeSlotMessage = "Add at least one time slot."; return; }
        var ordered = TimeSlots.OrderBy(x => x.Number).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            var row = ordered[i];
            if (row.Number < 1 || string.IsNullOrWhiteSpace(row.Name) || row.StartTime >= row.EndTime)
            { TimeSlotMessage = $"{row.Name}: enter a name and an end time later than the start time."; return; }
            row.IsBreak = row.Type == "Break";
        }
        var enabledDayNames = ordered.SelectMany(x => x.WorkingDayNames).ToHashSet(StringComparer.Ordinal);
        if (enabledDayNames.Count == 0) { TimeSlotMessage = "Assign at least one period to a working day."; return; }

        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            using var transaction = db.Database.BeginTransaction();
            var existing = db.TimePeriods.ToList();
            var rowsBySavedNumber = ordered.Where(row => row.SavedNumber.HasValue).ToDictionary(row => row.SavedNumber!.Value);
            var existingBySlot = existing.ToDictionary(x => (x.Day, x.PeriodNumber));
            var removed = existing.Where(period => !rowsBySavedNumber.TryGetValue(period.PeriodNumber, out var row)
                || !row.WorkingDayNames.Contains(period.Day)).ToList();
            var unavailable = removed.Concat(existing.Where(period => !period.IsBreak &&
                rowsBySavedNumber.TryGetValue(period.PeriodNumber, out var row) && row.IsBreak != row.OriginalIsBreak && row.IsBreak)).ToList();
            var unavailableIds = unavailable.Select(x => x.Id).ToHashSet();
            if (unavailableIds.Count > 0)
            {
                var unavailableByDay = unavailable.ToLookup(x => x.Day);
                var scheduledSpans = db.TimetableEntries.Select(entry => new
                {
                    entry.StartTimePeriod.Day, entry.StartTimePeriod.PeriodNumber, entry.Duration
                }).ToList();
                if (scheduledSpans.Any(span => unavailableByDay[span.Day].Any(period =>
                        period.PeriodNumber >= span.PeriodNumber && period.PeriodNumber - span.PeriodNumber < span.Duration))
                    || db.Availability.Any(x => unavailableIds.Contains(x.TimePeriodId))
                    || db.TimeSlotRules.Any(x => unavailableIds.Contains(x.TimePeriodId)))
                {
                    TimeSlotMessage = "Cannot remove or turn a period into a break while it is used by a timetable entry, availability, or a time-slot rule.";
                    return;
                }
            }

            db.TimePeriods.RemoveRange(removed);
            // Vacate old numbers before renumbering so SQLite's unique day/number index cannot collide.
            var temporaryNumber = checked(existing.Select(period => period.PeriodNumber).DefaultIfEmpty(0).Max() + ordered.Count);
            foreach (var period in existing.Except(removed))
                if (rowsBySavedNumber[period.PeriodNumber].Number != period.PeriodNumber)
                    period.PeriodNumber = checked(++temporaryNumber);
            db.SaveChanges();

            foreach (var day in AllDayOrder)
            foreach (var row in ordered.Where(row => row.WorkingDayNames.Contains(day)))
            {
                if (row.SavedNumber is int savedNumber && existingBySlot.TryGetValue((day, savedNumber), out var period))
                {
                    period.PeriodNumber = row.Number;
                    if (row.StartTime != row.OriginalStartTime) period.StartTime = row.StartTime;
                    if (row.EndTime != row.OriginalEndTime) period.EndTime = row.EndTime;
                    if (row.IsBreak != row.OriginalIsBreak) period.IsBreak = row.IsBreak;
                }
                else
                {
                    db.TimePeriods.Add(new TimePeriodEntity { Day = day, PeriodNumber = row.Number, StartTime = row.StartTime, EndTime = row.EndTime, IsBreak = row.IsBreak });
                }
            }
            foreach (var day in db.ChangeTracker.Entries<TimePeriodEntity>().Select(entry => entry.Entity).GroupBy(period => period.Day))
            {
                var dayPeriods = day.OrderBy(period => period.PeriodNumber).ToList();
                if (dayPeriods.Any(period => period.StartTime >= period.EndTime) ||
                    dayPeriods.Zip(dayPeriods.Skip(1), (left, right) => left.EndTime > right.StartTime).Any(overlaps => overlaps))
                {
                    TimeSlotMessage = $"Teaching periods overlap or have invalid times on {day.Key}.";
                    return;
                }
            }
            db.SaveChanges();
            transaction.Commit();
            TimeSlotMessage = "Time slot configuration saved.";
            LoadTimeSlots();
            RefreshSelectedTimetables();
        }
        catch (Exception exception) { TimeSlotMessage = $"Could not save time slots: {exception.GetBaseException().Message}"; }
    }

    private void LoadTimetableEntries()
    {
        TimetableEntries.Clear();
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var service = new TimetableEntryService(db);
            if (SelectedTimetableAcademicYear is { } year)
            {
                var entries = service.GetEntriesByAcademicYearAsync(year.Id, includeInactive: !year.IsActive).GetAwaiter().GetResult();
                foreach (var entry in entries.OrderBy(x => x.StartPeriod.Day).ThenBy(x => x.StartPeriod.PeriodNumber))
                    TimetableEntries.Add(new TimetableEntryRow(entry.Id, entry.StartPeriod.Day, entry.StartPeriod.PeriodNumber, entry.StartPeriod.StartTime, entry.StartPeriod.EndTime, entry.Subject.Code, entry.Section.Name, entry.FacultyNames, entry.Room.Name, entry.SessionType.ToString(), entry.IsLocked));
            }
        }
        catch { /* Database initialization may still be in progress during construction. */ }
        RefreshSlotContextDisplay();
    }

    private void ToggleTimetableEntryLock()
    {
        var selected = SelectedTimetableEntry;
        if (selected == null) { TimeSlotMessage = "Select a scheduled lecture or lab first."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var entity = db.TimetableEntries.FirstOrDefault(x => x.Id == selected.Id);
        if (entity == null) { TimeSlotMessage = "This timetable entry is no longer available."; LoadTimetableEntries(); return; }
        entity.IsLocked = !entity.IsLocked;
        db.SaveChanges();
        selected.IsLocked = entity.IsLocked;
        TimeSlotMessage = entity.IsLocked ? "Entry locked and will be preserved during generation." : "Entry unlocked and saved.";
        LoadTimetableEntries();
    }

    private static List<(int Number, TimeOnly Start, TimeOnly End, bool IsBreak)> DefaultTimeSlots() =>
    [
        (1, new(10,55), new(11,55), false), (2, new(11,55), new(12,55), false),
        (3, new(12,55), new(13,20), true), (4, new(13,20), new(14,20), false),
        (5, new(14,20), new(15,20), false), (6, new(15,20), new(15,30), true),
        (7, new(15,30), new(16,30), false), (8, new(16,30), new(17,30), false)
    ];
    private static string DefaultName(int n, bool isBreak) => isBreak ? $"Break {(n == 3 ? 1 : 2)}" : $"Lecture {n switch { 1 => 1, 2 => 2, 4 => 3, 5 => 4, 7 => 5, _ => 6 }}";
    private static readonly string[] DayOrder = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday"];
    private static readonly string[] AllDayOrder = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];

    private sealed record FacultyLoadEntry(Guid EntryId, Guid FacultyId, SessionType SessionType, int Duration,
        Guid RoomId, bool AllowCombinedLab, Guid SubjectId, Guid StartTimePeriodId);
    private readonly record struct FacultyLoadDeduplicationKey(Guid FacultyId, Guid RoomId, Guid StartTimePeriodId,
        int Duration, Guid SubjectId, Guid? EntryId);

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null) { field = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName)); }
    private sealed class DelegateCommand(Action execute, Func<bool>? canExecute = null) : ICommand
    {
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

        public void Execute(object? parameter)
        {
            if (CanExecute(parameter)) execute();
        }

    }

}

public sealed record DaySchedule(string Name, IReadOnlyList<PeriodCell> Periods);
public sealed record PeriodCell(string Label, string Content);
public sealed class TimeSlotRow(int number, string name, TimeOnly startTime, TimeOnly endTime, bool isBreak, HashSet<string> workingDays) : INotifyPropertyChanged
{
    private int _number = number;
    private bool _isBreak = isBreak;
    private string _name = name;
    private TimeOnly _startTime = startTime;
    private TimeOnly _endTime = endTime;
    private readonly Dictionary<string, string> _scheduleText = new(StringComparer.Ordinal);
    private bool _canEditSlot = true;
    internal int? SavedNumber { get; init; }
    internal TimeOnly OriginalStartTime { get; } = startTime;
    internal TimeOnly OriginalEndTime { get; } = endTime;
    internal bool OriginalIsBreak { get; } = isBreak;
    public int Number { get => _number; set { if (_number == value) return; _number = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Number))); } }
    public string Name { get => _name; set { if (_name == value) return; _name = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name))); } }
    public TimeOnly StartTime { get => _startTime; set { if (_startTime == value) return; _startTime = value; NotifyTimeChanged(); } }
    public TimeOnly EndTime { get => _endTime; set { if (_endTime == value) return; _endTime = value; NotifyTimeChanged(); } }
    public string TimeRange => $"{StartTime:h:mm}–{EndTime:h:mm}";
    public bool IsBreak { get => _isBreak; set { if (_isBreak == value) return; _isBreak = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsBreak))); PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Type))); NotifyDayCellLabels(); } }
    public string Type { get => IsBreak ? "Break" : "Teaching"; set { IsBreak = string.Equals(value, "Break", StringComparison.OrdinalIgnoreCase); } }
    public HashSet<string> WorkingDayNames { get; } = workingDays;
    public bool Monday { get => WorkingDayNames.Contains("Monday"); set => SetDay("Monday", value); }
    public bool Tuesday { get => WorkingDayNames.Contains("Tuesday"); set => SetDay("Tuesday", value); }
    public bool Wednesday { get => WorkingDayNames.Contains("Wednesday"); set => SetDay("Wednesday", value); }
    public bool Thursday { get => WorkingDayNames.Contains("Thursday"); set => SetDay("Thursday", value); }
    public bool Friday { get => WorkingDayNames.Contains("Friday"); set => SetDay("Friday", value); }
    public bool Saturday { get => WorkingDayNames.Contains("Saturday"); set => SetDay("Saturday", value); }
    public bool Sunday { get => WorkingDayNames.Contains("Sunday"); set => SetDay("Sunday", value); }
    public string MondayCellText => CellText("Monday", Monday);
    public string TuesdayCellText => CellText("Tuesday", Tuesday);
    public string WednesdayCellText => CellText("Wednesday", Wednesday);
    public string ThursdayCellText => CellText("Thursday", Thursday);
    public string FridayCellText => CellText("Friday", Friday);
    public string SaturdayCellText => CellText("Saturday", Saturday);
    public string SundayCellText => CellText("Sunday", Sunday);
    public bool CanEditSlot { get => _canEditSlot; private set { if (_canEditSlot == value) return; _canEditSlot = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanEditSlot))); } }
    private string CellText(string day, bool active) => _scheduleText.TryGetValue(day, out var text) ? text : active ? (IsBreak ? "BREAK" : "✓") : "—";
    public void SetScheduleText(string day, string text, bool canEdit)
    {
        _scheduleText[day] = text;
        CanEditSlot = canEdit;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs($"{day}CellText"));
    }
    private void SetDay(string day, bool enabled)
    {
        var wasActive = WorkingDayNames.Contains(day);
        if (wasActive == enabled) return;
        if (enabled) WorkingDayNames.Add(day); else WorkingDayNames.Remove(day);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(day));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs($"{day}CellText"));
    }
    private void NotifyTimeChanged() { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StartTime))); PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EndTime))); PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TimeRange))); }
    private void NotifyDayCellLabels()
    {
        foreach (var day in new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" })
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs($"{day}CellText"));
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
public sealed class WorkingDayRow(string name, bool enabled)
{
    public string Name { get; } = name;
    public bool IsEnabled { get; set; } = enabled;
}
public sealed class TimetableEntryRow(Guid id, string day, int period, TimeOnly start, TimeOnly end, string subject, string section, string faculty, string room, string session, bool isLocked) : INotifyPropertyChanged
{
    private bool _isLocked = isLocked;
    public Guid Id { get; } = id;
    public string Day { get; } = day;
    public string Period { get; } = $"{period} ({start:hh:mm tt}–{end:hh:mm tt})";
    public string Subject { get; } = subject;
    public string Section { get; } = section;
    public string Faculty { get; } = faculty;
    public string Room { get; } = room;
    public string Session { get; } = session;
    public bool IsLocked { get => _isLocked; set { _isLocked = value; PropertyChanged?.Invoke(this, new(nameof(IsLocked))); PropertyChanged?.Invoke(this, new(nameof(LockStatus))); } }
    public string LockStatus => IsLocked ? "🔒 Locked" : "Unlocked";
    public event PropertyChangedEventHandler? PropertyChanged;
}
public sealed record CabinOption(Guid RoomId, string Label);

public sealed class FacultyDirectoryRow(FacultyEntity faculty, string designatedCabin) : INotifyPropertyChanged
{
    private string _designatedCabin = designatedCabin;
    private string _preference1 = "—";
    private string _preference2 = "—";
    private string _preference3 = "—";
    private string _preference4 = "—";
    private string _preference5 = "—";

    public FacultyEntity Faculty { get; } = faculty;
    public Guid Id => Faculty.Id;
    public string EmployeeCode => Faculty.EmployeeCode;
    public string Name => Faculty.Name;
    public string? ShortName => Faculty.ShortName;
    public int MinimumWeeklyHours => Faculty.MinimumWeeklyHours;
    public int TargetWeeklyHours => Faculty.TargetWeeklyHours;
    public int MaximumWeeklyHours => Faculty.MaximumWeeklyHours;
    public bool IsActive => Faculty.IsActive;
    public string DesignatedCabin => _designatedCabin;
    public string Preference1 => _preference1;
    public string Preference2 => _preference2;
    public string Preference3 => _preference3;
    public string Preference4 => _preference4;
    public string Preference5 => _preference5;

    public event PropertyChangedEventHandler? PropertyChanged;

    public void UpdateDesignatedCabin(string value)
    {
        if (_designatedCabin == value) return;
        _designatedCabin = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DesignatedCabin)));
    }

    public void UpdateIsActive(bool value)
    {
        if (Faculty.IsActive == value) return;
        Faculty.IsActive = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsActive)));
    }

    public void UpdatePreferences(string? first, string? second, string? third, string? fourth, string? fifth)
    {
        Update(nameof(Preference1), ref _preference1, first ?? "—");
        Update(nameof(Preference2), ref _preference2, second ?? "—");
        Update(nameof(Preference3), ref _preference3, third ?? "—");
        Update(nameof(Preference4), ref _preference4, fourth ?? "—");
        Update(nameof(Preference5), ref _preference5, fifth ?? "—");
    }

    private void Update(string property, ref string field, string value)
    {
        if (field == value) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }
}

public sealed record FacultyPreferenceDisplay(int Rank, string? SubjectName)
{
    public string Label => $"Preference {Rank} — {SubjectName ?? "—"}";
}

public sealed record FacultyLoadRow(string EmployeeCode, string FacultyName, int LectureHours, int LabHours,
    int TutorialHours, int TargetWeeklyHours, int MaximumWeeklyHours, bool IsActive)
{
    public int TotalHours => LectureHours + LabHours + TutorialHours;
    public string Status => IsActive ? "Active" : "Inactive";
}

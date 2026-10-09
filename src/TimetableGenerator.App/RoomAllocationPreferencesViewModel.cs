using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public sealed class RoomAllocationPreferencesViewModel : INotifyPropertyChanged
{
    private readonly string _databasePath;
    private DepartmentEntity? _selectedLectureDepartment;
    private SemesterEntity? _selectedLectureSemester;
    private SectionEntity? _selectedLectureSection;
    private RoomEntity? _selectedClassroom;
    private SectionLectureRoomPreferenceEntity? _selectedLecturePreference;
    private DepartmentEntity? _selectedLabZoneDepartment;
    private DepartmentLabZonePreferenceEntity? _selectedLabZonePreference;
    private string _labZonePrefix = string.Empty;
    private string _lectureMessage = string.Empty;
    private string _labZoneMessage = string.Empty;

    public ObservableCollection<DepartmentEntity> Departments { get; } = [];
    public ObservableCollection<SemesterEntity> LectureSemesters { get; } = [];
    public ObservableCollection<SectionEntity> LectureSections { get; } = [];
    public ObservableCollection<RoomEntity> ClassroomRooms { get; } = [];
    public ObservableCollection<SectionLectureRoomPreferenceEntity> LecturePreferences { get; } = [];
    public ObservableCollection<DepartmentLabZonePreferenceEntity> LabZonePreferences { get; } = [];
    public ICommand SaveLecturePreferenceCommand { get; }
    public ICommand DeleteLecturePreferenceCommand { get; }
    public ICommand SaveLabZonePreferenceCommand { get; }
    public ICommand DeleteLabZonePreferenceCommand { get; }

    public DepartmentEntity? SelectedLectureDepartment { get => _selectedLectureDepartment; set { Set(ref _selectedLectureDepartment, value); LoadLectureSemesters(); } }
    public SemesterEntity? SelectedLectureSemester { get => _selectedLectureSemester; set { Set(ref _selectedLectureSemester, value); LoadLectureSections(); } }
    public SectionEntity? SelectedLectureSection { get => _selectedLectureSection; set => Set(ref _selectedLectureSection, value); }
    public RoomEntity? SelectedClassroom { get => _selectedClassroom; set => Set(ref _selectedClassroom, value); }
    public SectionLectureRoomPreferenceEntity? SelectedLecturePreference
    {
        get => _selectedLecturePreference;
        set
        {
            Set(ref _selectedLecturePreference, value);
            if (value == null) return;
            SelectedLectureDepartment = Departments.FirstOrDefault(x => x.Id == value.DepartmentId);
            SelectedLectureSemester = LectureSemesters.FirstOrDefault(x => x.Id == value.SemesterId);
            SelectedLectureSection = LectureSections.FirstOrDefault(x => x.Id == value.SectionId);
            SelectedClassroom = ClassroomRooms.FirstOrDefault(x => x.Id == value.RoomId);
        }
    }
    public DepartmentEntity? SelectedLabZoneDepartment { get => _selectedLabZoneDepartment; set => Set(ref _selectedLabZoneDepartment, value); }
    public DepartmentLabZonePreferenceEntity? SelectedLabZonePreference
    {
        get => _selectedLabZonePreference;
        set
        {
            Set(ref _selectedLabZonePreference, value);
            if (value == null) return;
            SelectedLabZoneDepartment = Departments.FirstOrDefault(x => x.Id == value.DepartmentId);
            LabZonePrefix = value.ZonePrefix;
        }
    }
    public string LabZonePrefix { get => _labZonePrefix; set => Set(ref _labZonePrefix, value); }
    public string LectureMessage { get => _lectureMessage; private set => Set(ref _lectureMessage, value); }
    public string LabZoneMessage { get => _labZoneMessage; private set => Set(ref _labZoneMessage, value); }

    public RoomAllocationPreferencesViewModel(string? databasePath = null)
    {
        _databasePath = databasePath ?? ProjectDatabase.DefaultDatabasePath;
        SaveLecturePreferenceCommand = new DelegateCommand(SaveLecturePreference);
        DeleteLecturePreferenceCommand = new DelegateCommand(DeleteLecturePreference);
        SaveLabZonePreferenceCommand = new DelegateCommand(SaveLabZonePreference);
        DeleteLabZonePreferenceCommand = new DelegateCommand(DeleteLabZonePreference);
        ProjectDatabase.InitializeAsync(_databasePath).GetAwaiter().GetResult();
        Refresh();
    }

    private void Refresh()
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        Departments.Clear();
        foreach (var department in db.Departments.AsNoTracking().OrderBy(x => x.Name)) Departments.Add(department);
        ClassroomRooms.Clear();
        foreach (var room in db.Rooms.AsNoTracking().Where(x => x.SpaceType == PhysicalSpaceType.Classroom).OrderBy(x => x.Name)) ClassroomRooms.Add(room);
        LecturePreferences.Clear();
        foreach (var preference in db.SectionLectureRoomPreferences.AsNoTracking().Include(x => x.Department).Include(x => x.Semester).Include(x => x.Section).Include(x => x.Room).OrderBy(x => x.Department.Name).ThenBy(x => x.Semester.Number).ThenBy(x => x.Section.Name)) LecturePreferences.Add(preference);
        LabZonePreferences.Clear();
        foreach (var preference in db.DepartmentLabZonePreferences.AsNoTracking().Include(x => x.Department).OrderBy(x => x.Department.Name)) LabZonePreferences.Add(preference);
    }

    private void LoadLectureSemesters()
    {
        LectureSemesters.Clear(); LectureSections.Clear();
        SelectedLectureSemester = null; SelectedLectureSection = null;
        if (SelectedLectureDepartment == null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var semester in db.Semesters.AsNoTracking().Include(x => x.Branch).Where(x => x.Branch.DepartmentId == SelectedLectureDepartment.Id).OrderBy(x => x.Number)) LectureSemesters.Add(semester);
    }

    private void LoadLectureSections()
    {
        LectureSections.Clear(); SelectedLectureSection = null;
        if (SelectedLectureSemester == null) return;
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        foreach (var section in db.Sections.AsNoTracking().Where(x => x.SemesterId == SelectedLectureSemester.Id).OrderBy(x => x.Name)) LectureSections.Add(section);
    }

    private void SaveLecturePreference()
    {
        if (SelectedLectureDepartment == null || SelectedLectureSemester == null || SelectedLectureSection == null || SelectedClassroom == null) { LectureMessage = "Select a department, semester, section, and classroom."; return; }
        if (SelectedClassroom.SpaceType != PhysicalSpaceType.Classroom) { LectureMessage = "Preferred lecture room must be a classroom."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        if (!db.Semesters.Include(x => x.Branch).Any(x => x.Id == SelectedLectureSemester.Id && x.Branch.DepartmentId == SelectedLectureDepartment.Id) || !db.Sections.Any(x => x.Id == SelectedLectureSection.Id && x.SemesterId == SelectedLectureSemester.Id) || !db.Rooms.Any(x => x.Id == SelectedClassroom.Id && x.SpaceType == PhysicalSpaceType.Classroom)) { LectureMessage = "The selected preference hierarchy is no longer valid."; return; }
        var preference = SelectedLecturePreference == null ? db.SectionLectureRoomPreferences.FirstOrDefault(x => x.DepartmentId == SelectedLectureDepartment.Id && x.SemesterId == SelectedLectureSemester.Id && x.SectionId == SelectedLectureSection.Id) : db.SectionLectureRoomPreferences.FirstOrDefault(x => x.Id == SelectedLecturePreference.Id);
        if (preference == null)
        {
            db.SectionLectureRoomPreferences.Add(new SectionLectureRoomPreferenceEntity { DepartmentId = SelectedLectureDepartment.Id, SemesterId = SelectedLectureSemester.Id, SectionId = SelectedLectureSection.Id, RoomId = SelectedClassroom.Id });
            LectureMessage = "Lecture room preference added.";
        }
        else
        {
            preference.DepartmentId = SelectedLectureDepartment.Id; preference.SemesterId = SelectedLectureSemester.Id; preference.SectionId = SelectedLectureSection.Id; preference.RoomId = SelectedClassroom.Id;
            LectureMessage = "Lecture room preference updated.";
        }
        db.SaveChanges();
        _selectedLecturePreference = null; OnPropertyChanged(nameof(SelectedLecturePreference)); Refresh();
    }

    private void DeleteLecturePreference()
    {
        if (SelectedLecturePreference == null) { LectureMessage = "Select a lecture preference to delete."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var preference = db.SectionLectureRoomPreferences.FirstOrDefault(x => x.Id == SelectedLecturePreference.Id);
        if (preference == null) return;
        db.SectionLectureRoomPreferences.Remove(preference); db.SaveChanges();
        LectureMessage = "Lecture room preference deleted."; _selectedLecturePreference = null; OnPropertyChanged(nameof(SelectedLecturePreference)); Refresh();
    }

    private void SaveLabZonePreference()
    {
        if (SelectedLabZoneDepartment == null || string.IsNullOrWhiteSpace(LabZonePrefix)) { LabZoneMessage = "Select a department and enter a zone prefix."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var preference = SelectedLabZonePreference == null ? db.DepartmentLabZonePreferences.FirstOrDefault(x => x.DepartmentId == SelectedLabZoneDepartment.Id) : db.DepartmentLabZonePreferences.FirstOrDefault(x => x.Id == SelectedLabZonePreference.Id);
        if (preference == null)
        {
            db.DepartmentLabZonePreferences.Add(new DepartmentLabZonePreferenceEntity { DepartmentId = SelectedLabZoneDepartment.Id, ZonePrefix = LabZonePrefix.Trim() });
            LabZoneMessage = "Lab zone preference added.";
        }
        else { preference.DepartmentId = SelectedLabZoneDepartment.Id; preference.ZonePrefix = LabZonePrefix.Trim(); LabZoneMessage = "Lab zone preference updated."; }
        db.SaveChanges(); _selectedLabZonePreference = null; OnPropertyChanged(nameof(SelectedLabZonePreference)); LabZonePrefix = string.Empty; Refresh();
    }

    private void DeleteLabZonePreference()
    {
        if (SelectedLabZonePreference == null) { LabZoneMessage = "Select a lab zone preference to delete."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var preference = db.DepartmentLabZonePreferences.FirstOrDefault(x => x.Id == SelectedLabZonePreference.Id);
        if (preference == null) return;
        db.DepartmentLabZonePreferences.Remove(preference); db.SaveChanges(); LabZoneMessage = "Lab zone preference deleted."; _selectedLabZonePreference = null; OnPropertyChanged(nameof(SelectedLabZonePreference)); LabZonePrefix = string.Empty; Refresh();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null) { field = value; OnPropertyChanged(propertyName); }
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }


    private sealed class DelegateCommand(Action execute) : ICommand { public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter)
        {
            return true;
        }

        public void Execute(object? parameter)
        {
            execute();
        }
    }
}

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public sealed class DashboardViewModel : INotifyPropertyChanged
{
    private readonly string _databasePath;
    private string _search = "";
    private string _departmentFilter = "All departments";
    private string _semesterFilter = "All semesters";
    public ObservableCollection<SubjectDashboardRow> AllSubjects { get; } = [];
    public ObservableCollection<SubjectDashboardRow> Subjects { get; } = [];
    public ObservableCollection<string> Departments { get; } = ["All departments"];
    public ObservableCollection<string> Semesters { get; } = ["All semesters"];
    public ObservableCollection<FacultyDashboardRow> Faculty { get; } = [];
    public ObservableCollection<TeachingDashboardRow> TeachingAssignments { get; } = [];
    public ObservableCollection<SectionDashboardRow> Sections { get; } = [];
    public ObservableCollection<RoomDashboardRow> Spaces { get; } = [];
    public int DepartmentCount { get; private set; }
    public int SectionCount { get; private set; }
    public int FacultyCount { get; private set; }
    public int SubjectCount { get; private set; }
    public int RoomCount { get; private set; }
    public int LabCount { get; private set; }
    public string Search { get => _search; set { Set(ref _search, value ?? ""); ApplyFilters(); } }
    public string DepartmentFilter { get => _departmentFilter; set { Set(ref _departmentFilter, value ?? "All departments"); ApplyFilters(); } }
    public string SemesterFilter { get => _semesterFilter; set { Set(ref _semesterFilter, value ?? "All semesters"); ApplyFilters(); } }
    public event PropertyChangedEventHandler? PropertyChanged;

    public DashboardViewModel(string? databasePath = null)
    {
        _databasePath = databasePath ?? ProjectDatabase.DefaultDatabasePath;
        Refresh();
    }

    public void Refresh()
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var departments = db.Departments.AsNoTracking().OrderBy(x => x.Name).ToList();
        var subjects = db.Subjects.AsNoTracking().Where(x => x.IsActive).Include(x => x.Department).Include(x => x.Faculty).ThenInclude(x => x.Faculty).OrderBy(x => x.Code).ToList();
        var mappings = db.ProgramSemesterSubjects.AsNoTracking().Include(x => x.Branch).ThenInclude(x => x.Department).Include(x => x.Semester).ToList();
        var faculty = db.Faculty.AsNoTracking().Include(x => x.Department).Include(x => x.Subjects).ThenInclude(x => x.Subject).ToList();
        var sections = db.Sections.AsNoTracking().Include(x => x.Semester).ThenInclude(x => x.Branch).ThenInclude(x => x.Department).OrderBy(x => x.Name).ToList();
        var rooms = db.Rooms.AsNoTracking().Include(x => x.PreferredDepartment).OrderBy(x => x.Name).ToList();
        DepartmentCount = departments.Count; SectionCount = sections.Count; FacultyCount = faculty.Count;
        SubjectCount = subjects.Count; RoomCount = rooms.Count(x => x.SpaceType == PhysicalSpaceType.Classroom);
        LabCount = rooms.Count(x => x.SpaceType == PhysicalSpaceType.Lab);
        Departments.Clear(); Departments.Add("All departments");
        foreach (var d in departments) Departments.Add(d.Code);
        Semesters.Clear(); Semesters.Add("All semesters");
        foreach (var s in mappings.Select(x => x.Semester).DistinctBy(x => x.Id)
                     .OrderBy(x => x.Number).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                     .Select(x => x.Name).Distinct(StringComparer.OrdinalIgnoreCase)) Semesters.Add(s);
        AllSubjects.Clear();
        foreach (var s in subjects)
        {
            var curriculum = mappings.Where(m => m.SubjectId == s.Id).ToList();
            var departmentNames = curriculum.Select(m => m.Branch.Department?.Code ?? m.Branch.Department?.Name)
                .Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
            var semesterNames = curriculum.Select(m => m.Semester).DistinctBy(x => x.Id)
                .OrderBy(x => x.Number).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var facultyNames = s.Faculty.Select(f => f.Faculty.Name).Distinct().OrderBy(n => n);
            AllSubjects.Add(new SubjectDashboardRow(s,
                departmentNames.Count > 0 ? string.Join(", ", departmentNames) : "—",
                semesterNames.Count > 0 ? string.Join(", ", semesterNames) : "—",
                s.RequiredRoomType?.ToString() ?? (s.LabHoursPerWeek > 0 ? "Lab" : "Lecture"),
                string.Join(", ", facultyNames) is { Length: > 0 } names ? names : "—"));
        }
        Faculty.Clear();
        foreach (var f in faculty) Faculty.Add(new FacultyDashboardRow(f, f.CabinRoomId is Guid id ? rooms.FirstOrDefault(r => r.Id == id)?.Name ?? "—" : "—"));
        TeachingAssignments.Clear();
        var taught = db.CourseOfferings.AsNoTracking().Where(x => x.IsActive && x.Subject.IsActive).Select(x => new { x.FacultyId, x.SubjectId }).ToList();
        var subjectLinks = faculty.SelectMany(f => f.Subjects.Select(link => new { FacultyId = f.Id, link.SubjectId }));
        var taughtPairs = taught.Select(x => (x.FacultyId, x.SubjectId))
            .Concat(subjectLinks.Select(x => (x.FacultyId, x.SubjectId))).ToHashSet();
        foreach (var f in faculty)
            foreach (var subject in subjects.Where(s => taughtPairs.Contains((f.Id, s.Id))).DistinctBy(x => x.Id))
                TeachingAssignments.Add(new TeachingDashboardRow(f, f.Department?.Name ?? subject.Department?.Name ?? "—", subject.Code + " · " + subject.Name));
        Sections.Clear();
        foreach (var s in sections) Sections.Add(new SectionDashboardRow(s, s.Semester.Branch.Department?.Name ?? "—", s.Semester.Branch.Name, s.Semester.Name));
        Spaces.Clear();
        foreach (var room in rooms.Where(x => x.SpaceType != PhysicalSpaceType.Cabin)) Spaces.Add(new RoomDashboardRow(room, room.PreferredDepartment?.Name ?? "—"));
        ApplyFilters();
        foreach (var p in new[] { nameof(DepartmentCount), nameof(SectionCount), nameof(FacultyCount), nameof(SubjectCount), nameof(RoomCount), nameof(LabCount) }) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
    }

    private void ApplyFilters()
    {
        Subjects.Clear();
        foreach (var s in AllSubjects.Where(s => (DepartmentFilter == "All departments" || s.DepartmentValues.Contains(DepartmentFilter, StringComparer.OrdinalIgnoreCase)) && (SemesterFilter == "All semesters" || s.SemesterValues.Contains(SemesterFilter, StringComparer.OrdinalIgnoreCase)) && (string.IsNullOrWhiteSpace(Search) || $"{s.Code} {s.Name} {s.Department} {s.Semester} {s.Type} {s.Faculty} {s.Status}".Contains(Search, StringComparison.OrdinalIgnoreCase)))
                     .OrderBy(s => s.Code, StringComparer.OrdinalIgnoreCase)) Subjects.Add(s);
    }
    private void Set<T>(ref T field, T value, [CallerMemberName] string? property = null) { if (EqualityComparer<T>.Default.Equals(field, value)) return; field = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property)); }
}

public sealed record SubjectDashboardRow(SubjectEntity Entity, string Department, string Semester, string Type, string Faculty)
{
    public string Code => Entity.Code;
    public string Name => Entity.Name;
    public string Status => Entity.IsActive ? "Active" : "Inactive";
    public string[] DepartmentValues => Department == "—" ? [] : Department.Split(", ", StringSplitOptions.RemoveEmptyEntries);
    public string[] SemesterValues => Semester == "—" ? [] : Semester.Split(", ", StringSplitOptions.RemoveEmptyEntries);
}
public sealed record FacultyDashboardRow(FacultyEntity Entity, string Cabin) { public string Name => Entity.Name; public string ShortName => Entity.ShortName ?? "—"; }
public sealed record TeachingDashboardRow(FacultyEntity Entity, string Department, string Subject);
public sealed record SectionDashboardRow(SectionEntity Entity, string Department, string Program, string Semester) { public string Name => Entity.Name; public int Capacity => Entity.Capacity; public string Status => Entity.IsActive ? "Active" : "Inactive"; }
public sealed record RoomDashboardRow(RoomEntity Entity, string Department) { public string Name => Entity.Name; public string Type => Entity.SpaceType.ToString(); public int Capacity => Entity.Capacity; }

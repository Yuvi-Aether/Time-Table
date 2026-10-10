using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using TimetableGenerator.Core;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public sealed class RoomLabsViewModel : INotifyPropertyChanged
{
    private readonly string _databasePath;
    private string _roomSpaceNumber = string.Empty;
    private string _capacity = string.Empty;
    private string _message = "Enter a room, lab, or cabin to add it to the master.";
    private PhysicalSpaceType _selectedType = PhysicalSpaceType.Classroom;
    private DepartmentEntity? _selectedPreferredDepartment;
    private RoomEntity? _selectedRoom;

    public ObservableCollection<RoomEntity> Rooms { get; } = [];
    public ObservableCollection<DepartmentEntity> Departments { get; } = [];
    public event EventHandler? RoomCatalogChanged;
    public void SelectRoom(Guid id)
    {
        var room = Rooms.FirstOrDefault(x => x.Id == id);
        if (room != null) SelectedRoom = room;
    }
    public IReadOnlyList<PhysicalSpaceType> SpaceTypes { get; } = Enum.GetValues<PhysicalSpaceType>();
    public ICommand SaveCommand { get; }
    public ICommand ToggleActiveCommand { get; }
    public ICommand DeleteCommand { get; }

    public string RoomSpaceNumber { get => _roomSpaceNumber; set => Set(ref _roomSpaceNumber, value); }
    public string Capacity { get => _capacity; set => Set(ref _capacity, value); }
    public string Message { get => _message; private set => Set(ref _message, value); }
    public PhysicalSpaceType SelectedType
    {
        get => _selectedType;
        set
        {
            Set(ref _selectedType, value);
            if (value == PhysicalSpaceType.Cabin) SelectedPreferredDepartment = null;
            OnPropertyChanged(nameof(CanSelectPreferredDepartment));
        }
    }
    public bool CanSelectPreferredDepartment => SelectedType != PhysicalSpaceType.Cabin;
    public DepartmentEntity? SelectedPreferredDepartment { get => _selectedPreferredDepartment; set => Set(ref _selectedPreferredDepartment, value); }
    public RoomEntity? SelectedRoom
    {
        get => _selectedRoom;
        set
        {
            Set(ref _selectedRoom, value);
            if (value == null) return;
            RoomSpaceNumber = value.Name;
            Capacity = value.Capacity.ToString(CultureInfo.InvariantCulture);
            SelectedType = value.SpaceType;
            SelectedPreferredDepartment = value.PreferredDepartmentId is Guid departmentId
                ? Departments.FirstOrDefault(x => x.Id == departmentId)
                : null;
            Message = "Editing selected space.";
        }
    }

    public RoomLabsViewModel(string? databasePath = null)
    {
        _databasePath = databasePath ?? ProjectDatabase.DefaultDatabasePath;
        SaveCommand = new DelegateCommand(Save);
        ToggleActiveCommand = new DelegateCommand(ToggleActive);
        DeleteCommand = new DelegateCommand(Delete);
        ProjectDatabase.InitializeAsync(_databasePath).GetAwaiter().GetResult();
        Refresh();
    }

    private void Refresh()
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        Departments.Clear();
        foreach (var department in db.Departments.AsNoTracking().OrderBy(x => x.Name)) Departments.Add(department);
        Rooms.Clear();
        foreach (var room in db.Rooms.AsNoTracking().Include(x => x.PreferredDepartment).OrderBy(x => x.Name)) Rooms.Add(room);
    }

    private void Save()
    {
        try
        {
            SaveRoom();
        }
        catch (Exception ex) when (ex is DbUpdateException or SqliteException or InvalidOperationException)
        {
            Message = $"Could not save '{RoomSpaceNumber.Trim()}': {ex.GetBaseException().Message}";
        }
    }

    private void SaveRoom()
    {
        if (string.IsNullOrWhiteSpace(RoomSpaceNumber)) { Message = "Room/Space No. is required."; return; }
        if (!int.TryParse(Capacity, out var capacity) || capacity <= 0) { Message = "Capacity must be a whole number greater than 0."; return; }
        if (SelectedType == PhysicalSpaceType.Cabin) SelectedPreferredDepartment = null;

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var number = RoomSpaceNumber.Trim();
        if (db.Rooms.Any(x => x.Name == number && x.SpaceType == SelectedType && (SelectedRoom == null || x.Id != SelectedRoom.Id)))
        {
            Message = $"A {SelectedType.ToString().ToLowerInvariant()} numbered '{number}' already exists.";
            return;
        }

        // RoomEntity retains its existing required building relation. This fallback is
        // used only when the legacy database has no building records to associate.
        var building = db.Buildings.OrderBy(x => x.Name).FirstOrDefault();
        if (building == null)
        {
            building = new BuildingEntity { Name = "Unassigned", Code = "UNASSIGNED" };
            db.Buildings.Add(building);
        }

        var preferredDepartmentId = SelectedPreferredDepartment?.Id;
        if (preferredDepartmentId != null && !db.Departments.Any(x => x.Id == preferredDepartmentId))
        {
            Message = "Select a department from the existing Department records.";
            return;
        }
        if (SelectedRoom != null && SelectedType != PhysicalSpaceType.Cabin && db.Faculty.Any(x => x.CabinRoomId == SelectedRoom.Id))
        {
            Message = "This space is assigned as a faculty cabin and cannot be changed to a teaching space.";
            return;
        }
        if (SelectedRoom == null)
        {
            db.Rooms.Add(new RoomEntity { Name = number, Building = building, Capacity = capacity, SpaceType = SelectedType, PreferredDepartmentId = preferredDepartmentId, Type = LegacyRoomType(SelectedType), IsLab = SelectedType == PhysicalSpaceType.Lab, IsActive = true });
            Message = $"Added '{number}'.";
        }
        else
        {
            var room = db.Rooms.First(x => x.Id == SelectedRoom.Id);
            room.Name = number;
            room.Capacity = capacity;
            room.SpaceType = SelectedType;
            room.PreferredDepartmentId = preferredDepartmentId;
            room.Type = LegacyRoomType(SelectedType);
            room.IsLab = SelectedType == PhysicalSpaceType.Lab;
            Message = $"Updated '{number}'.";
        }
        db.SaveChanges();
        RoomCatalogChanged?.Invoke(this, EventArgs.Empty);
        ClearForm();
        Refresh();
    }

    private void ToggleActive()
    {
        if (SelectedRoom == null) { Message = "Select a room, lab, or cabin to toggle."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var room = db.Rooms.FirstOrDefault(x => x.Id == SelectedRoom.Id);
        if (room == null) return;
        room.IsActive = !room.IsActive;
        db.SaveChanges();
        RoomCatalogChanged?.Invoke(this, EventArgs.Empty);
        Message = room.IsActive ? "Activated." : "Deactivated.";
        ClearForm();
        Refresh();
    }

    private void Delete()
    {
        if (SelectedRoom == null) { Message = "Select a room, lab, or cabin to delete."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var room = db.Rooms.FirstOrDefault(x => x.Id == SelectedRoom.Id);
        if (room == null) return;
        if (db.TimetableEntries.Any(x => x.RoomId == room.Id)) { Message = "Cannot delete a space used by timetable entries."; return; }
        if (db.Faculty.Any(x => x.CabinRoomId == room.Id)) { Message = "Cannot delete a space assigned as a faculty cabin."; return; }
        db.Rooms.Remove(room);
        db.SaveChanges();
        RoomCatalogChanged?.Invoke(this, EventArgs.Empty);
        Message = "Deleted.";
        ClearForm();
        Refresh();
    }

    private void ClearForm()
    {
        _selectedRoom = null;
        OnPropertyChanged(nameof(SelectedRoom));
        RoomSpaceNumber = Capacity = string.Empty;
        SelectedType = PhysicalSpaceType.Classroom;
        SelectedPreferredDepartment = null;
    }

    private static RoomType LegacyRoomType(PhysicalSpaceType type)
    {
        return type == PhysicalSpaceType.Lab ? RoomType.ComputerLab : RoomType.Classroom;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        field = value;
        OnPropertyChanged(propertyName);
    }
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private sealed class DelegateCommand(Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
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

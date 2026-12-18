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
    private string _cabinCapacity = "1";
    private string _message = "Enter a room, lab, or cabin to add it to the master.";
    private PhysicalSpaceType _selectedType = PhysicalSpaceType.Classroom;
    private bool _allowCombinedLab;
    private bool _isLoadingSelectedRoom;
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
    public string CabinCapacity { get => _cabinCapacity; set => Set(ref _cabinCapacity, value); }
    public bool AllowCombinedLab
    {
        get => _allowCombinedLab;
        set
        {
            if (_allowCombinedLab == value) return;
            var previousValue = _allowCombinedLab;
            _allowCombinedLab = value;
            OnPropertyChanged();
            if (!_isLoadingSelectedRoom && SelectedRoom != null)
                SaveCombinedLabSetting(previousValue, value);
        }
    }
    public string Message { get => _message; private set => Set(ref _message, value); }
    public PhysicalSpaceType SelectedType
    {
        get => _selectedType;
        set
        {
            Set(ref _selectedType, value);
            if (value == PhysicalSpaceType.Cabin) SelectedPreferredDepartment = null;
            OnPropertyChanged(nameof(CanSelectPreferredDepartment));
            OnPropertyChanged(nameof(CanAllowCombinedLab));
            OnPropertyChanged(nameof(CanSetCabinCapacity));
        }
    }
    public bool CanSelectPreferredDepartment => SelectedType != PhysicalSpaceType.Cabin;
    public bool CanAllowCombinedLab => SelectedType == PhysicalSpaceType.Lab;
    public bool CanSetCabinCapacity => SelectedType == PhysicalSpaceType.Cabin;
    public DepartmentEntity? SelectedPreferredDepartment { get => _selectedPreferredDepartment; set => Set(ref _selectedPreferredDepartment, value); }
    public RoomEntity? SelectedRoom
    {
        get => _selectedRoom;
        set
        {
            Set(ref _selectedRoom, value);
            if (value == null) return;
            _isLoadingSelectedRoom = true;
            try
            {
                RoomSpaceNumber = value.Name;
                CabinCapacity = value.CabinCapacity.ToString(CultureInfo.InvariantCulture);
                SelectedType = value.SpaceType;
                AllowCombinedLab = value.AllowCombinedLab;
                SelectedPreferredDepartment = value.PreferredDepartmentId is Guid departmentId
                    ? Departments.FirstOrDefault(x => x.Id == departmentId)
                    : null;
                Message = "Editing selected space.";
            }
            finally
            {
                _isLoadingSelectedRoom = false;
            }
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

    public byte[] CreateRoomsAndMappingsWorkbook()
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        return MasterDataWorkbook.CreateRoomsAndMappingsWorkbook(db);
    }

    public void ImportRoomsAndMappings(Stream input)
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var result = MasterDataWorkbook.ImportRoomsAndMappings(db, input);
        ClearForm();
        Refresh();
        RoomCatalogChanged?.Invoke(this, EventArgs.Empty);
        Message = $"Imported {result.Spaces} spaces, {result.ClassroomMappings} classroom mappings and {result.LabZones} lab zones.";
    }

    public void ReportWorkbookResult(string message) => Message = message;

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
        var cabinCapacity = 1;
        if (SelectedType == PhysicalSpaceType.Cabin && (!int.TryParse(CabinCapacity, out cabinCapacity) || cabinCapacity <= 0))
        { Message = "Cabin capacity must be a whole number greater than 0."; return; }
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
            db.Rooms.Add(new RoomEntity { Name = number, Building = building, CabinCapacity = cabinCapacity, SpaceType = SelectedType, PreferredDepartmentId = preferredDepartmentId, Type = LegacyRoomType(SelectedType), IsLab = SelectedType == PhysicalSpaceType.Lab, AllowCombinedLab = SelectedType == PhysicalSpaceType.Lab && AllowCombinedLab, IsActive = true });
            Message = $"Added '{number}'.";
        }
        else
        {
            var room = db.Rooms.First(x => x.Id == SelectedRoom.Id);
            room.Name = number;
            room.CabinCapacity = cabinCapacity;
            room.SpaceType = SelectedType;
            room.PreferredDepartmentId = preferredDepartmentId;
            room.Type = LegacyRoomType(SelectedType);
            room.IsLab = SelectedType == PhysicalSpaceType.Lab;
            room.AllowCombinedLab = SelectedType == PhysicalSpaceType.Lab && AllowCombinedLab;
            Message = $"Updated '{number}'.";
        }
        db.SaveChanges();
        RoomCatalogChanged?.Invoke(this, EventArgs.Empty);
        ClearForm();
        Refresh();
    }

    private void SaveCombinedLabSetting(bool previousValue, bool newValue)
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var room = db.Rooms.FirstOrDefault(x => x.Id == SelectedRoom!.Id);
            if (room == null) throw new InvalidOperationException("This lab is no longer available.");
            if (room.SpaceType != PhysicalSpaceType.Lab)
                throw new InvalidOperationException("Combined lab is only available for lab rooms.");

            room.AllowCombinedLab = newValue;
            db.SaveChanges();
            SelectedRoom!.AllowCombinedLab = newValue;
            Message = newValue
                ? $"Combined lab enabled for '{room.Name}'."
                : $"Combined lab disabled for '{room.Name}'.";
            RoomCatalogChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception) when (exception is DbUpdateException or SqliteException or InvalidOperationException)
        {
            _allowCombinedLab = previousValue;
            if (SelectedRoom != null) SelectedRoom.AllowCombinedLab = previousValue;
            OnPropertyChanged(nameof(AllowCombinedLab));
            Message = $"Could not update combined lab setting: {exception.GetBaseException().Message}";
        }
    }

    public void SetCombinedLabAllowed(RoomEntity roomRow, bool isAllowed)
    {
        if (roomRow.SpaceType != PhysicalSpaceType.Lab)
        {
            Message = "Combined lab is only available for lab rooms.";
            return;
        }

        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var room = db.Rooms.FirstOrDefault(x => x.Id == roomRow.Id);
            if (room == null)
            {
                Message = "This lab is no longer available.";
                return;
            }
            room.AllowCombinedLab = isAllowed;
            db.SaveChanges();

            roomRow.AllowCombinedLab = isAllowed;
            if (SelectedRoom?.Id == room.Id)
            {
                SelectedRoom.AllowCombinedLab = isAllowed;
                _isLoadingSelectedRoom = true;
                try { AllowCombinedLab = isAllowed; }
                finally { _isLoadingSelectedRoom = false; }
            }
            Message = isAllowed
                ? $"Combined lab enabled for '{room.Name}'."
                : $"Combined lab disabled for '{room.Name}'.";
            RoomCatalogChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception)
        {
            Message = $"Could not update combined lab setting: {exception.GetBaseException().Message}";
        }
    }

    public void SetRoomActive(RoomEntity roomRow, bool isActive)
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var room = db.Rooms.FirstOrDefault(x => x.Id == roomRow.Id);
            if (room == null)
            {
                Message = "This space is no longer available.";
                return;
            }
            room.IsActive = isActive;
            db.SaveChanges();

            roomRow.IsActive = isActive;
            if (SelectedRoom?.Id == room.Id) SelectedRoom.IsActive = isActive;
            Message = isActive ? $"Activated '{room.Name}'." : $"Deactivated '{room.Name}'.";
            RoomCatalogChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception)
        {
            Message = $"Could not update space status: {exception.GetBaseException().Message}";
        }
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
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var room = db.Rooms.FirstOrDefault(x => x.Id == SelectedRoom.Id);
            if (room == null) return;
            if (db.TimetableEntries.Any(x => x.RoomId == room.Id)) { Message = "Cannot delete a space used by timetable entries."; return; }
            if (db.Faculty.Any(x => x.CabinRoomId == room.Id)) { Message = "Cannot delete a space assigned as a faculty cabin."; return; }
            if (db.SectionLectureRoomPreferences.Any(x => x.RoomId == room.Id)) { Message = "Cannot delete a space used by a lecture room preference."; return; }
            db.Rooms.Remove(room);
            db.SaveChanges();
        }
        catch (Exception exception) when (exception is DbUpdateException or SqliteException)
        {
            Message = $"Could not delete space: {exception.GetBaseException().Message}";
            return;
        }
        RoomCatalogChanged?.Invoke(this, EventArgs.Empty);
        Message = "Deleted.";
        ClearForm();
        Refresh();
    }

    private void ClearForm()
    {
        _selectedRoom = null;
        OnPropertyChanged(nameof(SelectedRoom));
        RoomSpaceNumber = string.Empty;
        CabinCapacity = "1";
        AllowCombinedLab = false;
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

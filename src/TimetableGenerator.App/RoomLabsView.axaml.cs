using Avalonia.Controls;

namespace TimetableGenerator.App;

public partial class RoomLabsView : UserControl
{
    public RoomLabsView()
    {
        InitializeComponent();
        DataContext = new RoomLabsViewModel();
    }

    private void OnCombinedLabClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: TimetableGenerator.Data.RoomEntity room } check
            || DataContext is not RoomLabsViewModel vm) return;
        vm.SetCombinedLabAllowed(room, !room.AllowCombinedLab);
        check.IsChecked = room.AllowCombinedLab;
    }

    private void OnRoomActiveClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: TimetableGenerator.Data.RoomEntity room } check
            || DataContext is not RoomLabsViewModel vm) return;
        vm.SetRoomActive(room, !room.IsActive);
        check.IsChecked = room.IsActive;
    }
}

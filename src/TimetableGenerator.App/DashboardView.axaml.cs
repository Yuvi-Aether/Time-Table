using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace TimetableGenerator.App;

public partial class DashboardView : UserControl
{
    public DashboardView() { InitializeComponent(); DataContext = new DashboardViewModel(); }
    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
    private DashboardViewModel Model => (DashboardViewModel)DataContext!;
    private void RefreshClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Model.Refresh();
    private void OpenFaculty(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => MainWindow.OpenRecord("Faculty", "FacultyGrid", (FacultyGrid.SelectedItem as FacultyDashboardRow)?.Entity);
    private void OpenSection(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => MainWindow.OpenRecord("Academic Structure", "SectionsGrid", (SectionsGrid.SelectedItem as SectionDashboardRow)?.Entity);
    private void OpenSpace(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => MainWindow.OpenRecord("Rooms / Labs", "RoomsLabsTabView", (SpacesGrid.SelectedItem as RoomDashboardRow)?.Entity);
}

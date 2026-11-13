using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace TimetableGenerator.App;

public partial class DashboardView : UserControl
{
    public DashboardView() { InitializeComponent(); DataContext = new DashboardViewModel(); }
    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
    private DashboardViewModel Model => (DashboardViewModel)DataContext!;
    private void RefreshClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Model.Refresh();
}

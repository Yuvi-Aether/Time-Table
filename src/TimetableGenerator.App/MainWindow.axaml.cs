using Avalonia.Controls;

namespace TimetableGenerator.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        var viewModel = new MainWindowViewModel();
        DataContext = viewModel;
        viewModel.SubjectSelectionsReset += (_, _) => ClearSubjectSelections();
        if (this.FindControl<RoomLabsView>("RoomsLabsTabView")?.DataContext is RoomLabsViewModel roomLabsViewModel)
            roomLabsViewModel.RoomCatalogChanged += (_, _) => viewModel.RefreshFacultyCabinData();
    }

    private void OnTabSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        // SelectionChanged bubbles from child ComboBoxes and DataGrids. Refreshing
        // the cabin ItemsSource during one of those child selection operations
        // invalidates Avalonia's in-flight selection model.
        if (sender is not TabControl tabs || !ReferenceEquals(e.Source, tabs)) return;

        if (tabs.SelectedItem is TabItem selectedTab
            && string.Equals(selectedTab.Header?.ToString(), "Faculty", StringComparison.Ordinal)
            && DataContext is MainWindowViewModel viewModel)
            viewModel.RefreshFacultyCabinData();
    }

    private void OnAvailableSubjectsSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is DataGrid grid && DataContext is MainWindowViewModel viewModel)
            viewModel.SetAvailableSubjectSelection(grid.SelectedItems.OfType<TimetableGenerator.Data.SubjectEntity>());
    }

    private void OnAssignedSubjectsSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is DataGrid grid && DataContext is MainWindowViewModel viewModel)
            viewModel.SetAssignedSubjectSelection(grid.SelectedItems.OfType<TimetableGenerator.Data.FacultySubjectEntity>());
    }

    private void ClearSubjectSelections()
    {
        if (this.FindControl<DataGrid>("AvailableFacultySubjectsGrid") is { } available) available.SelectedItems.Clear();
        if (this.FindControl<DataGrid>("AssignedFacultySubjectsGrid") is { } assigned) assigned.SelectedItems.Clear();
    }
}

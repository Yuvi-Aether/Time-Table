using Avalonia.Controls;
using Avalonia.Controls.Selection;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public partial class SubjectMasterView : UserControl
{
    private readonly SubjectMasterViewModel _viewModel;

    public SubjectMasterView()
    {
        InitializeComponent();
        _viewModel = new SubjectMasterViewModel();
        DataContext = _viewModel;
    }

    private void OnSubjectsSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is DataGrid grid)
            _viewModel.SetSelectedSubjects(grid.SelectedItems.OfType<SubjectEntity>());
    }

    private void OnSubjectActiveClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: SubjectEntity subject } check) return;
        _viewModel.SetSubjectActive(subject, check.IsChecked == true);
        check.IsChecked = subject.IsActive;
    }
}

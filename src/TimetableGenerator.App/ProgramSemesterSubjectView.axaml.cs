using Avalonia.Controls;
using Avalonia.Controls.Selection;
using Avalonia.Markup.Xaml;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public partial class ProgramSemesterSubjectView : UserControl
{
    private bool _resettingSelections;

    public ProgramSemesterSubjectView()
    {
        AvaloniaXamlLoader.Load(this);
        var viewModel = new ProgramSemesterSubjectViewModel();
        DataContext = viewModel;
        viewModel.SubjectSelectionsReset += (_, _) => ClearSubjectSelections();
    }

    private void OnAvailableSubjectsSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_resettingSelections && sender is DataGrid grid && DataContext is ProgramSemesterSubjectViewModel viewModel)
            viewModel.SetAvailableSubjectSelection(grid.SelectedItems.OfType<SubjectEntity>());
    }

    private void OnAssignedSubjectsSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_resettingSelections && sender is DataGrid grid && DataContext is ProgramSemesterSubjectViewModel viewModel)
            viewModel.SetAssignedSubjectSelection(grid.SelectedItems.OfType<ProgramSemesterSubjectEntity>());
    }

    private void ClearSubjectSelections()
    {
        _resettingSelections = true;
        try
        {
            if (this.FindControl<DataGrid>("AvailableSubjectsGrid") is { } available) available.SelectedItems.Clear();
            if (this.FindControl<DataGrid>("AssignedSubjectsGrid") is { } assigned) assigned.SelectedItems.Clear();
        }
        finally
        {
            _resettingSelections = false;
        }
    }
}

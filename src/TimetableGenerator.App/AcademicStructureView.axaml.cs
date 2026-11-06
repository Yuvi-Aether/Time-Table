using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;

namespace TimetableGenerator.App;

public partial class AcademicStructureView : UserControl
{
    public AcademicStructureView()
    {
        AvaloniaXamlLoader.Load(this);
        DataContext = new AcademicStructureViewModel();
    }

    private async void DeleteDivisionClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not AcademicStructureViewModel vm) return;
        await DeleteSelectedDivisionAsync(vm);
    }

    private async Task DeleteSelectedDivisionAsync(AcademicStructureViewModel vm)
    {
        var count = vm.SelectedStructureDivisions.Count > 0 ? vm.SelectedStructureDivisions.Count : vm.SelectedStructureDivision is null ? 0 : 1;
        if (count == 0) return;
        var description = count == 1 && vm.SelectedStructureDivision is not null
            ? $"Delete division '{vm.SelectedStructureDivision.Name}' and all its batches? This cannot be undone."
            : $"Delete {count} selected divisions and all their batches? This cannot be undone.";
        if (await ConfirmDelete(description))
            vm.DeleteSelectedAcademicDivision();
    }

    private async void DeleteBatchClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not AcademicStructureViewModel vm) return;
        await DeleteSelectedBatchAsync(vm);
    }

    private async Task DeleteSelectedBatchAsync(AcademicStructureViewModel vm)
    {
        var count = vm.SelectedStructureBatches.Count > 0 ? vm.SelectedStructureBatches.Count : vm.SelectedStructureBatch is null ? 0 : 1;
        if (count == 0) return;
        var description = count == 1 && vm.SelectedStructureBatch is not null
            ? $"Delete batch '{vm.SelectedStructureBatch.Name}'?"
            : $"Delete {count} selected batches?";
        if (await ConfirmDelete(description))
            vm.DeleteSelectedAcademicBatch();
    }

    private async void DeleteSemestersClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not AcademicStructureViewModel vm) return;
        await DeleteSelectedSemestersAsync(vm);
    }

    private async Task DeleteSelectedSemestersAsync(AcademicStructureViewModel vm)
    {
        var count = vm.SelectedSemesters.Count > 0 ? vm.SelectedSemesters.Count : vm.SelectedSemester is null ? 0 : 1;
        if (count == 0) return;
        var description = count == 1 && vm.SelectedSemester is not null
            ? $"Delete semester '{vm.SelectedSemester.Name}' and its divisions, batches, curriculum links, course assignments, saved timetable entries, and room preferences? This cannot be undone."
            : $"Delete {count} selected semesters and their divisions, batches, curriculum links, course assignments, saved timetable entries, and room preferences? This cannot be undone.";
        if (await ConfirmDelete(description)) vm.DeleteSelectedSemestersCommand.Execute(null);
    }

    public async Task<bool> TryDeleteFromShortcutAsync(string? gridName)
    {
        if (DataContext is not AcademicStructureViewModel vm) return false;
        switch (gridName)
        {
            case "AcademicYearsGrid": vm.DeleteAcademicYearCommand.Execute(null); return true;
            case "DepartmentsGrid": vm.DeleteDepartmentCommand.Execute(null); return true;
            case "BranchesGrid": vm.DeleteBranchCommand.Execute(null); return true;
            case "SemestersGrid": await DeleteSelectedSemestersAsync(vm); return true;
            case "DivisionsGrid": await DeleteSelectedDivisionAsync(vm); return true;
            case "BatchesGrid": await DeleteSelectedBatchAsync(vm); return true;
            default: return false;
        }
    }

    public bool TrySaveFromShortcut(string? focusedControlName)
    {
        if (DataContext is not AcademicStructureViewModel vm) return false;
        var command = focusedControlName switch
        {
            "AcademicYearNameInput" => vm.AddAcademicYearCommand,
            "DepartmentNameInput" or "DepartmentCodeInput" => vm.AddDepartmentCommand,
            "BranchNameInput" or "BranchCodeInput" => vm.AddBranchCommand,
            "SemesterNameInput" or "SemesterNumberInput" or "SemesterDepartmentInput" or "SemesterBranchInput" or "SemesterYearInput" or "SemesterStartDateInput" or "SemesterEndDateInput" => vm.AddSemesterCommand,
            "NewDivisionNameInput" => vm.AddAcademicDivisionCommand,
            "RenameDivisionInput" => vm.SaveAcademicDivisionNameCommand,
            "NewBatchNameInput" => vm.AddAcademicBatchCommand,
            "RenameBatchInput" => vm.SaveAcademicBatchNameCommand,
            _ => null
        };
        if (command is null) return false;
        command.Execute(null);
        return true;
    }

    private void SemestersSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is DataGrid grid && DataContext is AcademicStructureViewModel vm)
        {
            vm.SetSelectedSemesters(grid.SelectedItems.OfType<TimetableGenerator.Data.SemesterEntity>());
            vm.SelectSemesterForEditing(grid.SelectedItem as TimetableGenerator.Data.SemesterEntity);
        }
    }

    private void NewSemesterClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not AcademicStructureViewModel vm) return;
        if (this.FindControl<DataGrid>("SemestersGrid") is { } grid)
        {
            grid.SelectedItems.Clear();
            grid.SelectedItem = null;
        }
        vm.ClearSemesterEdit();
    }

    private void OnAcademicYearActiveClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: TimetableGenerator.Data.AcademicYearEntity year } check
            || DataContext is not AcademicStructureViewModel vm) return;
        vm.SetAcademicYearActive(year, check.IsChecked == true);
        check.IsChecked = year.IsActive;
    }

    private void OnSemesterActiveClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: TimetableGenerator.Data.SemesterEntity semester } check
            || DataContext is not AcademicStructureViewModel vm) return;
        vm.SetSemesterActive(semester, check.IsChecked == true);
        check.IsChecked = semester.IsActive;
    }

    private void DivisionsSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is DataGrid grid && DataContext is AcademicStructureViewModel vm)
            vm.SetSelectedStructureDivisions(grid.SelectedItems.OfType<TimetableGenerator.Data.SectionEntity>());
    }

    private void BatchesSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is DataGrid grid && DataContext is AcademicStructureViewModel vm)
            vm.SetSelectedStructureBatches(grid.SelectedItems.OfType<TimetableGenerator.Data.LabBatchEntity>());
    }

    private async Task<bool> ConfirmDelete(string message)
    {
        var cancelButton = new Button { Content = "Cancel" };
        var deleteButton = new Button { Content = "Delete" };
        var dialog = new Window
        {
            Title = "Confirm deletion",
            Width = 390,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(20),
                Spacing = 16,
                Children =
                {
                    new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                        Spacing = 8,
                        Children =
                        {
                            cancelButton,
                            deleteButton
                        }
                    }
                }
            }
        };
        cancelButton.Click += (_, _) => dialog.Close(false);
        deleteButton.Click += (_, _) => dialog.Close(true);
        var owner = TopLevel.GetTopLevel(this) as Window;
        if (owner is null) return false;
        return await dialog.ShowDialog<bool>(owner);
    }

}

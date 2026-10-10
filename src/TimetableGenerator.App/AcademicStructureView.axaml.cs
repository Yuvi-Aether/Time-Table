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
        if (DataContext is not AcademicStructureViewModel vm || vm.SelectedAcademicDivision is null) return;
        if (await ConfirmDelete($"Delete division '{vm.SelectedAcademicDivision.Name}'? Divisions with batches must be emptied first."))
            vm.DeleteSelectedAcademicDivision();
    }

    private async void DeleteBatchClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not AcademicStructureViewModel vm || vm.SelectedAcademicBatch is null) return;
        if (await ConfirmDelete($"Delete batch '{vm.SelectedAcademicBatch.Name}'?"))
            vm.DeleteSelectedAcademicBatch();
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

using Avalonia.Controls;
using Avalonia.Controls.Selection;
using Avalonia.Layout;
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

    private async void DownloadSubjectsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        await MasterDataWorkbookFiles.DownloadAsync(this, "Global-Subjects.xlsx", MasterDataWorkbook.CreateSubjectTemplate, message => _viewModel.Message = message);

    private async void UploadSubjectsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        await MasterDataWorkbookFiles.UploadAsync(this, _viewModel.ImportSubjects, message => _viewModel.Message = message);

    private async void OnSubjectActiveClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: SubjectEntity subject } check) return;
        var isActive = check.IsChecked == true;
        if (!isActive && subject.IsActive)
        {
            var curriculumSubjects = _viewModel.GetSubjectsUsedInCurriculum([subject]);
            if (curriculumSubjects.Count > 0 && !await ConfirmSubjectDeactivation(curriculumSubjects))
            {
                check.IsChecked = subject.IsActive;
                return;
            }
        }
        _viewModel.SetSubjectActive(subject, isActive);
        check.IsChecked = subject.IsActive;
    }

    private async void DeactivateSelectedClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var curriculumSubjects = _viewModel.GetSubjectsUsedInCurriculum(_viewModel.SelectedSubjects);
        if (curriculumSubjects.Count > 0 && !await ConfirmSubjectDeactivation(curriculumSubjects)) return;
        _viewModel.DeactivateSelectedCommand.Execute(null);
    }

    private async Task<bool> ConfirmSubjectDeactivation(IReadOnlyList<SubjectEntity> subjects)
    {
        var description = subjects.Count == 1
            ? $"{subjects[0].Name} is assigned in the curriculum. Deactivating it will hide it from active curriculum lists while keeping the assignment saved. Are you sure you want to continue?"
            : $"{subjects.Count} selected subjects are assigned in the curriculum ({string.Join(", ", subjects.Select(x => x.Code))}). Deactivating them will hide them from active curriculum lists while keeping the assignments saved. Are you sure you want to continue?";
        var cancelButton = new Button { Content = "Cancel" };
        var deactivateButton = new Button { Content = "Deactivate" };
        var dialog = new Window
        {
            Title = "Confirm subject deactivation",
            Width = 440,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(20),
                Spacing = 16,
                Children =
                {
                    new TextBlock { Text = description, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { cancelButton, deactivateButton }
                    }
                }
            }
        };
        cancelButton.Click += (_, _) => dialog.Close(false);
        deactivateButton.Click += (_, _) => dialog.Close(true);
        var owner = TopLevel.GetTopLevel(this) as Window;
        if (owner is null) return false;
        return await dialog.ShowDialog<bool>(owner);
    }
}

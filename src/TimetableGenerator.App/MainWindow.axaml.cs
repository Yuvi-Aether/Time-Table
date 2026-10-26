using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public partial class MainWindow : Window
{
    private static MainWindow? _current;
    public MainWindow()
    {
        InitializeComponent();
        _current = this;
        var viewModel = new MainWindowViewModel();
        DataContext = viewModel;
        viewModel.DownloadFacultyPreferenceTemplateRequested += async (_, _) => await DownloadFacultyPreferenceTemplateAsync(viewModel);
        viewModel.ImportFacultyPreferencesRequested += async (_, _) => await ImportFacultyPreferencesAsync(viewModel);
        viewModel.ExportMasterTimetableRequested += async (_, _) => await ExportMasterTimetableAsync(viewModel);
        if (this.FindControl<RoomLabsView>("RoomsLabsTabView")?.DataContext is RoomLabsViewModel roomLabsViewModel)
            roomLabsViewModel.RoomCatalogChanged += (_, _) => viewModel.RefreshFacultyCabinData();
    }

    private void OnTimeSlotCellPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: TimeSlotRow row, Tag: string day } && DataContext is MainWindowViewModel viewModel)
            viewModel.SelectTimeSlotCell(row, day);
    }

    private void OnTimetableSessionClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MasterTimetableSession session } && DataContext is MainWindowViewModel viewModel)
            _ = ShowFacultyAssignmentDialogAsync(viewModel, session);
    }

    private async Task ShowFacultyAssignmentDialogAsync(MainWindowViewModel viewModel, MasterTimetableSession session)
    {
        IReadOnlyList<FacultyAssignmentOption> faculty;
        try
        {
            faculty = viewModel.GetEligibleFaculty(session.EntryId);
        }
        catch (Exception exception)
        {
            viewModel.ReportFacultyAssignmentError(exception.GetBaseException().Message);
            return;
        }

        var dialog = new Window
        {
            Title = "Assign faculty",
            Width = 650,
            Height = 660,
            MinWidth = 500,
            MinHeight = 420,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var layout = new Grid
        {
            Margin = new Avalonia.Thickness(20),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto")
        };
        var title = new TextBlock
        {
            Text = "Faculty assignment",
            FontSize = 22,
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            Margin = new Avalonia.Thickness(0, 0, 0, 10)
        };
        layout.Children.Add(title);
        var context = new TextBlock
        {
            Text = $"Division: {session.Division}\nBranch: {session.Branch}\nSemester: {session.Semester}\nSubject: {session.SubjectCode}\nDay: {session.Day}\nTime: {session.StartTime:HH:mm}–{session.EndTime:HH:mm}\nRoom: {session.RoomName}\nAssigned faculty: {session.FacultyName ?? "Unassigned"}",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Margin = new Avalonia.Thickness(0, 0, 0, 10)
        };
        Grid.SetRow(context, 1);
        layout.Children.Add(context);
        var eligibleLabel = new TextBlock
        {
            Text = faculty.Count == 0 ? "No active faculty are mapped to this subject." : "Eligible faculty, ordered by subject preference:",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Opacity = 0.8,
            Margin = new Avalonia.Thickness(0, 0, 0, 8)
        };
        Grid.SetRow(eligibleLabel, 2);
        layout.Children.Add(eligibleLabel);

        var candidates = new ListBox
        {
            ItemsSource = faculty,
            MinHeight = 80,
            DisplayMemberBinding = new Avalonia.Data.Binding(nameof(FacultyAssignmentOption.Label))
        };
        Grid.SetRow(candidates, 3);
        layout.Children.Add(candidates);
        var message = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, Foreground = Avalonia.Media.Brushes.Firebrick };

        var buttons = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 10,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right
        };
        var assign = new Button { Content = "Save", Padding = new Avalonia.Thickness(14, 8), MinWidth = 100, IsEnabled = faculty.Count > 0 };
        assign.Click += (_, _) =>
        {
            if (candidates.SelectedItem is not FacultyAssignmentOption option) { message.Text = "Select an eligible faculty member."; return; }
            if (!viewModel.SaveFacultyAssignment(session.EntryId, option.FacultyId, out var error)) { message.Text = error; return; }
            dialog.Close();
        };
        var remove = new Button { Content = "Remove assignment", Padding = new Avalonia.Thickness(14, 8), IsEnabled = session.FacultyId != null };
        remove.Click += (_, _) =>
        {
            if (!viewModel.SaveFacultyAssignment(session.EntryId, null, out var error)) { message.Text = error; return; }
            dialog.Close();
        };
        var cancel = new Button { Content = "Close", Padding = new Avalonia.Thickness(14, 8) };
        cancel.Click += (_, _) => dialog.Close();
        buttons.Children.Add(assign);
        buttons.Children.Add(remove);
        buttons.Children.Add(cancel);
        var footer = new StackPanel { Spacing = 10, Margin = new Avalonia.Thickness(0, 12, 0, 0) };
        footer.Children.Add(message);
        footer.Children.Add(buttons);
        Grid.SetRow(footer, 4);
        layout.Children.Add(footer);
        dialog.Content = layout;
        await dialog.ShowDialog(this);
    }

    private async Task ExportMasterTimetableAsync(MainWindowViewModel viewModel)
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export master timetable",
                SuggestedFileName = "Master-Timetable.xlsx",
                DefaultExtension = "xlsx",
                FileTypeChoices = [new FilePickerFileType("Excel workbook") { Patterns = ["*.xlsx"] }]
            });
            if (file == null) return;
            await using var stream = await file.OpenWriteAsync();
            await stream.WriteAsync(viewModel.CreateMasterTimetableWorkbook());
        }
        catch (Exception exception)
        {
            viewModel.ReportMasterTimetableExportError($"Could not export the master timetable: {exception.GetBaseException().Message}");
        }
    }

    private void OnExportMasterTimetableClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel) viewModel.RequestMasterTimetableExport();
    }

    public static void OpenRecord(string tabHeader, string controlName, object? record)
    {
        var current = _current;
        if (record == null || current == null) return;
        var tab = current.FindControl<TabControl>("MainTabs");
        var target = tab?.Items.OfType<TabItem>().FirstOrDefault(x => string.Equals(x.Header?.ToString(), tabHeader, StringComparison.Ordinal));
        if (tab == null || target == null) return;
        tab.SelectedItem = target;
        Dispatcher.UIThread.Post(() =>
        {
            switch (record)
            {
                case TimetableGenerator.Data.FacultyEntity faculty when current.DataContext is MainWindowViewModel mainVm:
                    mainVm.SelectedFaculty = mainVm.FacultyDirectory.FirstOrDefault(x => x.Id == faculty.Id)?.Faculty; break;
                case TimetableGenerator.Data.SectionEntity section when target.Content is AcademicStructureView { DataContext: AcademicStructureViewModel structureVm }:
                    structureVm.SelectSection(section.Id); break;
                case TimetableGenerator.Data.RoomEntity room when target.Content is RoomLabsView { DataContext: RoomLabsViewModel roomVm }:
                    roomVm.SelectRoom(room.Id); break;
            }
        });
    }

    private async Task DownloadFacultyPreferenceTemplateAsync(MainWindowViewModel viewModel)
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save faculty preference template",
                SuggestedFileName = "Faculty-Subject-Preferences.xlsx",
                DefaultExtension = "xlsx",
                FileTypeChoices = [new FilePickerFileType("Excel workbook") { Patterns = ["*.xlsx"] }]
            });
            if (file == null) return;
            await using var stream = await file.OpenWriteAsync();
            var bytes = viewModel.CreateFacultyPreferenceTemplate();
            await stream.WriteAsync(bytes);
        }
        catch (Exception exception)
        {
            viewModel.ReportFacultyPreferenceError($"Could not save the template: {exception.GetBaseException().Message}");
        }
    }

    private async Task ImportFacultyPreferencesAsync(MainWindowViewModel viewModel)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select completed faculty preference workbook",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("Excel workbook") { Patterns = ["*.xlsx"] }]
            });
            if (files.Count == 0) return;
            await using var stream = await files[0].OpenReadAsync();
            var preview = viewModel.ValidateFacultyPreferenceImport(stream);
            await ShowFacultyPreferencePreviewAsync(viewModel, preview);
        }
        catch (Exception exception)
        {
            viewModel.ReportFacultyPreferenceError($"Could not open that workbook: {exception.GetBaseException().Message}");
        }
    }

    private async Task ShowFacultyPreferencePreviewAsync(MainWindowViewModel viewModel, FacultyPreferenceImportPreview preview)
    {
        var dialog = new Window
        {
            Title = "Review faculty preferences",
            Width = 760,
            Height = 560,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel()
        };
        dialog.Content = BuildPreferencePreview(viewModel, preview, dialog);
        await dialog.ShowDialog(this);
    }

    private static StackPanel BuildPreferencePreview(MainWindowViewModel viewModel, FacultyPreferenceImportPreview preview, Window owner)
    {
        var stack = new StackPanel { Margin = new Avalonia.Thickness(18), Spacing = 10 };
        stack.Children.Add(new TextBlock { Text = preview.CanImport ? $"Review {preview.Rows.Count} faculty row(s)" : "Workbook validation failed", FontSize = 20, FontWeight = Avalonia.Media.FontWeight.SemiBold });
        stack.Children.Add(new TextBlock { Text = "Existing preferences for these faculty members will be replaced. Blank ranks will be cleared; faculty not listed will remain unchanged.", TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        if (preview.Errors.Count > 0)
            stack.Children.Add(new TextBlock { Text = string.Join(Environment.NewLine, preview.Errors), Foreground = Avalonia.Media.Brushes.Firebrick, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        var grid = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, Height = 330, ItemsSource = preview.Rows };
        grid.Columns.Add(new DataGridTextColumn { Header = "Faculty ID", Binding = new Avalonia.Data.Binding(nameof(FacultyPreferenceImportRow.FacultyCode)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Faculty Name", Binding = new Avalonia.Data.Binding(nameof(FacultyPreferenceImportRow.FacultyName)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Pref 1", Binding = new Avalonia.Data.Binding(nameof(FacultyPreferenceImportRow.Preference1)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Pref 2", Binding = new Avalonia.Data.Binding(nameof(FacultyPreferenceImportRow.Preference2)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Pref 3", Binding = new Avalonia.Data.Binding(nameof(FacultyPreferenceImportRow.Preference3)) });
        stack.Children.Add(grid);
        var buttons = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 10, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right };
        var dialog = new Button { Content = preview.CanImport ? "Confirm import" : "Close", IsEnabled = preview.CanImport, Padding = new Avalonia.Thickness(14, 8) };
        dialog.Click += (_, _) =>
        {
            if (preview.CanImport) viewModel.ConfirmFacultyPreferenceImport(preview);
            owner.Close();
        };
        var cancel = new Button { Content = "Cancel", Padding = new Avalonia.Thickness(14, 8) };
        cancel.Click += (_, _) => owner.Close();
        buttons.Children.Add(dialog);
        if (preview.CanImport) buttons.Children.Add(cancel);
        stack.Children.Add(buttons);
        return stack;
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
        if (tabs.SelectedItem is TabItem dashboardTab
            && string.Equals(dashboardTab.Header?.ToString(), "Dashboard", StringComparison.Ordinal)
            && _current?.FindControl<DashboardView>("DashboardTabView")?.DataContext is DashboardViewModel dashboard)
            dashboard.Refresh();
        if (tabs.SelectedItem is TabItem assignmentsTab
            && string.Equals(assignmentsTab.Header?.ToString(), "Course Assignments", StringComparison.Ordinal)
            && _current?.FindControl<CourseAssignmentsView>("CourseAssignmentsTabView") is { } assignments)
            assignments.Refresh();
    }

    private void OnFacultyDirectoryWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Shift) || sender is not DataGrid grid)
            return;

        var horizontalViewer = grid.GetVisualDescendants()
            .OfType<ScrollViewer>()
            .FirstOrDefault(viewer => viewer.Extent.Width > viewer.Viewport.Width);
        if (horizontalViewer == null)
            return;

        horizontalViewer.Offset = new Avalonia.Vector(
            Math.Clamp(horizontalViewer.Offset.X - e.Delta.Y * 48, 0, horizontalViewer.ScrollBarMaximum.X),
            horizontalViewer.Offset.Y);
        e.Handled = true;
    }

}

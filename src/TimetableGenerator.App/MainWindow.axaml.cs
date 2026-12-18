using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System.ComponentModel;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public partial class MainWindow : Window
{
    private static MainWindow? _current;
    private readonly DispatcherTimer _timetableDetailsTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private StackPanel? _masterTimetableDetails;

    public MainWindow()
    {
        InitializeComponent();
        _current = this;
        _masterTimetableDetails = this.FindControl<StackPanel>("MasterTimetableDetails");
        _timetableDetailsTimer.Tick += OnTimetableDetailsTimerTick;
        var viewModel = new MainWindowViewModel();
        DataContext = viewModel;
        Closed += (_, _) => _timetableDetailsTimer.Stop();
        Opened += OnMainWindowOpened;
        KeyDown += OnMainWindowKeyDown;
        viewModel.PropertyChanged += OnMainViewModelPropertyChanged;
        viewModel.DownloadFacultyPreferenceTemplateRequested += async (_, _) => await DownloadFacultyPreferenceTemplateAsync(viewModel);
        viewModel.ImportFacultyPreferencesRequested += async (_, _) => await ImportFacultyPreferencesAsync(viewModel);
        viewModel.ExportFacultyReportRequested += async (_, _) => await ExportFacultyReportAsync(viewModel);
        viewModel.ExportMasterTimetableRequested += async (_, _) => await ExportMasterTimetableAsync(viewModel);
        viewModel.TimetableViewsExportRequested += async (_, _) => await ExportTimetableViewsAsync(viewModel);
        viewModel.FacultyTimetableExportRequested += async (_, _) => await ExportFacultyTimetableAsync(viewModel);
        viewModel.MasterTimetableChanged += (_, _) => Dispatcher.UIThread.Post(() => PopulateMasterTimetableGrid(viewModel));
        viewModel.IndividualTimetablesChanged += (_, _) => Dispatcher.UIThread.Post(() => PopulateIndividualTimetableGrids(viewModel));
        PopulateMasterTimetableGrid(viewModel);
        PopulateIndividualTimetableGrids(viewModel);
        if (this.FindControl<RoomLabsView>("RoomsLabsTabView")?.DataContext is RoomLabsViewModel roomLabsViewModel)
            roomLabsViewModel.RoomCatalogChanged += (_, _) =>
            {
                viewModel.RefreshFacultyCabinData();
                viewModel.RefreshMasterTimetable();
            };
    }

    private async void OnMainWindowOpened(object? sender, EventArgs e)
    {
        Opened -= OnMainWindowOpened;
        try
        {
            await EnsureInstituteNameAsync();
        }
        catch (Exception exception)
        {
            if (DataContext is MainWindowViewModel viewModel)
                viewModel.ReportFacultyTimetableExportError($"Could not save the institute name: {exception.GetBaseException().Message}");
        }

        ShowTimetableDetailsBriefly();
    }

    private void OnMainViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainWindowViewModel.Status) or nameof(MainWindowViewModel.Summary))
            Dispatcher.UIThread.Post(ShowTimetableDetailsBriefly);
    }

    private void OnTimetableDetailsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => ShowTimetableDetailsBriefly();

    private async void OnGitHubCreditClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        GitHubCreditError.IsVisible = !await OpenGitHubProfileAsync(Launcher);
    }

    public static async Task<bool> OpenGitHubProfileAsync(ILauncher launcher)
    {
        try
        {
            return await launcher.LaunchUriAsync(new Uri("https://github.com/Yuvi-Aether"));
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void ShowTimetableDetailsBriefly()
    {
        _masterTimetableDetails?.IsVisible = true;
        _timetableDetailsTimer.Stop();
        _timetableDetailsTimer.Start();
    }

    private void OnTimetableDetailsTimerTick(object? sender, EventArgs e)
    {
        _timetableDetailsTimer.Stop();
        if (_masterTimetableDetails is not null)
            _masterTimetableDetails.IsVisible = false;
    }

    private async Task<string?> EnsureInstituteNameAsync()
    {
        var instituteName = InstituteNameSettings.Load();
        if (!string.IsNullOrWhiteSpace(instituteName)) return instituteName;

        instituteName = await new InstituteNameSetupDialog().ShowDialog<string?>(this);
        if (string.IsNullOrWhiteSpace(instituteName)) return null;
        InstituteNameSettings.Save(instituteName);
        return instituteName.Trim();
    }

    private void OnTimeSlotCellPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: TimeSlotRow row, Tag: string day } && DataContext is MainWindowViewModel viewModel)
            viewModel.SelectTimeSlotCell(row, day);
    }

    private void OnTimetableSessionClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MasterTimetableSession session } && DataContext is MainWindowViewModel viewModel)
        {
            if (viewModel.IsTimetableEditMode)
                _ = ShowScheduleEditDialogAsync(viewModel, session);
            else
                _ = ShowFacultyAssignmentDialogAsync(viewModel, session);
        }
    }

    private async void OnMainWindowKeyDown(object? sender, KeyEventArgs e)
    {
        var controlPressed = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (e.Key == Key.Y && controlPressed && MainTabs.SelectedIndex == 1 && DataContext is MainWindowViewModel viewModel)
        {
            viewModel.ToggleTimetableEditMode();
            e.Handled = true;
            return;
        }

        if (controlPressed && e.Key is Key.PageUp or Key.PageDown)
        {
            var tabCount = MainTabs.Items.Count;
            if (tabCount > 0)
                MainTabs.SelectedIndex = (MainTabs.SelectedIndex + (e.Key == Key.PageDown ? 1 : -1) + tabCount) % tabCount;
            e.Handled = true;
            return;
        }

        if (controlPressed && e.Key == Key.S)
        {
            e.Handled = TryHandleSaveShortcut(e.Source);
            return;
        }

        if (e.Key == Key.Delete && FindFocusedDataGrid(e.Source) is { } grid && CanDeleteFromTab(grid))
        {
            e.Handled = true;
            await DeleteFromTabAsync(grid);
        }
    }

    private bool TryHandleSaveShortcut(object? source)
    {
        var header = (MainTabs.SelectedItem as TabItem)?.Header?.ToString();
        switch (header)
        {
            case "Structure":
                return GetSelectedTabControl<AcademicStructureView>()?.TrySaveFromShortcut(GetNearestNamedControlName(source)) == true;
            case "Subjects":
                return ExecuteViewCommand<SubjectMasterView, SubjectMasterViewModel>(view => view.SaveCommand);
            case "Curriculum":
                if (!IsWithinNamedControl(source, "AvailableSubjectsGrid")) return false;
                return ExecuteViewCommand<ProgramSemesterSubjectView, ProgramSemesterSubjectViewModel>(view => view.AddCommand);
            case "Assignments":
                return ExecuteViewCommand<CourseAssignmentsView, CourseAssignmentsViewModel>(view => view.SaveCommand);
            case "Rooms & Labs":
                return ExecuteViewCommand<RoomLabsView, RoomLabsViewModel>(view => view.SaveCommand);
            case "Room Map":
                if (IsWithinNamedControl(source, "LecturePreferenceForm"))
                    return ExecuteViewCommand<RoomAllocationPreferencesView, RoomAllocationPreferencesViewModel>(view => view.SaveLecturePreferenceCommand);
                if (IsWithinNamedControl(source, "LabZonePreferenceForm"))
                    return ExecuteViewCommand<RoomAllocationPreferencesView, RoomAllocationPreferencesViewModel>(view => view.SaveLabZonePreferenceCommand);
                return false;
            case "Faculty":
                if (DataContext is MainWindowViewModel facultyViewModel)
                {
                    facultyViewModel.SaveFacultyCommand.Execute(null);
                    return true;
                }
                return false;
            case "Time Slots":
                if (DataContext is not MainWindowViewModel timeSlotViewModel || !timeSlotViewModel.CanEditTimeSlots) return false;
                if (IsWithinNamedControl(source, "SlotFacultyAssignmentForm") || IsWithinNamedControl(source, "SaveSlotFacultyAssignmentButton"))
                    timeSlotViewModel.SaveSlotFacultyAssignmentCommand.Execute(null);
                else if (IsWithinNamedControl(source, "TimeSlotsGrid") || IsWithinNamedControl(source, "SaveTimeSlotsButton"))
                    timeSlotViewModel.SaveTimeSlotsCommand.Execute(null);
                else if (IsWithinNamedControl(source, "SlotRuleForm") || IsWithinNamedControl(source, "SaveSlotRuleButton"))
                    timeSlotViewModel.SaveSlotRuleCommand.Execute(null);
                else
                    return false;
                return true;
            default:
                return false;
        }
    }

    private bool CanDeleteFromTab(DataGrid grid)
    {
        var header = (MainTabs.SelectedItem as TabItem)?.Header?.ToString();
        return header switch
        {
            "Structure" => GetSelectedTabControl<AcademicStructureView>() is not null,
            "Subjects" => grid.Name == "SubjectsGrid",
            "Curriculum" => grid.Name == "AssignedSubjectsGrid",
            "Faculty" => grid.Name == "FacultyDirectoryGrid",
            "Rooms & Labs" => grid.Name == "RoomsGrid",
            "Room Map" => grid.Name is "LecturePreferencesGrid" or "LabZonePreferencesGrid",
            "Time Slots" => DataContext is MainWindowViewModel vm && vm.CanEditTimeSlots &&
                (grid.Name is "TimeSlotsGrid" or "SavedSlotRulesGrid"),
            _ => false
        };
    }

    private async Task DeleteFromTabAsync(DataGrid grid)
    {
        var header = (MainTabs.SelectedItem as TabItem)?.Header?.ToString();
        switch (header)
        {
            case "Structure":
                if (GetSelectedTabControl<AcademicStructureView>() is { } structureView)
                    await structureView.TryDeleteFromShortcutAsync(grid.Name);
                break;
            case "Subjects":
                ExecuteViewCommand<SubjectMasterView, SubjectMasterViewModel>(view => view.DeleteCommand);
                break;
            case "Curriculum":
                ExecuteViewCommand<ProgramSemesterSubjectView, ProgramSemesterSubjectViewModel>(view => view.RemoveCommand);
                break;
            case "Faculty":
                if (DataContext is MainWindowViewModel facultyViewModel)
                    facultyViewModel.DeleteFacultyCommand.Execute(null);
                break;
            case "Rooms & Labs":
                ExecuteViewCommand<RoomLabsView, RoomLabsViewModel>(view => view.DeleteCommand);
                break;
            case "Room Map":
                if (grid.Name == "LecturePreferencesGrid")
                    ExecuteViewCommand<RoomAllocationPreferencesView, RoomAllocationPreferencesViewModel>(view => view.DeleteLecturePreferenceCommand);
                else if (grid.Name == "LabZonePreferencesGrid")
                    ExecuteViewCommand<RoomAllocationPreferencesView, RoomAllocationPreferencesViewModel>(view => view.DeleteLabZonePreferenceCommand);
                break;
            case "Time Slots":
                if (DataContext is MainWindowViewModel timeSlotViewModel)
                {
                    var command = grid.Name == "TimeSlotsGrid"
                        ? timeSlotViewModel.RemoveTimeSlotCommand
                        : timeSlotViewModel.DeleteSlotRuleCommand;
                    command.Execute(null);
                }
                break;
        }
    }

    private bool ExecuteViewCommand<TView, TViewModel>(Func<TViewModel, System.Windows.Input.ICommand> commandSelector)
        where TView : Control
        where TViewModel : class
    {
        if (GetSelectedTabControl<TView>()?.DataContext is not TViewModel viewModel) return false;
        commandSelector(viewModel).Execute(null);
        return true;
    }

    private T? GetSelectedTabControl<T>() where T : Control
    {
        if (MainTabs.SelectedItem is not TabItem { Content: Control content }) return null;
        return content as T ?? content.GetVisualDescendants().OfType<T>().FirstOrDefault();
    }

    private static DataGrid? FindFocusedDataGrid(object? source)
    {
        if (source is not Visual visual) return null;
        return visual as DataGrid ?? visual.GetVisualAncestors().OfType<DataGrid>().FirstOrDefault();
    }

    private static bool IsWithinNamedControl(object? source, string name)
    {
        if (source is not Visual visual) return false;
        return (visual is Control control && control.Name == name) ||
            visual.GetVisualAncestors().OfType<Control>().Any(control => control.Name == name);
    }

    private static string? GetNearestNamedControlName(object? source)
    {
        if (source is not Visual visual) return null;
        return (visual is Control control && !string.IsNullOrWhiteSpace(control.Name) ? control.Name : null) ??
            visual.GetVisualAncestors().OfType<Control>().Select(control => control.Name)
                .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name));
    }

    private void OnToggleTimetableEditMode(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel) viewModel.ToggleTimetableEditMode();
    }

    private void OnRefreshMasterTimetableClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.RefreshTimetableAcademicYears();
            viewModel.RefreshSelectedTimetables();
        }
    }

    private void OnTimetableViewTopClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Button { Tag: string viewerName } &&
            this.FindControl<ScrollViewer>(viewerName) is { } scrollViewer)
            scrollViewer.Offset = new Avalonia.Vector(scrollViewer.Offset.X, 0);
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

    private async Task ShowScheduleEditDialogAsync(MainWindowViewModel viewModel, MasterTimetableSession session)
    {
        ScheduleEditOptions options;
        try
        {
            options = viewModel.GetScheduleEditOptions(session.EntryId);
        }
        catch (Exception exception)
        {
            viewModel.ReportScheduleEditError(exception.GetBaseException().Message);
            return;
        }

        var dialog = new Window
        {
            Title = "Edit subject schedule",
            Width = 1020,
            Height = 760,
            MinWidth = 760,
            MinHeight = 560,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var layout = new Grid
        {
            Margin = new Avalonia.Thickness(20),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto"),
            RowSpacing = 8
        };
        layout.Children.Add(new TextBlock
        {
            Text = "Edit subject schedule",
            FontSize = 22,
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            Margin = new Avalonia.Thickness(0, 0, 0, 10)
        });
        var context = new TextBlock
        {
            Text = $"Division: {session.Division}\nSubject: {session.SubjectCode} — {session.SubjectName}\nCurrent time: {MasterTimetableLayout.FormatTimeRange(session.StartTime, session.EndTime)}\nCurrent room: {session.RoomName}",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Margin = new Avalonia.Thickness(0, 0, 0, 12)
        };
        Grid.SetRow(context, 1);
        layout.Children.Add(context);

        var legend = new TextBlock
        {
            Text = "Choose a destination cell. Blue marks the current or selected time; yellow shows another scheduled session; red marks a same-class overlap.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Opacity = 0.85
        };
        Grid.SetRow(legend, 2);
        layout.Children.Add(legend);

        var selectedTime = options.TimeOptions.FirstOrDefault(x => x.PeriodId == options.CurrentPeriodId);
        var gridHost = new ContentControl();
        var gridScroll = new ScrollViewer
        {
            Content = gridHost,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };
        Grid.SetRow(gridScroll, 3);
        layout.Children.Add(gridScroll);

        var roomRow = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };
        roomRow.Children.Add(new TextBlock
        {
            Text = "Room",
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        });
        var roomOptions = new ComboBox
        {
            ItemsSource = options.RoomOptions,
            SelectedItem = options.RoomOptions.FirstOrDefault(x => x.RoomId == options.CurrentRoomId),
            DisplayMemberBinding = new Avalonia.Data.Binding(nameof(ScheduleRoomOption.Label)),
            MinHeight = 38,
            Width = 320
        };
        roomRow.Children.Add(roomOptions);

        var selectedDestination = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var initialMessage = options.TimeOptions.Count == 0
            ? "No consecutive teaching periods are available for this session."
            : options.RoomOptions.Count == 0
                ? "No active room matches this session’s type."
                : string.Empty;
        var message = new TextBlock
        {
            Text = initialMessage,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Foreground = Avalonia.Media.Brushes.Firebrick
        };
        var buttons = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 10,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right
        };
        var save = new Button
        {
            Content = "Save schedule",
            Padding = new Avalonia.Thickness(14, 8),
            IsEnabled = options.TimeOptions.Count > 0 && options.RoomOptions.Count > 0
        };
        save.Click += (_, _) =>
        {
            if (selectedTime is null || roomOptions.SelectedItem is not ScheduleRoomOption selectedRoom)
            {
                message.Text = "Choose a destination time and room.";
                return;
            }
            if (!viewModel.SaveTimetableSchedule(session.EntryId, selectedTime.PeriodId, selectedRoom.RoomId, out var error))
            {
                message.Text = error;
                return;
            }
            dialog.Close();
        };
        var cancel = new Button { Content = "Cancel", Padding = new Avalonia.Thickness(14, 8) };
        cancel.Click += (_, _) => dialog.Close();
        buttons.Children.Add(save);
        buttons.Children.Add(cancel);

        var footer = new StackPanel { Spacing = 8, Margin = new Avalonia.Thickness(0, 4, 0, 0) };
        footer.Children.Add(roomRow);
        footer.Children.Add(selectedDestination);
        footer.Children.Add(message);
        footer.Children.Add(buttons);
        Grid.SetRow(footer, 4);
        layout.Children.Add(footer);

        void UpdateSelectedDestination(ScheduleTimeOption choice)
        {
            if (choice.ConflictingSubjects.Count > 0)
            {
                selectedDestination.Text = $"Selected: {choice.Label}\nSame-class overlap with: {string.Join("; ", choice.ConflictingSubjects)}";
                selectedDestination.Foreground = ParseBrush("#B42318");
            }
            else if (choice.OccupiedSubjects.Count > 0)
            {
                selectedDestination.Text = $"Selected: {choice.Label}\nOther session(s) already scheduled: {string.Join("; ", choice.OccupiedSubjects)}";
                selectedDestination.Foreground = ParseBrush("#9A6700");
            }
            else
            {
                selectedDestination.Text = $"Selected destination: {choice.Label}";
                selectedDestination.Foreground = ParseBrush("#334155");
            }
        }

        void RefreshSchedulePicker()
        {
            gridHost.Content = CreateSchedulePickerGrid(options, selectedTime, choice =>
            {
                selectedTime = choice;
                UpdateSelectedDestination(choice);
                RefreshSchedulePicker();
            });
        }

        if (selectedTime is not null) UpdateSelectedDestination(selectedTime);
        RefreshSchedulePicker();
        dialog.Content = layout;
        await dialog.ShowDialog(this);
    }

    private static Grid CreateSchedulePickerGrid(ScheduleEditOptions options, ScheduleTimeOption? selectedTime,
        Action<ScheduleTimeOption> onSelect)
    {
        var grid = new Grid { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(155) });
        foreach (var _ in options.Days)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(175) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 42 });
        foreach (var _ in options.GridRows)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 84 });

        var timeHeader = CreateTimetableHeader("TIME");
        Grid.SetRow(timeHeader, 0);
        Grid.SetColumn(timeHeader, 0);
        grid.Children.Add(timeHeader);
        for (var dayIndex = 0; dayIndex < options.Days.Count; dayIndex++)
        {
            var dayHeader = CreateTimetableHeader(options.Days[dayIndex]);
            Grid.SetRow(dayHeader, 0);
            Grid.SetColumn(dayHeader, dayIndex + 1);
            grid.Children.Add(dayHeader);
        }

        for (var rowIndex = 0; rowIndex < options.GridRows.Count; rowIndex++)
        {
            var row = options.GridRows[rowIndex];
            var timeCell = CreateTimetableBodyBorder(row.TimeLabel, ParseBrush("#EAF0F8"), ParseBrush("#CBD5E1"));
            Grid.SetRow(timeCell, rowIndex + 1);
            Grid.SetColumn(timeCell, 0);
            grid.Children.Add(timeCell);

            for (var dayIndex = 0; dayIndex < row.Cells.Count; dayIndex++)
            {
                var cell = row.Cells[dayIndex];
                Control cellControl;
                if (cell.PeriodId is null)
                {
                    cellControl = CreateTimetableBodyBorder("", ParseBrush("#F3F4F6"), ParseBrush("#CBD5E1"));
                }
                else if (cell.IsBreak)
                {
                    cellControl = CreateTimetableBodyBorder("Break", ParseBrush("#E5E7EB"), ParseBrush("#CBD5E1"));
                }
                else
                {
                    var option = cell.Option;
                    var selectedSpan = selectedTime is not null &&
                        string.Equals(selectedTime.Day, cell.Day, StringComparison.OrdinalIgnoreCase) &&
                        cell.PeriodNumber >= selectedTime.StartPeriodNumber &&
                        cell.PeriodNumber < selectedTime.StartPeriodNumber + selectedTime.Duration;
                    var containsCurrent = cell.Occupants.Any(x => x.IsCurrent);
                    var hasOverlap = option?.ConflictingSubjects.Count > 0;
                    var hasOtherOccupants = cell.Occupants.Any(x => !x.IsCurrent);
                    var background = hasOverlap
                        ? ParseBrush("#FEE2E2")
                        : selectedSpan || containsCurrent
                            ? ParseBrush("#DBEAFE")
                            : hasOtherOccupants
                                ? ParseBrush("#FEF3C7")
                                : ParseBrush("#F8FAFC");
                    var border = hasOverlap
                        ? ParseBrush("#B42318")
                        : selectedSpan
                            ? ParseBrush("#2563EB")
                            : hasOtherOccupants
                                ? ParseBrush("#D97706")
                                : ParseBrush("#CBD5E1");
                    var content = new StackPanel { Spacing = 3 };
                    content.Children.Add(new TextBlock
                    {
                        Text = cell.TimeRange,
                        FontSize = 10,
                        FontWeight = Avalonia.Media.FontWeight.SemiBold,
                        Foreground = ParseBrush("#475569"),
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap
                    });
                    foreach (var occupant in cell.Occupants.Take(2))
                        content.Children.Add(new TextBlock
                        {
                            Text = occupant.Label,
                            FontSize = 11,
                            FontWeight = occupant.IsCurrent ? Avalonia.Media.FontWeight.SemiBold : Avalonia.Media.FontWeight.Normal,
                            Foreground = ParseBrush(occupant.IsCurrent ? "#1D4ED8" : "#334155"),
                            TextWrapping = Avalonia.Media.TextWrapping.Wrap
                        });
                    if (cell.Occupants.Count > 2)
                        content.Children.Add(new TextBlock
                        {
                            Text = $"+ {cell.Occupants.Count - 2} more session(s)",
                            FontSize = 10,
                            Foreground = ParseBrush("#475569")
                        });
                    content.Children.Add(new TextBlock
                    {
                        Text = option is null
                            ? cell.Occupants.Count == 0 ? "Not a valid start for this session" : string.Empty
                            : selectedTime?.PeriodId == option.PeriodId ? "Selected start" : "Click to move here",
                        FontSize = 10,
                        Foreground = hasOverlap ? ParseBrush("#B42318") : ParseBrush("#475569"),
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap
                    });

                    if (option is null)
                    {
                        cellControl = new Border
                        {
                            MinHeight = 84,
                            CornerRadius = new Avalonia.CornerRadius(8),
                            Background = background,
                            BorderBrush = border,
                            BorderThickness = new Avalonia.Thickness(1),
                            Padding = new Avalonia.Thickness(6),
                            Child = content
                        };
                    }
                    else
                    {
                        var button = new Button
                        {
                            MinHeight = 84,
                            CornerRadius = new Avalonia.CornerRadius(8),
                            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                            VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
                            Background = background,
                            Foreground = ParseBrush("#1F2937"),
                            BorderBrush = border,
                            BorderThickness = new Avalonia.Thickness(selectedSpan ? 2 : 1),
                            Padding = new Avalonia.Thickness(6),
                            Content = content
                        };
                        button.Click += (_, _) => onSelect(option);
                        cellControl = button;
                    }
                }

                Grid.SetRow(cellControl, rowIndex + 1);
                Grid.SetColumn(cellControl, dayIndex + 1);
                grid.Children.Add(cellControl);
            }
        }
        return grid;
    }

    private void PopulateMasterTimetableGrid(MainWindowViewModel viewModel)
    {
        PopulateTimetableGrid(MasterTimetableGridHost, viewModel.MasterTimetableRows.ToList(), viewModel.DivisionHeaders.ToList(), 145, viewModel.IsTimetableEditMode, true, 12);
    }

    private void PopulateIndividualTimetableGrids(MainWindowViewModel viewModel)
    {
        PopulateWeeklyTimetableGrid(ClassTimetableGridHost, viewModel.ClassTimetableRows.ToList());
        PopulateWeeklyTimetableGrid(LabTimetableGridHost, viewModel.LabTimetableRows.ToList());
        PopulateWeeklyTimetableGrid(FacultyTimetableGridHost, viewModel.FacultyTimetableRows.ToList());
    }

    private void PopulateWeeklyTimetableGrid(ContentControl host, List<MasterTimetableLine> sourceRows)
    {
        var days = sourceRows.Select(row => row.Day).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var rowsByDay = days.Select(day => sourceRows
                .Where(row => string.Equals(row.Day, day, StringComparison.OrdinalIgnoreCase))
                .ToList())
            .ToList();
        var periodCount = rowsByDay.Count == 0 ? 0 : rowsByDay.Max(rows => rows.Count);
        var rows = new List<MasterTimetableLine>(periodCount);
        for (var periodIndex = 0; periodIndex < periodCount; periodIndex++)
        {
            var representative = rowsByDay.First(dayRows => periodIndex < dayRows.Count)[periodIndex];
            var cells = rowsByDay.Select((dayRows, dayIndex) => periodIndex < dayRows.Count
                ? dayRows[periodIndex].Cells[0]
                : new MasterTimetableCell(days[dayIndex], []))
                .ToList();
            rows.Add(new MasterTimetableLine("Week", representative.TimeSlot, cells));
        }

        var grid = new Grid { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(145) });
        foreach (var _ in days)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 42 });
        foreach (var _ in rows)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 72 });

        var timeHeader = CreateTimetableHeader("TIME");
        Grid.SetRow(timeHeader, 0);
        Grid.SetColumn(timeHeader, 0);
        grid.Children.Add(timeHeader);
        for (var dayIndex = 0; dayIndex < days.Count; dayIndex++)
        {
            var dayHeader = CreateTimetableHeader(days[dayIndex]);
            Grid.SetRow(dayHeader, 0);
            Grid.SetColumn(dayHeader, dayIndex + 1);
            grid.Children.Add(dayHeader);
        }

        var cellRowSpans = MasterTimetableLayout.CreateVerticalRowSpans(rows);
        var timeRowSpans = MasterTimetableLayout.CreateTimeRowSpans(rows, cellRowSpans);
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var timeSpan = timeRowSpans[rowIndex];
            if (timeSpan != 0)
            {
                var timeBorder = CreateTimetableBodyBorder(
                    timeSpan > 1
                        ? MasterTimetableLayout.CombineTimeSlots(rows[rowIndex].TimeSlot, rows[rowIndex + timeSpan - 1].TimeSlot)
                        : rows[rowIndex].TimeSlot,
                    ParseBrush("#EAF0F8"), ParseBrush("#CBD5E1"));
                Grid.SetRow(timeBorder, rowIndex + 1);
                Grid.SetColumn(timeBorder, 0);
                if (timeSpan > 1) Grid.SetRowSpan(timeBorder, timeSpan);
                grid.Children.Add(timeBorder);
            }

            for (var dayIndex = 0; dayIndex < rows[rowIndex].Cells.Count; dayIndex++)
            {
                var span = cellRowSpans[rowIndex, dayIndex];
                if (span == 0) continue;
                var cell = rows[rowIndex].Cells[dayIndex];
                var sessionsPanel = new StackPanel { Spacing = 0 };
                foreach (var session in cell.Sessions)
                    sessionsPanel.Children.Add(CreateMasterSessionButton(session, false, false));

                var cellBorder = new Border
                {
                    MinHeight = 72,
                    CornerRadius = new Avalonia.CornerRadius(8),
                    Background = cell.Background,
                    BorderBrush = cell.BorderBrush,
                    BorderThickness = new Avalonia.Thickness(1),
                    Padding = new Avalonia.Thickness(4),
                    Child = sessionsPanel
                };
                Grid.SetRow(cellBorder, rowIndex + 1);
                Grid.SetColumn(cellBorder, dayIndex + 1);
                if (span > 1) Grid.SetRowSpan(cellBorder, span);
                grid.Children.Add(cellBorder);
            }
        }

        host.Content = grid;
    }

    private static Border CreateTimetableHeader(string text) => new()
    {
        MinHeight = 42,
        CornerRadius = new Avalonia.CornerRadius(8),
        Background = ParseBrush("#4472C4"),
        BorderBrush = ParseBrush("#CBD5E1"),
        BorderThickness = new Avalonia.Thickness(1),
        Padding = new Avalonia.Thickness(8),
        Child = new TextBlock
        {
            Text = text,
            Foreground = Avalonia.Media.Brushes.White,
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center
        }
    };

    private static Border CreateTimetableBodyBorder(string text, Avalonia.Media.IBrush background, Avalonia.Media.IBrush borderBrush) => new()
    {
        MinHeight = 72,
        CornerRadius = new Avalonia.CornerRadius(8),
        Background = background,
        BorderBrush = borderBrush,
        BorderThickness = new Avalonia.Thickness(1),
        Padding = new Avalonia.Thickness(8),
        Child = new TextBlock
        {
            Text = text,
            Foreground = ParseBrush("#334155"),
            FontSize = 12,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        }
    };

    private void PopulateTimetableGrid(ContentControl host, List<MasterTimetableLine> rows, List<string> divisionHeaders, double dataColumnWidth, bool isEditMode, bool allowInteraction, double dayGap)
    {
        var grid = new Grid { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        for (var column = 0; column < divisionHeaders.Count; column++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(dataColumnWidth) });
        // Share column boundaries so rounded header and body corners meet consistently.
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 42 });
        var headers = divisionHeaders.Prepend("TIME").Prepend("DAY").ToArray();
        for (var column = 0; column < headers.Length; column++)
        {
            var header = CreateTimetableHeader(headers[column]);
            Grid.SetColumn(header, column);
            grid.Children.Add(header);
        }
        var gridRowByDataRow = new int[rows.Count];
        for (var row = 0; row < rows.Count; row++)
        {
            gridRowByDataRow[row] = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 72 });
            if (row < rows.Count - 1 && dayGap > 0 &&
                !string.Equals(rows[row].Day, rows[row + 1].Day, StringComparison.OrdinalIgnoreCase))
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(dayGap) });
        }

        var rowSpans = MasterTimetableLayout.CreateVerticalRowSpans(rows);
        var timeRowSpans = MasterTimetableLayout.CreateTimeRowSpans(rows, rowSpans);
        var rowIndex = 0;
        while (rowIndex < rows.Count)
        {
            var endIndex = rowIndex + 1;
            while (endIndex < rows.Count && string.Equals(rows[rowIndex].Day, rows[endIndex].Day, StringComparison.OrdinalIgnoreCase))
                endIndex++;
            var dayBorder = new Border
            {
                MinHeight = 72,
                CornerRadius = new Avalonia.CornerRadius(8),
                Background = ParseBrush("#EAF0F8"),
                BorderBrush = ParseBrush("#CBD5E1"),
                BorderThickness = new Avalonia.Thickness(1),
                Padding = new Avalonia.Thickness(8),
                Child = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(rows[rowIndex].DayLabel) ? rows[rowIndex].Day : rows[rowIndex].DayLabel,
                    Foreground = ParseBrush("#1F2937"),
                    FontWeight = Avalonia.Media.FontWeight.SemiBold,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap
                }
            };
            Grid.SetRow(dayBorder, gridRowByDataRow[rowIndex]);
            Grid.SetRowSpan(dayBorder, endIndex - rowIndex);
            grid.Children.Add(dayBorder);
            rowIndex = endIndex;
        }

        for (var row = 0; row < rows.Count; row++)
        {
            var isBreakRow = !rows[row].TimeSlot.Contains(" · ", StringComparison.Ordinal);
            var timeSpan = timeRowSpans[row];
            if (timeSpan != 0)
            {
                var timeBorder = new Border
                {
                    MinHeight = 72,
                    CornerRadius = new Avalonia.CornerRadius(8),
                    Background = ParseBrush(isBreakRow ? "#DCE8F8" : "#EAF0F8"),
                    BorderBrush = ParseBrush(isBreakRow ? "#9BB7E2" : "#CBD5E1"),
                    BorderThickness = new Avalonia.Thickness(1),
                    Padding = new Avalonia.Thickness(8),
                    Child = new TextBlock
                    {
                        Text = timeSpan > 1
                            ? MasterTimetableLayout.CombineTimeSlots(rows[row].TimeSlot, rows[row + timeSpan - 1].TimeSlot)
                            : rows[row].TimeSlot,
                        Foreground = ParseBrush(isBreakRow ? "#1F4E78" : "#334155"),
                        FontWeight = isBreakRow ? Avalonia.Media.FontWeight.SemiBold : Avalonia.Media.FontWeight.Normal,
                        FontSize = 12,
                        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap
                    }
                };
                Grid.SetRow(timeBorder, gridRowByDataRow[row]);
                Grid.SetColumn(timeBorder, 1);
                if (timeSpan > 1) Grid.SetRowSpan(timeBorder, timeSpan);
                grid.Children.Add(timeBorder);
            }

            for (var divisionIndex = 0; divisionIndex < rows[row].Cells.Count; divisionIndex++)
            {
                var span = rowSpans[row, divisionIndex];
                if (span == 0) continue;
                var cell = rows[row].Cells[divisionIndex];
                var sessionsPanel = new StackPanel { Spacing = 0 };
                foreach (var session in cell.Sessions)
                    sessionsPanel.Children.Add(CreateMasterSessionButton(session, isEditMode, allowInteraction));

                var cellBorder = new Border
                {
                    MinHeight = 72,
                    CornerRadius = new Avalonia.CornerRadius(8),
                    Background = isBreakRow ? ParseBrush("#DCE8F8") : cell.Background,
                    BorderBrush = isBreakRow ? ParseBrush("#9BB7E2") : cell.BorderBrush,
                    BorderThickness = new Avalonia.Thickness(1),
                    Padding = new Avalonia.Thickness(4),
                    Child = sessionsPanel
                };
                Grid.SetRow(cellBorder, gridRowByDataRow[row]);
                Grid.SetColumn(cellBorder, divisionIndex + 2);
                if (span > 1) Grid.SetRowSpan(cellBorder, span);
                grid.Children.Add(cellBorder);
            }
        }

        host.Content = grid;
    }

    private Button CreateMasterSessionButton(MasterTimetableSession session, bool isEditMode, bool allowInteraction)
    {
        var content = new StackPanel { Spacing = 3 };
        if (session.IsLab)
        {
            content.Children.Add(CreateLabSessionText(session));
        }
        else
        {
            content.Children.Add(CreateLectureSessionText(session));
        }
        if (!string.IsNullOrWhiteSpace(session.CellNote))
            content.Children.Add(new TextBlock
            {
                Text = session.CellNote,
                Foreground = ParseBrush("#475569"),
                FontSize = 10,
                Opacity = 0.9,
                TextWrapping = Avalonia.Media.TextWrapping.Wrap
            });

        var button = new Button
        {
            DataContext = session,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            Padding = new Avalonia.Thickness(12, 8),
            CornerRadius = new Avalonia.CornerRadius(8),
            Margin = new Avalonia.Thickness(1),
            Background = session.HasConflict
                ? session.SessionBackground
                : isEditMode ? ParseBrush("#F3E8FF") : session.SessionBackground,
            Foreground = ParseBrush("#1F2937"),
            BorderBrush = session.HasConflict
                ? session.SessionBorderBrush
                : isEditMode ? ParseBrush("#7C3AED") : session.SessionBorderBrush,
            BorderThickness = new Avalonia.Thickness(isEditMode ? 2 : 1),
            IsHitTestVisible = allowInteraction,
            Content = content
        };
        ToolTip.SetTip(button, session.AssignmentContext);
        if (allowInteraction) button.Click += OnTimetableSessionClick;
        return button;
    }

    private static TextBlock CreateLabSessionText(MasterTimetableSession session)
    {
        var parts = new List<(string Text, bool IsFaculty)>(5);
        if (session.DisplayAcademicContext) parts.Add((session.AcademicContextDisplay, false));
        if (!string.IsNullOrWhiteSpace(session.LabBatchDisplay)) parts.Add((session.LabBatchDisplay, false));
        if (!string.IsNullOrWhiteSpace(session.LabSubjectDisplay)) parts.Add((session.LabSubjectDisplay, false));
        if (!string.IsNullOrWhiteSpace(session.LabFacultyDisplay)) parts.Add((session.LabFacultyDisplay, session.HasFaculty));
        if (!string.IsNullOrWhiteSpace(session.RoomName)) parts.Add((session.RoomName, false));
        return CreateHighlightedSessionText(parts);
    }

    private static TextBlock CreateLectureSessionText(MasterTimetableSession session)
    {
        var parts = new List<(string Text, bool IsFaculty)>(4);
        if (session.DisplayAcademicContext) parts.Add((session.AcademicContextDisplay, false));
        parts.Add((session.LectureSubjectDisplay, false));
        if (session.DisplayFacultyName) parts.Add((session.FacultyInitials, session.HasFaculty));
        parts.Add((session.RoomName, false));
        return CreateHighlightedSessionText(parts);
    }

    private static TextBlock CreateHighlightedSessionText(IEnumerable<(string Text, bool IsFaculty)> sourceParts)
    {
        var text = new TextBlock
        {
            Foreground = ParseBrush("#1F2937"),
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            TextAlignment = Avalonia.Media.TextAlignment.Center,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Inlines = new Avalonia.Controls.Documents.InlineCollection()
        };
        var parts = sourceParts.Where(part => !string.IsNullOrWhiteSpace(part.Text)).ToList();
        for (var index = 0; index < parts.Count; index++)
        {
            if (index > 0) text.Inlines.Add(new Avalonia.Controls.Documents.Run(" - "));
            var (value, isFaculty) = parts[index];
            text.Inlines.Add(new Avalonia.Controls.Documents.Run(value)
            {
                Foreground = isFaculty ? ParseBrush("#1D4ED8") : ParseBrush("#1F2937")
            });
        }
        return text;
    }

    private static Avalonia.Media.SolidColorBrush ParseBrush(string color) =>
        new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse(color));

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

    private async Task ExportFacultyReportAsync(MainWindowViewModel viewModel)
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export faculty preferences and load",
                SuggestedFileName = "Faculty-Preferences-and-Load.xlsx",
                DefaultExtension = "xlsx",
                FileTypeChoices = [new FilePickerFileType("Excel workbook") { Patterns = ["*.xlsx"] }]
            });
            if (file == null) return;
            await using var stream = await file.OpenWriteAsync();
            await stream.WriteAsync(viewModel.CreateFacultyReportWorkbook());
        }
        catch (Exception exception)
        {
            viewModel.ReportFacultyLoadExportError($"Could not export faculty preferences and load: {exception.GetBaseException().Message}");
        }
    }

    private async Task ExportTimetableViewsAsync(MainWindowViewModel viewModel)
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export class and lab timetables",
                SuggestedFileName = "Class-and-Lab-Timetables.xlsx",
                DefaultExtension = "xlsx",
                FileTypeChoices = [new FilePickerFileType("Excel workbook") { Patterns = ["*.xlsx"] }]
            });
            if (file == null) return;
            await using var stream = await file.OpenWriteAsync();
            await stream.WriteAsync(viewModel.CreateClassAndLabTimetableWorkbook());
        }
        catch (Exception exception)
        {
            viewModel.ReportTimetableViewsExportError($"Could not export class and lab timetables: {exception.GetBaseException().Message}");
        }
    }

    private async Task ExportFacultyTimetableAsync(MainWindowViewModel viewModel)
    {
        try
        {
            var instituteName = await EnsureInstituteNameAsync();
            if (string.IsNullOrWhiteSpace(instituteName)) return;

            var workbookBytes = viewModel.CreateFacultyTimetableWorkbook(instituteName);
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export faculty timetables",
                SuggestedFileName = "Faculty-Timetables.xlsx",
                DefaultExtension = "xlsx",
                FileTypeChoices = [new FilePickerFileType("Excel workbook") { Patterns = ["*.xlsx"] }]
            });
            if (file == null) return;
            await using var stream = await file.OpenWriteAsync();
            await stream.WriteAsync(workbookBytes);
        }
        catch (Exception exception)
        {
            var message = $"Could not export faculty timetables: {exception.GetBaseException().Message}";
            viewModel.ReportFacultyTimetableExportError(message);
            viewModel.ReportFacultyLoadExportError(message);
        }
    }

    private void OnExportMasterTimetableClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel) viewModel.RequestMasterTimetableExport();
    }

    private void OnExportTimetableViewsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel) viewModel.RequestTimetableViewsExport();
    }

    private void OnExportFacultyTimetableClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel) viewModel.RequestFacultyTimetableExport();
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

    private async void DownloadFacultyDetailsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
            await MasterDataWorkbookFiles.DownloadAsync(this, "Faculty-Details.xlsx", viewModel.CreateFacultyDetailsTemplate, viewModel.ReportFacultyPreferenceError);
    }

    private async void UploadFacultyDetailsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
            await MasterDataWorkbookFiles.UploadAsync(this, viewModel.ImportFacultyDetails, viewModel.ReportFacultyPreferenceError);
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
        {
            stack.Children.Add(new TextBlock { Text = string.Join(Environment.NewLine, preview.Errors), Foreground = Avalonia.Media.Brushes.Firebrick, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
            stack.Children.Add(new TextBlock { Text = "Download the current template with Pref 1 through Pref 5 and correct the listed errors before importing.", TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        }
        var grid = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, Height = 330, ItemsSource = preview.Rows };
        grid.Columns.Add(new DataGridTextColumn { Header = "Faculty ID", Binding = new Avalonia.Data.Binding(nameof(FacultyPreferenceImportRow.FacultyCode)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Faculty Name", Binding = new Avalonia.Data.Binding(nameof(FacultyPreferenceImportRow.FacultyName)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Pref 1", Binding = new Avalonia.Data.Binding(nameof(FacultyPreferenceImportRow.Preference1)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Pref 2", Binding = new Avalonia.Data.Binding(nameof(FacultyPreferenceImportRow.Preference2)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Pref 3", Binding = new Avalonia.Data.Binding(nameof(FacultyPreferenceImportRow.Preference3)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Pref 4", Binding = new Avalonia.Data.Binding(nameof(FacultyPreferenceImportRow.Preference4)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Pref 5", Binding = new Avalonia.Data.Binding(nameof(FacultyPreferenceImportRow.Preference5)) });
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
        if (tabs.SelectedItem is not TabItem selectedTab) return;

        var selectedHeader = selectedTab.Header switch
        {
            string header => header,
            TextBlock headerText => headerText.Text,
            _ => null
        };

        if (ReferenceEquals(tabs, MainTabs))
        {
            if (selectedHeader is "Master timetable" or "Timetable Views" or "Faculty Load" or "Time Slots"
                && DataContext is MainWindowViewModel timetableViewModel && timetableViewModel.RefreshTimetableAcademicYears())
                timetableViewModel.RefreshSelectedTimetables();
            if (selectedHeader == "Master timetable") ShowTimetableDetailsBriefly();
        }

        if (string.Equals(selectedHeader, "Faculty", StringComparison.Ordinal)
            && DataContext is MainWindowViewModel viewModel)
            viewModel.RefreshFacultyCabinData();
        if (string.Equals(selectedHeader, "Dashboard", StringComparison.Ordinal)
            && _current?.FindControl<DashboardView>("DashboardTabView")?.DataContext is DashboardViewModel dashboard)
            dashboard.Refresh();
        if (string.Equals(selectedHeader, "Assignments", StringComparison.Ordinal)
            && _current?.FindControl<CourseAssignmentsView>("CourseAssignmentsTabView") is { } assignments)
            assignments.Refresh();
        if (string.Equals(selectedHeader, "Map", StringComparison.Ordinal)
            && selectedTab.Content is RoomAllocationPreferencesView { DataContext: RoomAllocationPreferencesViewModel roomPreferences })
            roomPreferences.Refresh();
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

    private void OnFacultyActiveClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: FacultyDirectoryRow row } check
            || DataContext is not MainWindowViewModel viewModel) return;
        viewModel.SetFacultyActive(row, check.IsChecked == true);
        check.IsChecked = row.IsActive;
    }

}

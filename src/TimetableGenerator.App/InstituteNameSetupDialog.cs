using Avalonia.Controls;
using Avalonia.Layout;

namespace TimetableGenerator.App;

internal sealed class InstituteNameSetupDialog : Window
{
    private readonly TextBox _instituteNameInput = new() { Watermark = "Institute name" };
    private readonly TextBlock _message = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public InstituteNameSetupDialog()
    {
        var saveButton = new Button
        {
            Content = "Save institute name",
            HorizontalAlignment = HorizontalAlignment.Right,
            IsDefault = true
        };
        saveButton.Click += (_, _) => Save();

        Title = "Set up your institute";
        Width = 500;
        Height = 230;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Content = new StackPanel
        {
            Margin = new Avalonia.Thickness(24),
            Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = "Enter your institute name. It will appear on faculty timetable exports.",
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap
                },
                _instituteNameInput,
                _message,
                saveButton
            }
        };
    }

    private void Save()
    {
        var name = _instituteNameInput.Text?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            _message.Text = "Enter the institute name to continue.";
            return;
        }

        Close(name);
    }
}

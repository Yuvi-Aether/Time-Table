using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }


    public override void OnFrameworkInitializationCompleted()
    {
        Console.Error.WriteLine($"TimetableGenerator database path: {ProjectDatabase.DefaultDatabasePath}");
        ProjectDatabase.InitializeAsync(ProjectDatabase.DefaultDatabasePath).GetAwaiter().GetResult();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}

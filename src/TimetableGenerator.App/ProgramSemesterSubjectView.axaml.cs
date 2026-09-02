using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace TimetableGenerator.App;

public partial class ProgramSemesterSubjectView : UserControl
{
    public ProgramSemesterSubjectView()
    {
        AvaloniaXamlLoader.Load(this);
        DataContext = new ProgramSemesterSubjectViewModel();
    }
}

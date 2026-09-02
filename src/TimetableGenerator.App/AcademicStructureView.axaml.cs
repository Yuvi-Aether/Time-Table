using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace TimetableGenerator.App;

public partial class AcademicStructureView : UserControl
{
    public AcademicStructureView()
    {
        AvaloniaXamlLoader.Load(this);
        DataContext = new AcademicStructureViewModel();
    }
}

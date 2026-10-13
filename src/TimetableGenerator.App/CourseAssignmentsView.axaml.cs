using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace TimetableGenerator.App;

public partial class CourseAssignmentsView : UserControl
{
    public CourseAssignmentsView()
    {
        AvaloniaXamlLoader.Load(this);
        DataContext = new CourseAssignmentsViewModel();
    }

    public void Refresh()
    {
        if (DataContext is CourseAssignmentsViewModel viewModel)
            viewModel.Refresh();
    }
}

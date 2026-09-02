using Avalonia.Controls;

namespace TimetableGenerator.App;

public partial class SubjectMasterView : UserControl
{
    public SubjectMasterView()
    {
        InitializeComponent();
        DataContext = new SubjectMasterViewModel();
    }
}

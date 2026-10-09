using Avalonia.Controls;

namespace TimetableGenerator.App;

public partial class RoomAllocationPreferencesView : UserControl
{
    public RoomAllocationPreferencesView()
    {
        InitializeComponent();
        DataContext = new RoomAllocationPreferencesViewModel();
    }
}

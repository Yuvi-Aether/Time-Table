using Avalonia.Controls;

namespace TimetableGenerator.App;

public partial class RoomLabsView : UserControl
{
    public RoomLabsView()
    {
        InitializeComponent();
        DataContext = new RoomLabsViewModel();
    }
}

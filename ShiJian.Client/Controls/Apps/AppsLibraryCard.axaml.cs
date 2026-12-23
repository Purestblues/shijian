using Avalonia.Controls;
using ShiJian.Client.Librarys;

namespace ShiJian.Client.Controls.Apps;

public partial class AppsLibraryCard : UserControl
{
    public AppsLibraryCard()
    {
        InitializeComponent();
        PressedState.Attach(CardBorder);
    }
}

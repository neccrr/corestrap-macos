using Avalonia.Controls;

using CorestrapMac.Services;

namespace CorestrapMac.Views;

public partial class SettingsWindow : Window
{
    /// <summary>Width of the sidebar column, including the inset around the floating glass panel.</summary>
    public const double SidebarWidth = 220;

    public SettingsWindow()
    {
        InitializeComponent();
        Opened += (_, _) => MacGlass.Apply(this, MacGlass.Backdrop.Sidebar, SidebarWidth);
    }
}

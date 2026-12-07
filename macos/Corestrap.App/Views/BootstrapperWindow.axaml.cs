using Avalonia.Controls;

using CorestrapMac.ViewModels;

namespace CorestrapMac.Views;

public partial class BootstrapperWindow : Window
{
    public BootstrapperWindow()
    {
        InitializeComponent();

        Opened += (_, _) => Services.MacGlass.Apply(this, Services.MacGlass.Backdrop.Window);

        // closing the window cancels, like upstream's close button on the bootstrapper dialog
        Closing += (_, _) =>
        {
            if (DataContext is BootstrapperViewModel { CanCancel: true } vm)
                vm.CancelCommand.Execute(null);
        };
    }
}

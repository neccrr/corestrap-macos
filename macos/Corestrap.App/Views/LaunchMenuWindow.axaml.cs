using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;

namespace CorestrapMac.Views;

public partial class LaunchMenuWindow : Window
{
    public LaunchMenuWindow()
    {
        InitializeComponent();
        UpdateWordmark();
        ActualThemeVariantChanged += (_, _) => UpdateWordmark();
        Opened += (_, _) => Services.MacGlass.Apply(this, Services.MacGlass.Backdrop.Window);
    }

    // like upstream LaunchMenuDialog: WordmarkLight (black lettering) for the light theme, WordmarkDark (white lettering) for dark
    private void UpdateWordmark()
    {
        if (this.FindControl<Image>("Wordmark") is not { } image)
            return;

        string name = ActualThemeVariant == ThemeVariant.Dark ? "WordmarkDark" : "WordmarkLight";
        image.Source = new Bitmap(AssetLoader.Open(new Uri($"avares://Corestrap/Assets/{name}.png")));
    }
}

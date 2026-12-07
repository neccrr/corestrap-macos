using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.VisualTree;

using CorestrapMac;
using CorestrapMac.ViewModels;
using CorestrapMac.Views;

using Xunit;

namespace Corestrap.App.Tests;

public class WindowTests
{
    private static void Save(Window window, string name)
    {
        window.UpdateLayout();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame!.Save(Path.Combine(TestApp.Screenshots, name + ".png"));
    }

    private static IEnumerable<string> Texts(Control root) =>
        root.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "")
            .Concat(root.GetLogicalDescendants().OfType<Button>().Select(b => b.Content as string ?? ""));

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public void LaunchMenuShowsLaunchSettingsAndAbout(string theme)
    {
        Application.Current!.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;

        var window = new LaunchMenuWindow { DataContext = new LaunchMenuViewModel() };
        window.Show();

        var texts = Texts(window).ToList();
        Assert.Contains(texts, t => t.Contains("Launch", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(texts, t => t.Contains("Settings", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(texts, t => t.Contains("About", StringComparison.OrdinalIgnoreCase));

        // the Roblox card's launch button is the default action
        Assert.Contains(window.GetLogicalDescendants().OfType<Button>(), b => b.IsEnabled && b.Command is not null);

        Save(window, $"launch-menu-{theme}");
        window.Close();
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }

    [AvaloniaFact]
    public void EverySettingsPageRenders()
    {
        var vm = new SettingsViewModel(null);
        var window = new SettingsWindow { DataContext = vm };
        window.Show();

        Assert.NotEmpty(vm.Pages);

        foreach (var page in vm.Pages)
        {
            vm.SelectedPage = page;
            Dispatch();

            var content = window.GetVisualDescendants().OfType<ContentControl>()
                .FirstOrDefault(c => ReferenceEquals(c.Content, page));
            Assert.True(content is not null, $"page '{page.Key}' has no view");
            Assert.True(content!.GetVisualDescendants().OfType<TextBlock>().Any(), $"page '{page.Key}' rendered nothing");

            Save(window, $"settings-{page.Key}");
        }

        window.Close();
    }

    [AvaloniaFact]
    public void SettingsOpensOnRequestedPage()
    {
        var vm = new SettingsViewModel("about");
        Assert.Equal("about", vm.SelectedPage?.Key);
    }

    [AvaloniaFact]
    public void BootstrapperWindowShowsProgress()
    {
        var vm = new BootstrapperViewModel();
        var window = new BootstrapperWindow { DataContext = vm };
        window.Show();

        vm.Status = "Downloading Roblox...";
        vm.SetProgress(40);
        Dispatch();

        Assert.False(vm.IsIndeterminate);
        Assert.Contains(window.GetVisualDescendants().OfType<ProgressBar>(), p => Math.Abs(p.Value - 40) < 0.01);
        Assert.Contains(Texts(window), t => t == "Downloading Roblox...");

        Save(window, "bootstrapper");
        window.Close();
    }

    private static void Dispatch() => Avalonia.Threading.Dispatcher.UIThread.RunJobs();
}

public class DialogTests
{
    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public void AlertLooksLikeNSAlert(string theme)
    {
        Application.Current!.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;

        System.Windows.MessageBoxResult? answer = null;
        var dialog = CorestrapMac.Services.Dialogs.CreateAlert("Corestrap",
            "Could not reach Roblox's servers. Check your internet connection and try again.\n\nLog file: ~/Library/Logs/corestrap/Corestrap.log",
            System.Windows.MessageBoxImage.Error, System.Windows.MessageBoxButton.OKCancel, r => answer = r);
        dialog.Show();
        dialog.UpdateLayout();

        var buttons = dialog.GetLogicalDescendants().OfType<Button>().ToList();
        Assert.Equal(2, buttons.Count);
        Assert.True(buttons.Single(b => b.IsDefault).Classes.Contains("accent"));

        using (var frame = dialog.CaptureRenderedFrame())
            frame!.Save(Path.Combine(TestApp.Screenshots, $"alert-{theme}.png"));

        buttons.Single(b => b.IsDefault).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(System.Windows.MessageBoxResult.OK, answer);
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }
}

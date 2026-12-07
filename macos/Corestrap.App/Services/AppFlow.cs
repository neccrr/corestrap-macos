using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

using Bloxstrap;
using Bloxstrap.Enums;
using Bloxstrap.Roblox;
using Bloxstrap.UI;

using CorestrapMac.ViewModels;
using CorestrapMac.Views;

namespace CorestrapMac.Services;

/// <summary>
/// Decides which window to show, like upstream LaunchHandler:
/// opened by a roblox-player link -> bootstrapper window -> Roblox -> quit;
/// opened normally -> launch menu (Launch Roblox / Settings / About).
/// </summary>
public sealed class AppFlow
{
    public static AppFlow? Current { get; private set; }

    /// <summary>How long to wait for a link event after launch before showing the launch menu.</summary>
    public static TimeSpan LinkGracePeriod { get; set; } = TimeSpan.FromMilliseconds(500);

    private readonly IClassicDesktopStyleApplicationLifetime _desktop;
    private readonly Queue<string> _pendingLaunches = new();
    private bool _decided;
    private bool _busy;

    private LaunchMenuWindow? _menu;
    private SettingsWindow? _settings;

    public AppFlow(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _desktop = desktop;
        Current = this;
    }

    public void Start(string[] args)
    {
        string? uri = args.FirstOrDefault(a =>
            a.StartsWith("roblox-player:", StringComparison.OrdinalIgnoreCase) || a.StartsWith("roblox:", StringComparison.OrdinalIgnoreCase));

        if (uri is not null)
        {
            OpenLink(uri);
            return;
        }

        if (args.Any(a => a is "-settings" or "--settings" or "-menu" or "--menu" or "-preferences"))
        {
            _decided = true;
            ShowSettings();
            return;
        }

        if (args.Any(a => a is "-player" or "--play"))
        {
            _decided = true;
            LaunchRoblox();
            return;
        }

        // A link click launches the app and then delivers the link as an event; give it a moment
        DispatcherTimer.RunOnce(() =>
        {
            if (!_decided)
            {
                _decided = true;
                ShowMenu();
            }
        }, LinkGracePeriod);
    }

    /// <summary>A roblox-player:// link was opened (clicking Play on roblox.com).</summary>
    public void OpenLink(string uri)
    {
        App.Logger.WriteLine("AppFlow::OpenLink", $"Received link ({uri.Split('+')[0]}...)");
        _decided = true;
        _pendingLaunches.Enqueue(uri);
        RunNext();
    }

    /// <summary>Dock icon clicked while running with no windows.</summary>
    public void Reopen()
    {
        if (!_busy && !_desktop.Windows.Any(w => w.IsVisible))
            ShowMenu();
    }

    public void LaunchRoblox()
    {
        _pendingLaunches.Enqueue("");
        RunNext();
    }

    public void ShowMenu()
    {
        if (_menu is { IsVisible: true })
        {
            _menu.Activate();
            return;
        }

        App.Logger.WriteLine("AppFlow::ShowMenu", "Showing launch menu");

        var vm = new LaunchMenuViewModel();
        _menu = new LaunchMenuWindow { DataContext = vm };
        vm.CloseRequested += (_, _) => _menu?.Close();
        _menu.Closed += (_, _) => { _menu = null; QuitIfIdle(); };
        _menu.Show();
        _menu.Activate();
    }

    public void ShowSettings(string? page = null)
    {
        _decided = true;

        if (_settings is { IsVisible: true })
        {
            if (page is not null && _settings.DataContext is SettingsViewModel existing)
                existing.SelectedPage = existing.Pages.FirstOrDefault(p => p.Key == page) ?? existing.SelectedPage;
            _settings.Activate();
            return;
        }

        App.Logger.WriteLine("AppFlow::ShowSettings", $"Showing settings ({page ?? "default"} page)");

        var vm = new SettingsViewModel(page);
        _settings = new SettingsWindow { DataContext = vm };
        vm.CloseRequested += (_, _) => _settings?.Close();
        _settings.Closed += (_, _) => { _settings = null; QuitIfIdle(); };
        _settings.Show();
        _settings.Activate();
    }

    public void Quit() => _desktop.Shutdown();

    private void QuitIfIdle()
    {
        // Mac apps stay running with no windows open (Cmd+Q quits, the Dock icon brings the menu back).
        // With KeepAppOpen off, quit with the last window like upstream's bootstrapper.
        if (MacApp.Settings.Prop.KeepAppOpen)
            return;

        Dispatcher.UIThread.Post(() =>
        {
            if (!_busy && _pendingLaunches.Count == 0 && !_desktop.Windows.Any(w => w.IsVisible))
                _desktop.Shutdown();
        }, DispatcherPriority.Background);
    }

    private void RunNext()
    {
        if (_busy || _pendingLaunches.Count == 0)
            return;

        _busy = true;
        string uri = _pendingLaunches.Dequeue();

        var vm = new BootstrapperViewModel();
        var window = new BootstrapperWindow { DataContext = vm };
        var bootstrapper = new MacBootstrapper(LaunchMode.Player, uri);

        vm.CancelRequested += (_, _) => bootstrapper.Cancel();
        window.Show();
        window.Activate();

        Frontend.UI = new AvaloniaUserInterface(vm);

        Task.Run(async () =>
        {
            Exception? error = null;

            try
            {
                await bootstrapper.RunAsync();
            }
            catch (OperationCanceledException)
            {
                App.Logger.WriteLine("AppFlow::RunNext", "Cancelled");
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("AppFlow::RunNext", ex);
                error = ex;
            }

            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                Frontend.UI = new AvaloniaUserInterface(null);

                if (error is not null)
                {
                    string message = error is HttpRequestException && !error.Message.StartsWith("Could not")
                        ? $"Could not reach Roblox's servers. Check your internet connection and try again.\n\n{error.Message}"
                        : error.Message;

                    window.Hide();
                    await Dialogs.ShowAsync(App.ProjectName, $"{message}\n\nLog file: {App.Logger.FileLocation}", System.Windows.MessageBoxImage.Error);
                }

                window.Close();
                _busy = false;

                if (_pendingLaunches.Count > 0)
                    RunNext();
                else
                    QuitIfIdle();
            });
        });
    }
}

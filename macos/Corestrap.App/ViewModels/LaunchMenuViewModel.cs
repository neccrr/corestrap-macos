using CommunityToolkit.Mvvm.Input;

using Bloxstrap;
using Bloxstrap.Resources;

using CorestrapMac.Services;

namespace CorestrapMac.ViewModels;

/// <summary>Mirrors upstream UI/ViewModels/Dialogs/LaunchMenuViewModel.</summary>
public partial class LaunchMenuViewModel
{
    public string Version => string.Format(Strings.Menu_About_Version, App.Version);

    public string RobloxStatus => App.IsPlayerInstalled
        ? App.PlayerState.Prop.VersionGuid
        : "Not installed yet. Launch downloads it first."; // upstream's Common_RobloxNotInstalled asks to launch it, which reads oddly next to the Launch button

    public string StudioUnavailable => "Not available on macOS yet";

    public event EventHandler? CloseRequested;

    [RelayCommand]
    private void LaunchRoblox()
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
        AppFlow.Current?.LaunchRoblox();
    }

    [RelayCommand]
    private void OpenSettings()
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
        AppFlow.Current?.ShowSettings();
    }

    [RelayCommand]
    private void OpenAbout()
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
        AppFlow.Current?.ShowSettings("about");
    }
}

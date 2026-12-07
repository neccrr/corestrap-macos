using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;

using Bloxstrap;
using Bloxstrap.Enums;

using CorestrapMac.Services;

namespace CorestrapMac;

public partial class CorestrapApplication : Application
{
    /// <summary>Set by tests to stop the app from deciding on a startup window by itself.</summary>
    internal static bool SuppressStartupFlow { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        ApplyTheme();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && !SuppressStartupFlow)
        {
            var flow = new AppFlow(desktop);

            // must be subscribed before any await, or the link that launched the app is missed
            if (this.TryGetFeature<IActivatableLifetime>() is { } activatable)
            {
                activatable.Activated += (_, e) =>
                {
                    if (e is ProtocolActivatedEventArgs protocol && protocol.Kind == ActivationKind.OpenUri)
                        flow.OpenLink(protocol.Uri.OriginalString);
                    else if (e.Kind == ActivationKind.Reopen)
                        flow.Reopen();
                };
            }

            flow.Start(desktop.Args ?? Array.Empty<string>());
        }

        base.OnFrameworkInitializationCompleted();
    }

    public void ApplyTheme()
    {
        RequestedThemeVariant = App.Settings.Prop.Theme switch
        {
            Theme.Light => ThemeVariant.Light,
            Theme.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };
    }

    private void OnAboutClicked(object? sender, EventArgs e) => AppFlow.Current?.ShowSettings("about");

    private void OnSettingsClicked(object? sender, EventArgs e) => AppFlow.Current?.ShowSettings();
}

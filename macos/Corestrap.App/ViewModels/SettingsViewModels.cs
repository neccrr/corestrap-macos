using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Bloxstrap;
using Bloxstrap.Enums;
using Bloxstrap.Enums.FlagPresets;
using Bloxstrap.Models;
using Bloxstrap.Platform;
using Bloxstrap.Resources;
using Bloxstrap.Roblox;

using CorestrapMac.Services;

namespace CorestrapMac.ViewModels;

// The settings pages mirror upstream's UI/ViewModels/Settings/*. They read and write the same
// App.Settings / App.FastFlags / App.State objects, so Settings.json stays compatible with Windows.

public abstract class SettingsPage : ObservableObject
{
    public abstract string Key { get; }
    public abstract string Title { get; }
    public virtual string? Description => null;
    public virtual void Refresh() => OnPropertyChanged(string.Empty);
}

public partial class SettingsViewModel : ObservableObject
{
    public ObservableCollection<SettingsPage> Pages { get; }

    [ObservableProperty]
    private SettingsPage _selectedPage;

    public event EventHandler? CloseRequested;

    public SettingsViewModel(string? initialPage = null)
    {
        Pages = new()
        {
            new IntegrationsPageViewModel(),
            new BehaviourPageViewModel(),
            new ModsPageViewModel(),
            new FastFlagsPageViewModel(),
            new AppearancePageViewModel(),
            new MacPageViewModel(),
            new AboutPageViewModel()
        };

        _selectedPage = Pages.FirstOrDefault(p => p.Key == initialPage) ?? Pages[0];
    }

    partial void OnSelectedPageChanged(SettingsPage value) => value.Refresh();

    [RelayCommand]
    private void Save()
    {
        App.Settings.Save();
        App.State.Save();
        App.FastFlags.Save();
        MacApp.Settings.Save();

        Locale.Set(App.Settings.Prop.Locale);
        (Avalonia.Application.Current as CorestrapApplication)?.ApplyTheme();

        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Close()
    {
        // discard unsaved changes, like upstream's Close button
        App.Settings.Load(false);
        App.State.Load(false);
        App.FastFlags.Load(false);
        MacApp.Settings.Load(false);

        CloseRequested?.Invoke(this, EventArgs.Empty);
    }
}

// ---------------------------------------------------------------- Integrations

public partial class IntegrationsPageViewModel : SettingsPage
{
    public override string Key => "integrations";
    public override string Title => Strings.Menu_Integrations_Title;
    public override string? Description => Strings.Menu_Integrations_Description;

    public bool ActivityTrackingEnabled
    {
        get => App.Settings.Prop.EnableActivityTracking;
        set
        {
            App.Settings.Prop.EnableActivityTracking = value;

            if (!value)
            {
                App.Settings.Prop.ShowServerDetails = false;
                App.Settings.Prop.UseDisableAppPatch = false;
                App.Settings.Prop.UseDiscordRichPresence = false;
                App.Settings.Prop.HideRPCButtons = true;
                App.Settings.Prop.ShowAccountOnRichPresence = false;
            }

            Refresh();
        }
    }

    public bool ShowServerDetailsEnabled
    {
        get => App.Settings.Prop.ShowServerDetails;
        set => App.Settings.Prop.ShowServerDetails = value;
    }

    public bool DiscordActivityEnabled
    {
        get => App.Settings.Prop.UseDiscordRichPresence;
        set
        {
            App.Settings.Prop.UseDiscordRichPresence = value;

            if (!value)
            {
                App.Settings.Prop.HideRPCButtons = true;
                App.Settings.Prop.ShowAccountOnRichPresence = false;
            }

            Refresh();
        }
    }

    public bool DiscordActivityJoinEnabled
    {
        get => !App.Settings.Prop.HideRPCButtons;
        set => App.Settings.Prop.HideRPCButtons = !value;
    }

    public bool DiscordAccountOnProfile
    {
        get => App.Settings.Prop.ShowAccountOnRichPresence;
        set => App.Settings.Prop.ShowAccountOnRichPresence = value;
    }

    public ObservableCollection<CustomIntegration> CustomIntegrations => App.Settings.Prop.CustomIntegrations;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomIntegrationSelected))]
    private CustomIntegration? _selectedCustomIntegration;

    public bool IsCustomIntegrationSelected => SelectedCustomIntegration is not null;

    [RelayCommand]
    private void AddIntegration()
    {
        var integration = new CustomIntegration { Name = Strings.Menu_Integrations_Custom_NewIntegration };
        CustomIntegrations.Add(integration);
        SelectedCustomIntegration = integration;
    }

    [RelayCommand]
    private void DeleteIntegration()
    {
        if (SelectedCustomIntegration is null)
            return;

        CustomIntegrations.Remove(SelectedCustomIntegration);
        SelectedCustomIntegration = CustomIntegrations.LastOrDefault();
    }

    [RelayCommand]
    private async Task BrowseIntegrationLocation()
    {
        if (SelectedCustomIntegration is null)
            return;

        string? path = await Dialogs.PickFileAsync(Strings.Menu_Integrations_Custom_AppLocation);
        if (path is null)
            return;

        var integration = SelectedCustomIntegration;
        integration.Location = path;
        integration.Name = Path.GetFileNameWithoutExtension(path);

        // CustomIntegration is a plain model; re-select to refresh the bound fields
        SelectedCustomIntegration = null;
        SelectedCustomIntegration = integration;
        int index = CustomIntegrations.IndexOf(integration);
        CustomIntegrations[index] = integration;
        SelectedCustomIntegration = integration;
    }
}

// ---------------------------------------------------------------- Behaviour

public class BehaviourPageViewModel : SettingsPage
{
    public override string Key => "behaviour";
    public override string Title => Strings.Menu_Behaviour_Title;
    public override string? Description => Strings.Menu_Behaviour_Description;

    public bool ConfirmLaunches
    {
        get => App.Settings.Prop.ConfirmLaunches;
        set => App.Settings.Prop.ConfirmLaunches = value;
    }

    public bool IsRobloxInstallationMissing => !App.IsPlayerInstalled;

    public bool ForceRobloxReinstallation
    {
        get => App.State.Prop.ForceReinstall || IsRobloxInstallationMissing;
        set => App.State.Prop.ForceReinstall = value;
    }

    public bool CheckForUpdates
    {
        get => App.Settings.Prop.CheckForUpdates;
        set => App.Settings.Prop.CheckForUpdates = value;
    }
}

// ---------------------------------------------------------------- Mods

public partial class ModsPageViewModel : SettingsPage
{
    public override string Key => "mods";
    public override string Title => Strings.Menu_Mods_Title;

    public string Notice =>
        "Mods (custom sounds, cursors, fonts, avatar background and emoji) are not supported on macOS yet. " +
        "They have to be written into Roblox's signed app, which needs more testing first. " +
        "Files you put in the Modifications folder are kept and will be used once mods are supported. FastFlags work today.";

    [RelayCommand]
    private void OpenModsFolder()
    {
        Directory.CreateDirectory(Paths.Modifications);
        MacOS.OpenPath(Paths.Modifications);
    }
}

// ---------------------------------------------------------------- FastFlags

public partial class FastFlagEntry : ObservableObject
{
    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private string _value = "";

    partial void OnValueChanged(string value)
    {
        if (!string.IsNullOrEmpty(Name))
            App.FastFlags.SetValue(Name, value);
    }
}

public partial class FastFlagsPageViewModel : SettingsPage
{
    public override string Key => "fastflags";
    public override string Title => Strings.Menu_FastFlags_Title;
    public override string? Description => Strings.Menu_FastFlags_Description;

    public string Notice => Strings.Menu_FastFlags_Notice;

    public bool UseFastFlagManager
    {
        get => App.Settings.Prop.UseFastFlagManager;
        set => App.Settings.Prop.UseFastFlagManager = value;
    }

    public IReadOnlyList<MSAAMode> MSAALevels { get; } = FastFlagManager.MSAAModes.Keys.ToList();

    public MSAAMode SelectedMSAALevel
    {
        get => FastFlagManager.MSAAModes.FirstOrDefault(x => x.Value == App.FastFlags.GetPreset("Rendering.MSAA")).Key;
        set { App.FastFlags.SetPreset("Rendering.MSAA", FastFlagManager.MSAAModes[value]); LoadFlags(); }
    }

    public IReadOnlyList<TextureQuality> TextureQualities { get; } = FastFlagManager.TextureQualityLevels.Keys.ToList();

    public TextureQuality SelectedTextureQuality
    {
        get => FastFlagManager.TextureQualityLevels.FirstOrDefault(x => x.Value == App.FastFlags.GetPreset("Rendering.TextureQuality.Level")).Key;
        set
        {
            if (value == TextureQuality.Default)
            {
                App.FastFlags.SetPreset("Rendering.TextureQuality", null);
            }
            else
            {
                App.FastFlags.SetPreset("Rendering.TextureQuality.OverrideEnabled", "True");
                App.FastFlags.SetPreset("Rendering.TextureQuality.Level", FastFlagManager.TextureQualityLevels[value]);
            }
            LoadFlags();
        }
    }

    public ObservableCollection<FastFlagEntry> Flags { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddFlagCommand))]
    private string _newFlagName = "";

    [ObservableProperty]
    private string _newFlagValue = "";

    [ObservableProperty]
    private FastFlagEntry? _selectedFlag;

    public FastFlagsPageViewModel() => LoadFlags();

    public override void Refresh()
    {
        LoadFlags();
        base.Refresh();
    }

    private void LoadFlags()
    {
        Flags.Clear();
        foreach (var pair in App.FastFlags.Prop.OrderBy(x => x.Key))
            Flags.Add(new FastFlagEntry { Name = pair.Key, Value = pair.Value?.ToString() ?? "" });
    }

    private bool CanAddFlag() => !string.IsNullOrWhiteSpace(NewFlagName);

    [RelayCommand(CanExecute = nameof(CanAddFlag))]
    private void AddFlag()
    {
        App.FastFlags.SetValue(NewFlagName.Trim(), NewFlagValue.Trim());
        NewFlagName = "";
        NewFlagValue = "";
        LoadFlags();
        OnPropertyChanged(string.Empty);
    }

    [RelayCommand]
    private void RemoveFlag(FastFlagEntry? entry)
    {
        entry ??= SelectedFlag;
        if (entry is null)
            return;

        App.FastFlags.SetValue(entry.Name, null);
        LoadFlags();
        OnPropertyChanged(string.Empty);
    }

    [RelayCommand]
    private void ResetFlags()
    {
        App.FastFlags.Prop.Clear();
        LoadFlags();
        OnPropertyChanged(string.Empty);
    }
}

// ---------------------------------------------------------------- Appearance

public record LanguageOption(string Code, string Name)
{
    public override string ToString() => Name;
}

public class AppearancePageViewModel : SettingsPage
{
    public override string Key => "appearance";
    public override string Title => Strings.Menu_Appearance_Title;
    public override string? Description => Strings.Menu_Appearance_Description;

    public IReadOnlyList<Theme> Themes { get; } = Enum.GetValues<Theme>();

    public Theme SelectedTheme
    {
        get => App.Settings.Prop.Theme;
        set
        {
            App.Settings.Prop.Theme = value;
            (Avalonia.Application.Current as CorestrapApplication)?.ApplyTheme(); // preview right away
        }
    }

    // the languages Corestrap is translated into (one Strings.<code>.resx each upstream)
    private static readonly string[] LanguageCodes =
    {
        "en", "ar", "bg", "bs", "cs", "da", "de", "es-ES", "fa", "fi", "fil", "fr", "hi", "hr", "hu", "id", "it", "ja",
        "ko", "lt", "lv", "ms", "nl", "pl", "pt-BR", "ro", "ru", "sv-SE", "th", "tr", "uk", "vi", "zh-Hans-CN", "zh-Hant-HK", "zh-Hant-TW"
    };

    public IReadOnlyList<LanguageOption> Languages { get; } =
        new[] { new LanguageOption("nil", Strings.Common_SystemDefault) }
            .Concat(LanguageCodes.Select(code =>
            {
                try { return new LanguageOption(code, CultureInfo.GetCultureInfo(code).NativeName); }
                catch (CultureNotFoundException) { return new LanguageOption(code, code); }
            }))
            .ToList();

    public LanguageOption SelectedLanguage
    {
        get => Languages.FirstOrDefault(l => l.Code == App.Settings.Prop.Locale) ?? Languages[0];
        set => App.Settings.Prop.Locale = value?.Code ?? "nil";
    }

    public string BootstrapperTitle
    {
        get => App.Settings.Prop.BootstrapperTitle;
        set => App.Settings.Prop.BootstrapperTitle = value;
    }
}

// ---------------------------------------------------------------- macOS

public partial class MacPageViewModel : SettingsPage
{
    public override string Key => "macos";
    public override string Title => "macOS";
    public override string? Description => "Options that only apply to Corestrap for macOS.";

    public bool IsAppleSilicon => MacOS.IsAppleSilicon;

    public bool KeepAppOpen
    {
        get => MacApp.Settings.Prop.KeepAppOpen;
        set => MacApp.Settings.Prop.KeepAppOpen = value;
    }

    public bool ForceIntelRoblox
    {
        get => MacApp.Settings.Prop.ForceIntelRoblox;
        set
        {
            MacApp.Settings.Prop.ForceIntelRoblox = value;
            App.State.Prop.ForceReinstall = true; // the other build has to be downloaded
        }
    }

    public bool ResignRobloxBundle
    {
        get => MacApp.Settings.Prop.ResignRobloxBundle;
        set => MacApp.Settings.Prop.ResignRobloxBundle = value;
    }

    public string LinkHandler
    {
        get
        {
            string? handler = MacOS.GetDefaultUrlHandler("roblox-player");
            return handler switch
            {
                null => "Unknown",
                _ when handler.Equals(App.BundleIdentifier, StringComparison.OrdinalIgnoreCase) => "Corestrap opens Roblox links",
                _ => $"Roblox links open {handler}"
            };
        }
    }

    public string RobloxLocation => App.IsPlayerInstalled
        ? new Bloxstrap.AppData.RobloxPlayerData().BundlePath
        : "Not installed yet";

    [RelayCommand]
    private async Task RegisterLinks()
    {
        await UrlHandlers.EnsureRegisteredAsync();
        OnPropertyChanged(nameof(LinkHandler));
    }

    [RelayCommand]
    private void OpenFolder(string which)
    {
        string folder = which switch
        {
            "logs" => Paths.Logs,
            "roblox" => App.IsPlayerInstalled ? Path.GetDirectoryName(new Bloxstrap.AppData.RobloxPlayerData().BundlePath)! : Paths.Versions,
            _ => Paths.Base
        };

        Directory.CreateDirectory(folder);
        MacOS.OpenPath(folder);
    }

    [RelayCommand]
    private async Task Uninstall()
    {
        var answer = await Dialogs.ShowAsync(
            "Uninstall Corestrap?",
            "This gives roblox-player links back to Roblox and deletes Corestrap's copy of Roblox, its settings and its logs. Move Corestrap.app to the Trash afterwards.",
            System.Windows.MessageBoxImage.Warning,
            System.Windows.MessageBoxButton.OKCancel);

        if (answer != System.Windows.MessageBoxResult.OK)
            return;

        try
        {
            await MacUninstaller.UninstallAsync(keepData: false);
            await Dialogs.ShowAsync("Corestrap was uninstalled", "Move Corestrap.app to the Trash to finish.", System.Windows.MessageBoxImage.Information);
            AppFlow.Current?.Quit();
        }
        catch (Exception ex)
        {
            await Dialogs.ShowAsync("Could not uninstall", ex.Message, System.Windows.MessageBoxImage.Error);
        }
    }
}

// ---------------------------------------------------------------- About

public partial class AboutPageViewModel : SettingsPage
{
    public override string Key => "about";
    public override string Title => Strings.Menu_About_Title;
    public override string? Description => Strings.Menu_About_Description;

    public string Version => string.Format(Strings.Menu_About_Version, App.Version) + " for macOS";

    public string Disclaimer => "Corestrap for macOS is a community port of Corestrap (formerly Bloxstrap). It is not affiliated with Roblox Corporation. Licensed under the MIT License.";

    [RelayCommand]
    private void OpenLink(string url) => MacOS.OpenPath(url);

    public string MacRepository => $"https://github.com/{App.MacProjectRepository}";
    public string UpstreamRepository => $"https://github.com/{App.ProjectRepository}";
    public string ReportIssue => $"https://github.com/{App.MacProjectRepository}/issues";
}

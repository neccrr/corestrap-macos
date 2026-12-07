using Bloxstrap.AppData;

using Bloxstrap.Platform;

namespace Bloxstrap.Roblox
{
    /// <summary>
    /// macOS replacement for upstream Utility/WindowsRegistry.cs protocol registration.
    ///
    /// On Windows, Corestrap writes HKCU\Software\Classes\roblox-player. On macOS, URL schemes are
    /// declared in Corestrap.app's Info.plist (CFBundleURLTypes) and the default handler is chosen
    /// through Launch Services. The handler that was there before is remembered so uninstall can
    /// give the links back to Roblox.
    /// </summary>
    public static class UrlHandlers
    {
        public static readonly string[] PlayerSchemes = { "roblox-player", "roblox" };

        public static async Task EnsureRegisteredAsync()
        {
            const string LOG_IDENT = "UrlHandlers::EnsureRegistered";

            if (!MacOS.IsMacOS)
                return;

            string? bundle = Paths.AppBundle;

            if (bundle is null)
            {
                App.Logger.WriteLine(LOG_IDENT, "Not running from Corestrap.app; skipping URL handler registration");
                return;
            }

            await MacOS.RegisterBundleAsync(bundle);

            bool changed = false;

            foreach (string scheme in PlayerSchemes)
            {
                string? current = MacOS.GetDefaultUrlHandler(scheme);

                if (String.Equals(current, App.BundleIdentifier, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!String.IsNullOrEmpty(current))
                {
                    MacApp.State.Prop.PreviousUrlHandlers[scheme] = current;
                    changed = true;
                }

                MacOS.SetDefaultUrlHandler(scheme, App.BundleIdentifier);
            }

            if (changed)
                MacApp.State.Save();
        }

        /// <summary>Hand the schemes back to whoever had them before (normally Roblox's own app).</summary>
        public static async Task RestorePreviousAsync()
        {
            if (!MacOS.IsMacOS)
                return;

            foreach (string scheme in PlayerSchemes)
            {
                if (!String.Equals(MacOS.GetDefaultUrlHandler(scheme), App.BundleIdentifier, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (MacApp.State.Prop.PreviousUrlHandlers.TryGetValue(scheme, out string? previous) && !String.IsNullOrEmpty(previous))
                    MacOS.SetDefaultUrlHandler(scheme, previous);
            }

            if (Paths.AppBundle is string bundle)
                await MacOS.UnregisterBundleAsync(bundle);
        }
    }

    /// <summary>macOS version of upstream Installer.DoUninstall.</summary>
    public static class MacUninstaller
    {
        public static async Task UninstallAsync(bool keepData)
        {
            const string LOG_IDENT = "MacUninstaller::Uninstall";

            var running = await MacOS.FindProcessesAsync(new RobloxPlayerData().ProcessName);
            if (running.Count > 0)
                throw new InvalidOperationException("Close Roblox before uninstalling Corestrap.");

            await UrlHandlers.RestorePreviousAsync();

            var folders = new List<string> { Paths.Versions, Paths.Downloads, Paths.Temp };

            if (!keepData)
                folders.AddRange(new[] { Paths.Base, Paths.Caches, Paths.LibraryLogs });

            foreach (string folder in folders.Distinct())
            {
                if (!Directory.Exists(folder))
                    continue;

                try
                {
                    Directory.Delete(folder, true);
                    App.Logger.WriteLine(LOG_IDENT, $"Deleted {folder}");
                }
                catch (Exception ex)
                {
                    App.Logger.WriteLine(LOG_IDENT, $"Could not delete {folder}: {ex.Message}");
                }
            }

            if (keepData)
            {
                App.PlayerState.Prop.VersionGuid = "";
                App.PlayerState.Save();
            }
        }
    }
}

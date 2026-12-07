namespace Bloxstrap.Models.Persistable
{
    /// <summary>
    /// State that upstream keeps in the Windows Registry, stored as MacState.json in
    /// ~/Library/Application Support/corestrap instead. Kept separate from upstream's State.json
    /// so the shared model stays identical.
    /// </summary>
    public class MacState
    {
        /// <summary>Roblox channel per product (upstream: HKCU\SOFTWARE\ROBLOX Corporation\Environments\{product}\Channel).</summary>
        public Dictionary<string, string> Channels { get; set; } = new();

        /// <summary>URL scheme -> bundle id that handled it before Corestrap took over, restored on uninstall.</summary>
        public Dictionary<string, string> PreviousUrlHandlers { get; set; } = new();

        /// <summary>Whether the Roblox bundle was ad-hoc re-signed after modification (see MacSettings).</summary>
        public bool RobloxBundleResigned { get; set; } = false;
    }

    /// <summary>macOS-only settings, stored as MacSettings.json next to upstream's Settings.json.</summary>
    public class MacSettings
    {
        /// <summary>
        /// Ad-hoc re-sign RobloxPlayer.app after Corestrap changes files inside it.
        /// Off by default: Roblox runs with its own signature intact once the quarantine flag is removed,
        /// and replacing Roblox's signature drops its Team ID, which Roblox may reject.
        /// Turn on only if macOS refuses to open Roblox after FastFlags or mods are applied.
        /// </summary>
        public bool ResignRobloxBundle { get; set; } = false;

        /// <summary>Prefer the Intel build of Roblox (run under Rosetta 2) even on Apple Silicon.</summary>
        public bool ForceIntelRoblox { get; set; } = false;

        /// <summary>
        /// Keep Corestrap.app running after Roblox starts and after its windows close, like other Mac apps
        /// (quit with Cmd+Q; clicking the Dock icon shows the launch menu). Off: quit once Roblox has started,
        /// like upstream's bootstrapper.
        /// </summary>
        public bool KeepAppOpen { get; set; } = true;
    }
}

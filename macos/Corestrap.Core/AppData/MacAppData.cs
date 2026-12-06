using Bloxstrap.Platform;

namespace Bloxstrap.AppData
{
    /// <summary>
    /// macOS version of upstream AppData/CommonAppData.cs.
    ///
    /// Windows Roblox ships as ~25 package zips extracted into one folder. Roblox for macOS ships as
    /// one zip per version that contains a complete .app bundle, so the package map is empty and
    /// paths point inside the bundle:
    ///
    ///   Versions/version-xxxx/RobloxPlayer.app/Contents/MacOS/RobloxPlayer        executable
    ///   Versions/version-xxxx/RobloxPlayer.app/Contents/MacOS/ClientSettings/     FastFlags
    ///   Versions/version-xxxx/RobloxPlayer.app/Contents/Resources/                content (mods)
    /// </summary>
    public abstract class MacAppData
    {
        public abstract string ProductName { get; }

        public abstract string BinaryType { get; }

        /// <summary>Kept for the shared IAppData interface; on macOS this names the key in State.json channel storage.</summary>
        public abstract string RegistryName { get; }

        public abstract string ProcessName { get; }

        /// <summary>Name of the .app bundle inside the version folder.</summary>
        public abstract string BundleName { get; }

        /// <summary>File name of the version zip on the CDN, after the version hash: version-xxxx-{ZipName}.</summary>
        public abstract string ZipName { get; }

        public string ExecutableName => ProcessName;

        public abstract JsonManager<DistributionState> DistributionStateManager { get; }

        public DistributionState DistributionState => DistributionStateManager.Prop;

        public List<string> ModManifest => DistributionState.ModManifest;

        public IReadOnlyDictionary<string, string> PackageDirectoryMap { get; set; } = new Dictionary<string, string>();

        public string Directory => Path.Combine(Paths.Versions, DistributionState.VersionGuid);

        public string GetDirectory(string versionGuid) => Path.Combine(Paths.Versions, versionGuid);

        public string BundlePath => Path.Combine(Directory, BundleName);

        public string GetBundlePath(string versionGuid) => Path.Combine(GetDirectory(versionGuid), BundleName);

        public string ExecutablePath => Path.Combine(BundlePath, "Contents", "MacOS", ProcessName);

        public string ClientSettingsDirectory => Path.Combine(BundlePath, "Contents", "MacOS", "ClientSettings");

        public string ResourcesDirectory => Path.Combine(BundlePath, "Contents", "Resources");
    }

    public class RobloxPlayerData : MacAppData, IAppData
    {
        public override string ProductName => "Roblox";

        public override string BinaryType => "MacPlayer";

        public override string RegistryName => "RobloxPlayer";

        public override string ProcessName => "RobloxPlayer";

        public override string BundleName => "RobloxPlayer.app";

        public override string ZipName => "RobloxPlayer.zip";

        public override JsonManager<DistributionState> DistributionStateManager => App.PlayerState;
    }

    /// <summary>
    /// TODO(macos): Roblox Studio is not ported yet. The Mac Studio package layout has not been
    /// verified, so <see cref="Bloxstrap.Roblox.MacBootstrapper"/> refuses Studio launches with a clear message.
    /// </summary>
    public class RobloxStudioData : MacAppData, IAppData
    {
        public override string ProductName => "Roblox Studio";

        public override string BinaryType => "MacStudio";

        public override string RegistryName => "RobloxStudio";

        public override string ProcessName => "RobloxStudio";

        public override string BundleName => "RobloxStudio.app";

        public override string ZipName => "RobloxStudioApp.zip";

        public override JsonManager<DistributionState> DistributionStateManager => App.StudioState;
    }
}

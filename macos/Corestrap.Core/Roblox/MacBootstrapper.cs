using Bloxstrap.AppData;
using Bloxstrap.Platform;
using Bloxstrap.RobloxInterfaces;

namespace Bloxstrap.Roblox
{
    /// <summary>
    /// macOS version of upstream Bootstrapper.cs: check for a Roblox update, install it,
    /// apply FastFlags, keep Corestrap as the roblox-player handler, launch Roblox and hand
    /// off to the watcher. Same order of operations as upstream.
    /// </summary>
    public class MacBootstrapper
    {
        private readonly LaunchMode _launchMode;
        private readonly string _launchArgs;
        private readonly CancellationTokenSource _cancel = new();

        private string _latestVersionGuid = null!;
        private bool _noConnection = false;

        public MacAppData AppData { get; }

        /// <summary>Install or update only; do not start Roblox (upstream -nolaunch).</summary>
        public bool NoLaunch { get; set; }

        /// <summary>Reinstall even when the installed version is current (upstream -force).</summary>
        public bool Force { get; set; }

        public string? ChannelOverride { get; set; }

        public string? VersionOverride { get; set; }

        /// <summary>PID of the Roblox process that was started, once launched.</summary>
        public int? RobloxPid { get; private set; }

        public string? RobloxLogFile { get; private set; }

        public MacBootstrapper(LaunchMode launchMode, string launchArgs = "")
        {
            _launchMode = launchMode;
            _launchArgs = launchArgs;

            AppData = launchMode is LaunchMode.Studio or LaunchMode.StudioAuth
                ? new RobloxStudioData()
                : new RobloxPlayerData();
        }

        public void Cancel() => _cancel.Cancel();

        private void SetStatus(string message) => Frontend.UI.SetStatus(message.Replace("{product}", AppData.ProductName));

        private static void SetProgress(double? percent) => Frontend.UI.SetProgress(percent);

        private bool MustUpgrade =>
            Force
            || App.State.Prop.ForceReinstall
            || String.IsNullOrEmpty(AppData.DistributionState.VersionGuid)
            || !File.Exists(AppData.ExecutablePath);

        public async Task RunAsync()
        {
            const string LOG_IDENT = "MacBootstrapper::Run";

            if (AppData is RobloxStudioData)
            {
                // TODO(macos): port Roblox Studio (package layout, .rbxl file associations, roblox-studio scheme).
                throw new NotSupportedException("Roblox Studio is not supported by Corestrap for macOS yet. Open Roblox Studio directly for now.");
            }

            App.Logger.WriteLine(LOG_IDENT, $"Running bootstrapper (mode={_launchMode}, args={_launchArgs})");

            SetStatus(Strings.Bootstrapper_Status_Connecting);
            SetProgress(null);

            var connectionResult = await Deployment.InitializeConnectivity();

            if (connectionResult is not null)
            {
                App.Logger.WriteException(LOG_IDENT, connectionResult);

                if (!File.Exists(AppData.ExecutablePath))
                    throw new HttpRequestException($"Could not connect to Roblox to download it: {connectionResult.Message}", connectionResult);

                // same as upstream: launch the installed version when offline
                App.Logger.WriteLine(LOG_IDENT, "No connection, launching the installed version");
                _noConnection = true;
            }

            // one bootstrapper at a time, so two updates never run at once (upstream: named mutex)
            using var bootstrapperLock = new FileLock($"Bootstrapper-{AppData.RegistryName}");

            if (!bootstrapperLock.TryAcquire())
            {
                SetStatus(Strings.Bootstrapper_Status_WaitingOtherInstances);
                await bootstrapperLock.AcquireAsync(Timeout.InfiniteTimeSpan, _cancel.Token);

                // another instance probably just updated; reload what it wrote
                App.Settings.Load(false);
                App.State.Load(false);
                AppData.DistributionStateManager.Load(false);
            }

            if (!_noConnection)
            {
                await GetLatestVersionInfoAsync();

                if (AppData.DistributionState.VersionGuid != _latestVersionGuid || MustUpgrade)
                    await UpgradeRobloxAsync();

                if (_cancel.IsCancellationRequested)
                    return;
            }

            ApplyModifications();

            // check the handler on every launch, in case Roblox's own installer took it back (upstream does the same with the registry)
            await UrlHandlers.EnsureRegisteredAsync();

            if (NoLaunch || _cancel.IsCancellationRequested)
                return;

            await StartRobloxAsync();

            bootstrapperLock.Release();
        }

        // ---------- channel ----------

        private string GetCurrentChannel()
        {
            const string LOG_IDENT = "MacBootstrapper::GetCurrentChannel";

            if (!String.IsNullOrEmpty(ChannelOverride))
                return ChannelOverride.ToLowerInvariant();

            var match = Regex.Match(_launchArgs, "channel:([a-zA-Z0-9-_]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

            if (match.Success)
            {
                App.Logger.WriteLine(LOG_IDENT, "Got channel from launch URI");
                return match.Groups[1].Value.ToLowerInvariant();
            }

            if (MacApp.State.Prop.Channels.TryGetValue(AppData.RegistryName, out string? saved) && !String.IsNullOrEmpty(saved))
            {
                App.Logger.WriteLine(LOG_IDENT, "Got channel from MacState.json");
                return saved;
            }

            return Deployment.DefaultChannel;
        }

        private void SaveChannel()
        {
            MacApp.State.Prop.Channels[AppData.RegistryName] = Deployment.IsDefaultChannel ? "" : Deployment.Channel;
            MacApp.State.Save();
        }

        private async Task GetLatestVersionInfoAsync()
        {
            const string LOG_IDENT = "MacBootstrapper::GetLatestVersionInfo";

            Deployment.BinaryType = AppData.BinaryType;
            Deployment.Channel = GetCurrentChannel();

            App.Logger.WriteLine(LOG_IDENT, $"Channel is {Deployment.Channel}");

            if (!String.IsNullOrEmpty(VersionOverride))
            {
                _latestVersionGuid = VersionOverride;
                App.Logger.WriteLine(LOG_IDENT, $"Version set to {_latestVersionGuid} from arguments");
                return;
            }

            ClientVersion clientVersion;

            try
            {
                clientVersion = await Deployment.GetInfo();
            }
            catch (InvalidChannelException ex)
            {
                App.Logger.WriteLine(LOG_IDENT, $"Resetting channel from {Deployment.Channel} because {ex.StatusCode}");
                Deployment.Channel = Deployment.DefaultChannel;
                clientVersion = await Deployment.GetInfo();
            }

            SaveChannel();

            _latestVersionGuid = clientVersion.VersionGuid;
            App.Logger.WriteLine(LOG_IDENT, $"Latest {AppData.BinaryType} is {clientVersion.Version} ({_latestVersionGuid})");
        }

        // ---------- install ----------

        private async Task UpgradeRobloxAsync()
        {
            const string LOG_IDENT = "MacBootstrapper::UpgradeRoblox";

            SetStatus(String.IsNullOrEmpty(AppData.DistributionState.VersionGuid)
                ? Strings.Bootstrapper_Status_Installing
                : Strings.Bootstrapper_Status_Upgrading);

            // Roblox can't be swapped out from under a running instance
            var running = await MacOS.FindProcessesAsync(AppData.ProcessName);
            if (running.Count > 0 && AppData.DistributionState.VersionGuid != _latestVersionGuid)
                App.Logger.WriteLine(LOG_IDENT, $"Roblox is running (PIDs {String.Join(',', running)}); the new version goes into its own folder and the old one is removed later");

            var package = await MacDeployment.ResolvePackageAsync(AppData, _latestVersionGuid, _cancel.Token);

            // upstream reports download progress under the Installing/Upgrading status
            SetProgress(0);

            string zip = await MacDeployment.DownloadAsync(package, _latestVersionGuid, new Progress<double?>(SetProgress), _cancel.Token);

            SetStatus(Strings.Bootstrapper_Status_Installing);
            SetProgress(null);

            string versionDir = AppData.GetDirectory(_latestVersionGuid);
            string staging = versionDir + ".partial";

            if (Directory.Exists(staging))
                Directory.Delete(staging, true);

            await MacOS.ExtractZipAsync(zip, staging, _cancel.Token);

            // the zip holds RobloxPlayer.app at its root; tolerate a differently named bundle
            string? bundle = Directory.GetDirectories(staging, "*.app").FirstOrDefault();
            if (bundle is null)
                throw new InvalidDataException($"{Path.GetFileName(zip)} does not contain an .app bundle");

            if (!String.Equals(Path.GetFileName(bundle), AppData.BundleName, StringComparison.Ordinal))
                Directory.Move(bundle, Path.Combine(staging, AppData.BundleName));

            await MacOS.RemoveQuarantineAsync(staging, _cancel.Token);

            if (Directory.Exists(versionDir))
                Directory.Delete(versionDir, true);

            Directory.Move(staging, versionDir);

            string previous = AppData.DistributionState.VersionGuid;

            AppData.DistributionState.VersionGuid = _latestVersionGuid;
            AppData.DistributionState.ModManifest.Clear();
            AppData.DistributionState.PackageHashes.Clear();
            AppData.DistributionState.Size = (int)Math.Min(int.MaxValue, new FileInfo(zip).Length / 1024);
            AppData.DistributionStateManager.Save();

            if (App.State.Prop.ForceReinstall)
            {
                App.State.Prop.ForceReinstall = false;
                App.State.Save();
            }

            MacApp.State.Prop.RobloxBundleResigned = false;
            MacApp.State.Save();

            App.Logger.WriteLine(LOG_IDENT, $"Installed {_latestVersionGuid} ({(package.Arm64 ? "arm64" : "x86_64")}) to {versionDir}");

            try { File.Delete(zip); } catch (IOException) { }

            CleanupVersionsFolder(keep: _latestVersionGuid);
            SetProgress(100);
        }

        /// <summary>Remove old version folders that are not in use (upstream: CleanupVersionsFolder).</summary>
        public static void CleanupVersionsFolder(string keep)
        {
            const string LOG_IDENT = "MacBootstrapper::CleanupVersionsFolder";

            if (!Directory.Exists(Paths.Versions))
                return;

            var inUse = new HashSet<string>(StringComparer.Ordinal) { keep, App.PlayerState.Prop.VersionGuid, App.StudioState.Prop.VersionGuid };

            foreach (string dir in Directory.GetDirectories(Paths.Versions))
            {
                string name = Path.GetFileName(dir);

                if (inUse.Contains(name))
                    continue;

                try
                {
                    Directory.Delete(dir, true);
                    App.Logger.WriteLine(LOG_IDENT, $"Removed {name}");
                }
                catch (Exception ex)
                {
                    // may still be running; try again next time
                    App.Logger.WriteLine(LOG_IDENT, $"Could not remove {name}: {ex.Message}");
                }
            }
        }

        // ---------- modifications ----------

        private const string FastFlagsMarker = ".corestrap-fflags";

        private void ApplyModifications()
        {
            const string LOG_IDENT = "MacBootstrapper::ApplyModifications";

            if (!File.Exists(AppData.ExecutablePath))
                return;

            SetStatus(Strings.Bootstrapper_Status_ApplyingModifications);

            bool changed = ApplyFastFlags();

            // TODO(macos): file mods (sounds, cursors, fonts, avatar background, emoji) are not applied yet.
            // They have to be copied into RobloxPlayer.app/Contents/Resources, which changes Roblox's
            // signed bundle; that path needs testing against Roblox's anti-tamper first.
            if (Directory.Exists(Paths.Modifications)
                && Directory.EnumerateFiles(Paths.Modifications, "*", SearchOption.AllDirectories)
                    .Any(f => !f.StartsWith(Path.Combine(Paths.Modifications, "ClientSettings"), StringComparison.Ordinal)))
            {
                App.Logger.WriteLine(LOG_IDENT, "Mods folder has files, but file mods are not supported on macOS yet; skipping them");
                Frontend.ShowBalloonTip(App.ProjectName, "Mods are not supported on macOS yet, so files in the Modifications folder were skipped. FastFlags still apply.");
            }

            if (changed && MacApp.Settings.Prop.ResignRobloxBundle)
            {
                App.Logger.WriteLine(LOG_IDENT, "Re-signing Roblox bundle (ResignRobloxBundle is on)");
                MacOS.AdHocSignAsync(AppData.BundlePath).GetAwaiter().GetResult();
                MacApp.State.Prop.RobloxBundleResigned = true;
                MacApp.State.Save();
            }
        }

        /// <summary>Copy Corestrap's ClientAppSettings.json into the bundle, or remove the one we placed. Returns true if the bundle changed.</summary>
        private bool ApplyFastFlags()
        {
            const string LOG_IDENT = "MacBootstrapper::ApplyFastFlags";

            string target = Path.Combine(AppData.ClientSettingsDirectory, App.FastFlags.FileName);
            string marker = Path.Combine(AppData.ClientSettingsDirectory, FastFlagsMarker);

            bool useFlags = App.Settings.Prop.UseFastFlagManager && File.Exists(App.FastFlags.FileLocation);

            if (useFlags)
            {
                string desired = File.ReadAllText(App.FastFlags.FileLocation);

                if (File.Exists(target) && File.ReadAllText(target) == desired)
                    return false;

                Directory.CreateDirectory(AppData.ClientSettingsDirectory);
                File.WriteAllText(target, desired);
                File.WriteAllText(marker, "written by Corestrap\n");

                App.Logger.WriteLine(LOG_IDENT, $"Wrote {App.FastFlags.Prop.Count} FastFlags to {target}");
                return true;
            }

            if (File.Exists(marker))
            {
                File.Delete(target);
                File.Delete(marker);
                App.Logger.WriteLine(LOG_IDENT, "Removed FastFlags that Corestrap had applied");
                return true;
            }

            return false;
        }

        // ---------- launch ----------

        private async Task StartRobloxAsync()
        {
            const string LOG_IDENT = "MacBootstrapper::StartRoblox";

            SetStatus(Strings.Bootstrapper_Status_Starting);
            SetProgress(null);

            if (App.Settings.Prop.ConfirmLaunches && (await MacOS.FindProcessesAsync(AppData.ProcessName)).Count > 0)
            {
                var result = Frontend.ShowMessageBox(Strings.Bootstrapper_ConfirmLaunch, System.Windows.MessageBoxImage.Warning, System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxResult.Yes);

                if (result != System.Windows.MessageBoxResult.Yes)
                    return;
            }

            Directory.CreateDirectory(Paths.RobloxLogs);

            string? logFile = null;
            using var logCreated = new ManualResetEventSlim(false);
            using var logWatcher = new FileSystemWatcher(Paths.RobloxLogs, "*.log") { EnableRaisingEvents = true };

            logWatcher.Created += (_, e) =>
            {
                // Roblox for macOS also writes a *_Player_*_CrashHandler_last.log next to the game log
                if (logFile is null
                    && e.Name?.Contains("Player", StringComparison.OrdinalIgnoreCase) != false
                    && e.Name?.Contains("CrashHandler", StringComparison.OrdinalIgnoreCase) != true)
                {
                    logFile = e.FullPath;
                    logCreated.Set();
                }
            };

            var before = (await MacOS.FindProcessesAsync(AppData.ProcessName)).ToHashSet();

            // `open -a <bundle> <url>` hands the roblox-player URL to Roblox through Launch Services,
            // the same way a click on roblox.com would. Without a URL, Roblox opens to its home page.
            var args = new List<string> { "-a", AppData.BundlePath };
            if (!String.IsNullOrEmpty(_launchArgs))
                args.Add(_launchArgs);

            var open = await MacOS.RunAsync(MacOS.Open, args, _cancel.Token);

            if (!open.Success)
            {
                // attempt a reinstall on next launch, like upstream does when the process fails to start
                App.State.Prop.ForceReinstall = true;
                App.State.Save();
                throw new InvalidOperationException($"macOS could not open Roblox: {open.Error.Trim()}");
            }

            // find the PID of the instance we just started
            for (int i = 0; i < 30 && RobloxPid is null; i++)
            {
                var now = await MacOS.FindProcessesAsync(AppData.ProcessName);
                RobloxPid = now.Where(pid => !before.Contains(pid)).Cast<int?>().LastOrDefault();

                if (RobloxPid is null)
                    await Task.Delay(500);
            }

            App.Logger.WriteLine(LOG_IDENT, RobloxPid is null ? "Started Roblox, but could not find its PID" : $"Started Roblox (PID {RobloxPid}), waiting for log file");

            logCreated.Wait(TimeSpan.FromSeconds(15));
            RobloxLogFile = logFile;

            App.Logger.WriteLine(LOG_IDENT, logFile is null ? "Unable to identify log file" : $"Got log file as {logFile}");

            if (RobloxPid is not int robloxPid)
                return;

            var autoclosePids = LaunchCustomIntegrations();

            if (App.Settings.Prop.EnableActivityTracking || autoclosePids.Any())
                StartWatcher(robloxPid, logFile, autoclosePids);
        }

        private static List<int> LaunchCustomIntegrations()
        {
            const string LOG_IDENT = "MacBootstrapper::LaunchCustomIntegrations";

            var autoclosePids = new List<int>();

            foreach (var integration in App.Settings.Prop.CustomIntegrations)
            {
                App.Logger.WriteLine(LOG_IDENT, $"Launching custom integration '{integration.Name}' ({integration.Location} {integration.LaunchArgs})");

                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = integration.Location,
                        Arguments = integration.LaunchArgs.Replace("\r\n", " ").Replace('\n', ' '),
                        WorkingDirectory = Path.GetDirectoryName(integration.Location),
                        // on macOS this goes through `open`, so .app bundles and scripts both work
                        UseShellExecute = integration.Location.EndsWith(".app", StringComparison.OrdinalIgnoreCase)
                    };

                    using var process = Process.Start(psi);

                    if (integration.AutoClose && process is not null)
                        autoclosePids.Add(process.Id);
                }
                catch (Exception ex)
                {
                    App.Logger.WriteLine(LOG_IDENT, $"Failed to launch integration '{integration.Name}': {ex.Message}");
                }
            }

            return autoclosePids;
        }

        /// <summary>Start a detached watcher process for activity tracking and Discord status, so this process can exit.</summary>
        private static void StartWatcher(int robloxPid, string? logFile, List<int> autoclosePids)
        {
            const string LOG_IDENT = "MacBootstrapper::StartWatcher";

            if (FileLock.IsHeld("Bloxstrap-Watcher"))
            {
                App.Logger.WriteLine(LOG_IDENT, "A watcher is already running");
                return;
            }

            var data = new WatcherData { ProcessId = robloxPid, LogFile = logFile, AutoclosePids = autoclosePids };
            string arg = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(data)));

            var psi = new ProcessStartInfo(Paths.Process) { UseShellExecute = false };
            psi.ArgumentList.Add("watcher");
            psi.ArgumentList.Add(arg);

            Process.Start(psi);
            App.Logger.WriteLine(LOG_IDENT, "Started watcher");
        }
    }
}

using System.Reflection;
using System.Security.Cryptography;

using Bloxstrap.AppData;

namespace Bloxstrap
{
    /// <summary>
    /// macOS stand-in for upstream's WPF <c>App</c> class (Bloxstrap/App.xaml.cs).
    /// Linked upstream sources reference <c>App.Logger</c>, <c>App.Settings</c>, <c>App.HttpClient</c>
    /// and friends; this class provides the same members without any WPF dependency.
    /// </summary>
    public static class App
    {
#if QA_BUILD
        public const string ProjectName = "Corestrap-QA";
#else
        public const string ProjectName = "Corestrap";
#endif
        public const string ProjectOwner = "Selvoxel Software";
        public const string ProjectRepository = "selvoxel/corestrap";

        /// <summary>Repository that publishes the macOS builds of this fork.</summary>
        public const string MacProjectRepository = "neccrr/corestrap-macos";

        /// <summary>Bundle identifier of Corestrap.app. Also used for Launch Services registration.</summary>
        public const string BundleIdentifier = "app.corestrap.macos";

        public const string RobloxPlayerAppName = "RobloxPlayer";
        public const string RobloxStudioAppName = "RobloxStudio";

        public static LaunchSettings LaunchSettings { get; set; } = null!;

        public static BuildMetadataAttribute? BuildMetadata = Assembly.GetExecutingAssembly().GetCustomAttribute<BuildMetadataAttribute>();

        public static string Version = Assembly.GetExecutingAssembly().GetName().Version!.ToString()[..^2];

        public static bool IsActionBuild => !String.IsNullOrEmpty(BuildMetadata?.CommitRef);

        public static bool IsProductionBuild => IsActionBuild && BuildMetadata!.CommitRef.StartsWith("tag", StringComparison.Ordinal);

        public static bool IsPlayerInstalled => PlayerState.IsSaved && !String.IsNullOrEmpty(PlayerState.Prop.VersionGuid);

        public static bool IsStudioInstalled => StudioState.IsSaved && !String.IsNullOrEmpty(StudioState.Prop.VersionGuid);

        public static readonly MD5 MD5Provider = MD5.Create();

        public static readonly Logger Logger = new();

        public static readonly JsonManager<Settings> Settings = new();

        public static readonly JsonManager<State> State = new();

        public static readonly LazyJsonManager<DistributionState> PlayerState = new(nameof(PlayerState));

        public static readonly LazyJsonManager<DistributionState> StudioState = new(nameof(StudioState));

        public static readonly FastFlagManager FastFlags = new();

        public static readonly HttpClient HttpClient = new(
            new HttpClientLoggingHandler(
                new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }
            )
        );

        public static string WebUrl => "services.corestrap.app";

        static App()
        {
            // after every field above is initialized: LaunchSettings logs through App.Logger
            LaunchSettings = new(Array.Empty<string>());

            HttpClient.Timeout = TimeSpan.FromSeconds(30);
            HttpClient.DefaultRequestHeaders.Add("User-Agent", $"{ProjectName}-macOS/{Version}");
        }

        public static void Terminate(ErrorCode exitCode = ErrorCode.ERROR_SUCCESS)
        {
            int exitCodeNum = (int)exitCode;
            Logger.WriteLine("App::Terminate", $"Terminating with exit code {exitCodeNum} ({exitCode})");
            Environment.Exit(exitCodeNum);
        }

        public static void SoftTerminate(ErrorCode exitCode = ErrorCode.ERROR_SUCCESS) => Terminate(exitCode);

        public static void FinalizeExceptionHandling(Exception ex, bool log = true)
        {
            if (log)
                Logger.WriteException("App::FinalizeExceptionHandling", ex);

            Frontend.ShowExceptionDialog(ex);

            Terminate(ErrorCode.ERROR_INSTALL_FAILURE);
        }

        public static async Task<GithubRelease?> GetLatestRelease()
        {
            const string LOG_IDENT = "App::GetLatestRelease";

            try
            {
                var releaseInfo = await Http.GetJson<GithubRelease>($"https://api.github.com/repos/{MacProjectRepository}/releases/latest");

                if (releaseInfo is null || releaseInfo.Assets is null)
                {
                    Logger.WriteLine(LOG_IDENT, "Encountered invalid data");
                    return null;
                }

                return releaseInfo;
            }
            catch (Exception ex)
            {
                Logger.WriteException(LOG_IDENT, ex);
            }

            return null;
        }

        // Upstream reports usage stats and crash logs to services.corestrap.app.
        // TODO(macos): this fork is not an official Corestrap build, so it does not report to
        // upstream's analytics endpoint. Wire this up if the fork gets its own endpoint.
        public static void SendStat(string key, string value) =>
            Logger.WriteLine("App::SendStat", $"Not sending stat {key}={value} (analytics are disabled on macOS builds)");

        public static void SendLog() { }
    }
}

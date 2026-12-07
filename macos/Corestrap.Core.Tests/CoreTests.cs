using Bloxstrap;
using Bloxstrap.AppData;
using Bloxstrap.Roblox;
using Bloxstrap.Utility;
using Xunit;

namespace Corestrap.Core.Tests
{
    // These run on any OS (CI runs them on macOS and Linux); macOS-only behaviour is covered by the smoke test in ci-macos.yml.
    [Collection("paths")]
    public class PathsTests : IDisposable
    {
        private readonly string _home = Path.Combine(Path.GetTempPath(), "corestrap-tests-" + Guid.NewGuid().ToString("N"));

        public PathsTests()
        {
            Paths.Home = _home;
            Paths.Initialize();
        }

        public void Dispose() => Directory.Delete(_home, true);

        [Fact]
        public void UsesStandardMacFolders()
        {
            Assert.Equal(Path.Combine(_home, "Library", "Application Support", "corestrap"), Paths.Base);
            Assert.Equal(Path.Combine(_home, "Library", "Caches", "corestrap", "Downloads"), Paths.Downloads);
            Assert.Equal(Path.Combine(_home, "Library", "Logs", "corestrap"), Paths.Logs);
            Assert.Equal(Path.Combine(_home, "Library", "Logs", "Roblox"), Paths.RobloxLogs);
        }

        [Fact]
        public void UpstreamLoggerFolderPointsAtLibraryLogs()
        {
            var link = new DirectoryInfo(Path.Combine(Paths.Base, "Logs"));
            Assert.Equal(Paths.Logs, link.LinkTarget);
        }

        [Fact]
        public void NoBackslashesInPaths()
        {
            Assert.DoesNotContain('\\', Paths.CustomFont);
            Assert.DoesNotContain('\\', Paths.Versions);
        }

        [Fact]
        public void PlayerBundleLayout()
        {
            var player = new RobloxPlayerData();
            string dir = player.GetDirectory("version-abc");

            Assert.Equal(Path.Combine(dir, "RobloxPlayer.app"), player.GetBundlePath("version-abc"));
            Assert.Equal("MacPlayer", player.BinaryType);
        }

        [Fact]
        public void FileLockIsExclusiveAndRecordsPid()
        {
            using var first = new FileLock("test-lock");
            Assert.True(first.TryAcquire());
            Assert.Equal(Environment.ProcessId, FileLock.GetHolderPid("test-lock"));

            // flock locks are per open file description, so a second handle in the same process conflicts too
            using var second = new FileLock("test-lock");
            Assert.False(second.TryAcquire());

            first.Release();
            Assert.True(second.TryAcquire());
        }
    }

    public class DeploymentTests
    {
        [Fact]
        public void ProductionArm64Url()
        {
            var urls = MacDeployment.GetZipCandidates("https://setup.rbxcdn.com", "production", "version-123", "RobloxPlayer.zip", arm64: true).ToList();
            Assert.Equal(new[] { "https://setup.rbxcdn.com/mac/arm64/version-123-RobloxPlayer.zip" }, urls);
        }

        [Fact]
        public void ProductionIntelUrl()
        {
            var urls = MacDeployment.GetZipCandidates("https://setup.rbxcdn.com", "production", "version-123", "RobloxPlayer.zip", arm64: false).ToList();
            Assert.Equal(new[] { "https://setup.rbxcdn.com/mac/version-123-RobloxPlayer.zip" }, urls);
        }

        [Fact]
        public void ChannelUrlsTriedFirst()
        {
            var urls = MacDeployment.GetZipCandidates("https://setup.rbxcdn.com", "ZBeta", "version-123", "RobloxPlayer.zip", arm64: false).ToList();
            Assert.Equal("https://setup.rbxcdn.com/channel/zbeta/mac/version-123-RobloxPlayer.zip", urls[0]);
            Assert.Equal("https://setup.rbxcdn.com/channel/common/mac/version-123-RobloxPlayer.zip", urls[1]);
            Assert.Equal("https://setup.rbxcdn.com/mac/version-123-RobloxPlayer.zip", urls[2]);
        }

        [Theory]
        [InlineData(true, false, new[] { true, false })]
        [InlineData(true, true, new[] { false })]
        [InlineData(false, false, new[] { false })]
        public void ArchitecturePreference(bool appleSilicon, bool forceIntel, bool[] expected) =>
            Assert.Equal(expected, MacDeployment.GetArchitecturePreference(appleSilicon, forceIntel));
    }

    public class UpstreamCompatibilityTests
    {
        [Fact]
        public void LaunchSettingsParsesRobloxUri()
        {
            var settings = new LaunchSettings(new[] { "roblox-player:1+launchmode:play+channel:zbeta" });
            Assert.Equal(Bloxstrap.Enums.LaunchMode.Player, settings.RobloxLaunchMode);
        }

        [Fact]
        public void LocalizedStringsLoad() =>
            Assert.False(String.IsNullOrEmpty(Bloxstrap.Resources.Strings.Bootstrapper_Status_Connecting));
    }

    public class MacSettingsTests
    {
        [Fact]
        public void KeepAppOpenDefaultsOnForExistingSettingsFiles()
        {
            // a MacSettings.json written before the option existed
            var settings = System.Text.Json.JsonSerializer.Deserialize<Bloxstrap.Models.Persistable.MacSettings>("{\"ResignRobloxBundle\":false,\"ForceIntelRoblox\":false}");
            Assert.True(settings!.KeepAppOpen);
        }
    }
}

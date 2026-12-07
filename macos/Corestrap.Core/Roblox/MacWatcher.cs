using Bloxstrap.Integrations;

namespace Bloxstrap.Roblox
{
    /// <summary>
    /// macOS version of upstream Watcher.cs: follows Roblox's log for activity tracking and
    /// Discord Rich Presence until Roblox exits, then closes auto-close integrations.
    /// TODO(macos): upstream also shows a tray icon (NotifyIconWrapper) with server details; that
    /// becomes an NSStatusBar menu bar item with the Avalonia UI in phase 2.
    /// </summary>
    public sealed class MacWatcher : IDisposable
    {
        private readonly InterProcessLock _lock = new("Watcher");
        private readonly WatcherData _data;

        public ActivityWatcher? ActivityWatcher { get; }

        public DiscordRichPresence? RichPresence { get; }

        public MacWatcher(string encodedData)
        {
            _data = JsonSerializer.Deserialize<WatcherData>(Encoding.UTF8.GetString(Convert.FromBase64String(encodedData)))
                ?? throw new ArgumentException("Watcher data is invalid");

            if (!_lock.IsAcquired)
                return;

            if (App.Settings.Prop.EnableActivityTracking)
            {
                ActivityWatcher = new(_data.LogFile);

                if (App.Settings.Prop.UseDiscordRichPresence)
                    RichPresence = new(ActivityWatcher);
            }
        }

        public async Task RunAsync()
        {
            const string LOG_IDENT = "MacWatcher::Run";

            if (!_lock.IsAcquired)
            {
                App.Logger.WriteLine(LOG_IDENT, "Watcher instance already exists");
                return;
            }

            ActivityWatcher?.Start();

            while (IsRunning(_data.ProcessId))
                await Task.Delay(1000);

            App.Logger.WriteLine(LOG_IDENT, "Roblox has exited");

            foreach (int pid in _data.AutoclosePids ?? new())
            {
                try
                {
                    using var process = Process.GetProcessById(pid);
                    if (!process.HasExited)
                        process.Kill(); // SIGKILL; integrations get no graceful shutdown on Windows either (CloseMainWindow is a no-op for most)
                }
                catch (ArgumentException) { /* already gone */ }
            }
        }

        private static bool IsRunning(int pid)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                return !process.HasExited;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        public void Dispose()
        {
            RichPresence?.Dispose();
            ActivityWatcher?.Dispose();
            _lock.Dispose();
        }
    }
}

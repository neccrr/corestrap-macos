using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

using Bloxstrap;
using Bloxstrap.Enums;
using Bloxstrap.Platform;
using Bloxstrap.Roblox;
using Bloxstrap.UI;

namespace Bloxstrap.Cli
{
    public static class CommandLine
    {
        private const string Usage = """
            Corestrap for macOS

            usage: corestrap [command] [options]

              play [roblox-player:...]   Update Roblox if needed and launch it (default command)
              install                    Install or update Roblox without launching it
              register                   Make Corestrap open roblox-player:// links
              flags                      List FastFlags
              flags set <name> <value>   Set a FastFlag
              flags remove <name>        Remove a FastFlag
              flags clear                Remove all FastFlags
              status                     Show installed version, folders and link handler
              open <data|logs|mods>      Open a Corestrap folder in Finder
              uninstall [--keep-data]    Give roblox-player links back to Roblox and delete Corestrap's data
              studio                     (not supported on macOS yet)

            options:
              --channel <name>           Use a Roblox channel instead of production
              --version <version-hash>   Install a specific Roblox version
              --force                    Reinstall Roblox even if it is up to date
              --launcher                 Machine-readable progress for Corestrap.app (internal)

            Upstream-style arguments (roblox-player:... URIs, -player, -channel, -force, -nolaunch) also work.
            """;

        public static readonly HashSet<string> CommandNames = new(StringComparer.OrdinalIgnoreCase) { "play", "install", "register", "flags", "status", "open", "uninstall", "watcher", "studio", "help", "--help", "-h" };

        public static async Task<int> RunAsync(string[] args)
        {
            var options = Options.Parse(args);

            if (options.Help)
            {
                Console.WriteLine(Usage);
                return 0;
            }

            if (options.Launcher || Environment.GetEnvironmentVariable("CORESTRAP_LAUNCHER") == "1")
                Frontend.UI = new MachineUserInterface();

            try
            {
                MacApp.Initialize(options.UpstreamArgs.ToArray());
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Could not initialize Corestrap: {ex.Message}");
                return 1;
            }

            try
            {
                return options.Command switch
                {
                    "play" => await PlayAsync(options, noLaunch: false),
                    "install" => await PlayAsync(options, noLaunch: true),
                    "register" => await RegisterAsync(),
                    "flags" => Flags(options.Rest),
                    "status" => Status(),
                    "open" => OpenFolder(options.Rest),
                    "uninstall" => await UninstallAsync(options.Rest.Contains("--keep-data")),
                    "watcher" => await WatcherAsync(options.Rest),
                    "studio" => Fail("Roblox Studio is not supported by Corestrap for macOS yet. Open Roblox Studio directly for now."),
                    _ => Fail($"Unknown command '{options.Command}'.\n\n{Usage}")
                };
            }
            catch (OperationCanceledException)
            {
                App.Logger.WriteLine("Program::Main", "Cancelled");
                return 130;
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("Program::Main", ex);
                string message = ex is System.Net.Http.HttpRequestException && !ex.Message.StartsWith("Could not")
                    ? $"Could not reach Roblox's servers. Check your internet connection and try again.\n\n{ex.Message}"
                    : ex.Message;
                Frontend.ShowMessageBox($"{message}\n\nLog file: {App.Logger.FileLocation}", System.Windows.MessageBoxImage.Error);
                return 1;
            }
        }

        private static int Fail(string message)
        {
            Frontend.ShowMessageBox(message, System.Windows.MessageBoxImage.Error);
            return 2;
        }

        private static async Task<int> PlayAsync(Options options, bool noLaunch)
        {
            string uri = options.RobloxUri ?? "";

            var bootstrapper = new MacBootstrapper(LaunchMode.Player, uri)
            {
                NoLaunch = noLaunch || options.NoLaunch,
                Force = options.Force,
                ChannelOverride = options.Channel,
                VersionOverride = options.Version
            };

            // SIGINT / SIGTERM (Ctrl+C, or the launcher window being closed) cancel cleanly, like the
            // Cancel button upstream; partial downloads are left as .part files and resumed next time.
            using var sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, ctx => { ctx.Cancel = true; bootstrapper.Cancel(); });
            using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, ctx => { ctx.Cancel = true; bootstrapper.Cancel(); });

            await bootstrapper.RunAsync();

            if (!(Frontend.UI is MachineUserInterface))
            {
                Console.WriteLine(bootstrapper.NoLaunch
                    ? $"Roblox {App.PlayerState.Prop.VersionGuid} is installed."
                    : $"Roblox started{(bootstrapper.RobloxPid is int pid ? $" (PID {pid})" : "")}.");
            }

            return 0;
        }

        private static async Task<int> RegisterAsync()
        {
            if (Paths.AppBundle is null)
                return Fail("Run this from inside Corestrap.app (Corestrap.app/Contents/MacOS/corestrap-cli register) so macOS knows which app to open.");

            await UrlHandlers.EnsureRegisteredAsync();

            foreach (string scheme in UrlHandlers.PlayerSchemes)
                Console.WriteLine($"{scheme}: {MacOS.GetDefaultUrlHandler(scheme) ?? "(none)"}");

            return 0;
        }

        private static int Flags(IReadOnlyList<string> rest)
        {
            var flags = App.FastFlags;

            switch (rest.ElementAtOrDefault(0))
            {
                case null:
                case "list":
                    if (flags.Prop.Count == 0)
                        Console.WriteLine("No FastFlags set.");
                    foreach (var pair in flags.Prop.OrderBy(x => x.Key))
                        Console.WriteLine($"{pair.Key} = {pair.Value}");
                    Console.WriteLine($"\nFile: {flags.FileLocation}");
                    return 0;

                case "set" when rest.Count == 3:
                    flags.SetValue(rest[1], rest[2]);
                    break;

                case "remove" when rest.Count == 2:
                    flags.SetValue(rest[1], null);
                    break;

                case "clear":
                    flags.Prop.Clear();
                    break;

                default:
                    return Fail("usage: corestrap flags [list | set <name> <value> | remove <name> | clear]");
            }

            flags.Save();
            Console.WriteLine("Saved. FastFlags apply the next time Roblox starts through Corestrap.");
            Console.WriteLine("Note: Roblox only honours FastFlags on its client allowlist.");
            return 0;
        }

        private static int Status()
        {
            var player = new Bloxstrap.AppData.RobloxPlayerData();

            Console.WriteLine($"Corestrap {App.Version} ({RuntimeInformation.ProcessArchitecture}{(MacOS.IsRunningUnderRosetta ? ", Rosetta 2" : "")})");
            Console.WriteLine($"Apple Silicon:   {MacOS.IsAppleSilicon}");
            Console.WriteLine($"Roblox version:  {(App.IsPlayerInstalled ? App.PlayerState.Prop.VersionGuid : "not installed")}");
            Console.WriteLine($"Roblox app:      {(File.Exists(player.ExecutablePath) ? player.BundlePath : "-")}");
            Console.WriteLine($"Data:            {Paths.Base}");
            Console.WriteLine($"Cache:           {Paths.Caches}");
            Console.WriteLine($"Logs:            {Paths.Logs}");
            Console.WriteLine($"App bundle:      {Paths.AppBundle ?? "(not running from Corestrap.app)"}");

            foreach (string scheme in UrlHandlers.PlayerSchemes)
                Console.WriteLine($"{scheme + ":",-17}{MacOS.GetDefaultUrlHandler(scheme) ?? "(unknown)"}");

            return 0;
        }

        private static int OpenFolder(IReadOnlyList<string> rest)
        {
            string? folder = rest.ElementAtOrDefault(0) switch
            {
                "data" or null => Paths.Base,
                "logs" => Paths.Logs,
                "mods" => Paths.Modifications,
                _ => null
            };

            if (folder is null)
                return Fail("usage: corestrap open <data|logs|mods>");

            Directory.CreateDirectory(folder);
            MacOS.OpenPath(folder);
            return 0;
        }

        private static async Task<int> UninstallAsync(bool keepData)
        {
            await MacUninstaller.UninstallAsync(keepData);
            Console.WriteLine(keepData
                ? "Removed Roblox versions and gave roblox-player links back. Settings were kept."
                : "Removed Corestrap's data and gave roblox-player links back. Move Corestrap.app to the Trash to finish.");
            return 0;
        }

        private static async Task<int> WatcherAsync(IReadOnlyList<string> rest)
        {
            if (rest.Count == 0)
                return Fail("watcher data missing");

            using var watcher = new MacWatcher(rest[0]);
            await watcher.RunAsync();
            return 0;
        }
    }

    public sealed class Options
    {
        public string Command { get; private set; } = "play";
        public string? RobloxUri { get; private set; }
        public string? Channel { get; private set; }
        public string? Version { get; private set; }
        public bool Force { get; private set; }
        public bool NoLaunch { get; private set; }
        public bool Launcher { get; private set; }
        public bool Help { get; private set; }

        /// <summary>Positional arguments after the command.</summary>
        public List<string> Rest { get; } = new();

        /// <summary>Arguments in upstream form, for the shared LaunchSettings parser.</summary>
        public List<string> UpstreamArgs { get; } = new();

        private static readonly HashSet<string> Commands = new() { "play", "install", "register", "flags", "status", "open", "uninstall", "watcher", "studio" };

        public static Options Parse(string[] args)
        {
            var o = new Options();
            bool commandSeen = false;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                string lower = arg.ToLowerInvariant();

                if (lower.StartsWith("roblox-player:") || lower.StartsWith("roblox:"))
                {
                    o.RobloxUri = arg;
                    o.UpstreamArgs.Insert(0, arg);
                    continue;
                }

                switch (lower)
                {
                    case "-h" or "--help" or "help":
                        o.Help = true;
                        continue;
                    case "--launcher":
                        o.Launcher = true;
                        continue;
                    case "--channel" or "-channel" when i + 1 < args.Length:
                        o.Channel = args[++i];
                        o.UpstreamArgs.AddRange(new[] { "-channel", o.Channel });
                        continue;
                    case "--version" or "-version" when i + 1 < args.Length:
                        o.Version = args[++i];
                        continue;
                    case "--force" or "-force":
                        o.Force = true;
                        o.UpstreamArgs.Add("-force");
                        continue;
                    case "-nolaunch":
                        o.NoLaunch = true;
                        o.UpstreamArgs.Add("-nolaunch");
                        continue;
                    case "-player":
                        commandSeen = true;
                        o.Command = "play";
                        continue;
                    case "-studio":
                        commandSeen = true;
                        o.Command = "studio";
                        continue;
                    case "-uninstall":
                        commandSeen = true;
                        o.Command = "uninstall";
                        continue;
                    case "-watcher":
                        commandSeen = true;
                        o.Command = "watcher";
                        continue;
                }

                if (!commandSeen && Commands.Contains(lower))
                {
                    o.Command = lower;
                    commandSeen = true;
                    continue;
                }

                if (!commandSeen && arg.StartsWith('-') == false && i == 0)
                {
                    o.Command = lower; // unknown command, reported by Main
                    commandSeen = true;
                    continue;
                }

                o.Rest.Add(arg);
            }

            return o;
        }
    }
}

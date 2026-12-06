namespace Bloxstrap
{
    /// <summary>
    /// macOS version of upstream Paths.cs.
    ///
    ///   Config / data      ~/Library/Application Support/corestrap   (Settings.json, State.json, Versions, Modifications)
    ///   Cache / downloads  ~/Library/Caches/corestrap
    ///   Logs               ~/Library/Logs/corestrap
    ///
    /// Member names match upstream so linked sources keep working.
    /// </summary>
    public static class Paths
    {
        public const string FolderName = "corestrap";

        /// <summary>Overridable for tests; defaults to the user's home folder.</summary>
        public static string Home { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        public static string Library => Path.Combine(Home, "Library");

        public static string ApplicationSupport => Path.Combine(Library, "Application Support", FolderName);
        public static string Caches => Path.Combine(Library, "Caches", FolderName);
        public static string LibraryLogs => Path.Combine(Library, "Logs", FolderName);

        /// <summary>Where Roblox for macOS writes its client logs.</summary>
        public static string RobloxLogs => Path.Combine(Library, "Logs", "Roblox");

        public static string Temp => Path.Combine(Caches, "Temp");
        public static string UserProfile => Home;
        public static string LocalAppData => Library; // kept for linked code; prefer the explicit folders above
        public static string Desktop => Path.Combine(Home, "Desktop");
        public static string Applications => Path.Combine(Home, "Applications");

        public static string Process => Environment.ProcessPath!;

        public static string TempUpdates => Path.Combine(Temp, "Updates");
        public static string TempLogs => Path.Combine(Temp, "Logs");

        public static string Base { get; private set; } = "";
        public static string Downloads { get; private set; } = "";
        public static string Logs { get; private set; } = "";
        public static string Integrations { get; private set; } = "";
        public static string Versions { get; private set; } = "";
        public static string Modifications { get; private set; } = "";
        public static string CustomThemes { get; private set; } = "";
        public static string Locks { get; private set; } = "";

        /// <summary>The Corestrap.app bundle this process runs from, or null when run outside a bundle (dotnet run, tests).</summary>
        public static string? AppBundle
        {
            get
            {
                // .../Corestrap.app/Contents/MacOS/<exe>
                string? dir = Path.GetDirectoryName(Process);
                for (int i = 0; i < 3 && dir is not null; i++)
                {
                    if (dir.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                        return dir;
                    dir = Path.GetDirectoryName(dir);
                }
                return null;
            }
        }

        public static string Application => Process;

        public static string CustomFont => Path.Combine(Modifications, "content", "fonts", "CustomFont.ttf");

        public static bool Initialized => !String.IsNullOrEmpty(Base);

        public static void Initialize() => Initialize(ApplicationSupport);

        public static void Initialize(string baseDirectory)
        {
            Base = baseDirectory;
            Downloads = Path.Combine(Caches, "Downloads");
            Logs = LibraryLogs;
            Integrations = Path.Combine(Base, "Integrations");
            Versions = Path.Combine(Base, "Versions");
            Modifications = Path.Combine(Base, "Modifications");
            CustomThemes = Path.Combine(Base, "CustomThemes");
            Locks = Path.Combine(Base, "Locks");

            Directory.CreateDirectory(Base);
            Directory.CreateDirectory(Downloads);
            Directory.CreateDirectory(Logs);
            Directory.CreateDirectory(Locks);

            // Upstream's Logger writes to "<Base>/Logs". Point that at ~/Library/Logs/corestrap
            // with a symlink, so logs land where macOS users (and Console.app) expect them
            // without changing upstream code.
            string baseLogs = Path.Combine(Base, "Logs");
            if (!Directory.Exists(baseLogs) && !File.Exists(baseLogs))
            {
                try { Directory.CreateSymbolicLink(baseLogs, Logs); }
                catch (IOException) { /* another process won the race */ }
            }
        }
    }
}

namespace Bloxstrap
{
    /// <summary>macOS-only persisted state, alongside the upstream managers on <see cref="App"/>.</summary>
    public static class MacApp
    {
        public static readonly JsonManager<MacState> State = new();

        public static readonly JsonManager<MacSettings> Settings = new();

        /// <summary>Initialize paths, logging, culture and load all persisted state.</summary>
        public static void Initialize(string[] args, bool useTempLogDir = false)
        {
            Paths.Initialize();

            App.Logger.Initialize(useTempLogDir);
            App.Logger.WriteLine("MacApp::Initialize", $"{App.ProjectName} {App.Version} for macOS, {Environment.OSVersion}, {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");

            App.Settings.Load(false);
            App.State.Load(false);
            App.FastFlags.Load(false);
            State.Load(false);
            Settings.Load(false);

            // first run: write defaults so users can find and edit them
            if (!App.Settings.IsSaved) App.Settings.Save();
            if (!Settings.IsSaved) Settings.Save();

            Locale.Set(App.Settings.Prop.Locale);

            App.LaunchSettings = new LaunchSettings(args);
        }
    }
}

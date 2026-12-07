using Avalonia;
using Avalonia.Media;
using Bloxstrap;
using Bloxstrap.Cli;

namespace CorestrapMac;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // command line, e.g. `Corestrap.app/Contents/MacOS/corestrap-cli status` (the wrapper passes --cli)
        if (args.Length > 0 && (args[0] == "--cli" || args[0] == "watcher"))
        {
            string[] cliArgs = args[0] == "--cli" ? args[1..] : args;
            return CommandLine.RunAsync(cliArgs).GetAwaiter().GetResult();
        }

        MacApp.Initialize(args);

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
    }

    // also used by the designer and the headless UI tests
    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<CorestrapApplication>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new MacOSPlatformOptions { DisableDefaultApplicationMenuItems = false })
            .LogToTrace();

        // San Francisco, the macOS system font, instead of the bundled Inter
        if (OperatingSystem.IsMacOS())
            builder = builder.With(new FontManagerOptions { DefaultFamilyName = ".AppleSystemUIFont" });

        return builder;
    }
}

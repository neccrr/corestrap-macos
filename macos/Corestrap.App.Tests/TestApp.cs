using Avalonia;
using Avalonia.Headless;

using Bloxstrap;

using CorestrapMac;

[assembly: AvaloniaTestApplication(typeof(Corestrap.App.Tests.TestApp))]

namespace Corestrap.App.Tests;

public static class TestApp
{
    public static readonly string Home = Path.Combine(Path.GetTempPath(), "corestrap-ui-tests-" + Guid.NewGuid().ToString("N"));

    /// <summary>Where window screenshots go (CI uploads them). Override with CORESTRAP_SCREENSHOTS.</summary>
    public static readonly string Screenshots = Environment.GetEnvironmentVariable("CORESTRAP_SCREENSHOTS")
        ?? Path.Combine(AppContext.BaseDirectory, "screenshots");

    public static AppBuilder BuildAvaloniaApp()
    {
        Paths.Home = Home;
        MacApp.Initialize(Array.Empty<string>(), useTempLogDir: true);
        CorestrapApplication.SuppressStartupFlow = true;
        Directory.CreateDirectory(Screenshots);

        return AppBuilder.Configure<CorestrapApplication>()
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }
}

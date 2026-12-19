using Avalonia;
using Avalonia.Headless;

[assembly: AvaloniaTestApplication(typeof(Hammock.App.Tests.TestApp))]

namespace Hammock.App.Tests;

/// <summary>Runs the real Hammock app on Avalonia's headless platform: no screen needed, works in CI.</summary>
public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

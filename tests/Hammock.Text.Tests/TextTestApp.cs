using Avalonia;
using Avalonia.Headless;

[assembly: AvaloniaTestApplication(typeof(Hammock.Text.Tests.TextTestApp))]

namespace Hammock.Text.Tests;

/// <summary>
/// Avalonia without a screen, but with Skia's real font handling (not the headless stand-in fonts), which is what
/// the text engine needs and what the app runs on.
/// </summary>
public static class TextTestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<Application>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

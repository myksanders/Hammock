using Avalonia;
using Avalonia.Threading;
using Velopack;

namespace Hammock.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // A crash the app can't show (it may happen before any window exists) is written to crash.log in
        // Hammock's settings folder, so it can be reported instead of the app just vanishing.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => CrashLog.Write(e.ExceptionObject);
        try
        {
            // First of all: when the installer or an update started Hammock only to do its part (shortcuts,
            // clean-up, applying an update), Velopack does it and may quit before any window opens. It must be
            // here, in Main itself: the packaging tool checks for this call (ADR 0024). Does nothing for a copy
            // that wasn't installed. Everything else about updates lives in Hammock.Services.Updates.
            VelopackApp.Build().SetArgs(args).Run();

            var builder = BuildAvaloniaApp();
            builder.AfterSetup(_ => Dispatcher.UIThread.UnhandledException += (_, e) => CrashLog.Write(e.Exception));
            return builder.StartWithClassicDesktopLifetime(args);
        }
        catch (Exception e)
        {
            CrashLog.Write(e);
            throw;
        }
    }

    // Also used by the headless UI tests and Avalonia's designer.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}

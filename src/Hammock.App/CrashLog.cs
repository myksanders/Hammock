using System.Globalization;

namespace Hammock.App;

/// <summary>
/// Appends crashes to crash.log in Hammock's settings folder (e.g. %APPDATA%\Hammock\crash.log), for
/// reporting. It holds the error and where in the code it happened; no project content.
/// </summary>
internal static class CrashLog
{
    public static string File => App.SettingsFile("crash.log");

    public static void Write(object? error)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            var entry = string.Create(CultureInfo.InvariantCulture,
                $"--- {DateTimeOffset.Now:u} Hammock {typeof(CrashLog).Assembly.GetName().Version} on {Environment.OSVersion}{Environment.NewLine}{error}{Environment.NewLine}");
            System.IO.File.AppendAllText(File, entry);
        }
        catch (IOException)
        {
            // Nowhere to write: nothing more can be done while crashing.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

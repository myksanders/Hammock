using System.Diagnostics;
using System.Globalization;

namespace Hammock.Spikes.Canvas;

/// <summary>
/// A timestamped progress log, written to the results folder as the run goes, so a run that stalls or
/// crashes still says how far it got.
/// </summary>
public static class RunLog
{
    private static readonly Lock Gate = new();
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static string? _path;

    public static void Start(string path)
    {
        _path = path;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
    }

    public static void Write(string message)
    {
        var line = string.Create(CultureInfo.InvariantCulture, $"{Clock.Elapsed.TotalSeconds,8:0.000}s  [{Environment.CurrentManagedThreadId,3}] {message}");
        lock (Gate)
        {
            Console.WriteLine(line);
            if (_path is not null)
            {
                File.AppendAllText(_path, line + Environment.NewLine);
            }
        }
    }
}

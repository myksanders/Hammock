using System.Globalization;
using System.Reflection;
using Xunit.v3;

[assembly: Hammock.Tests.Shared.TestProgress]

namespace Hammock.Tests.Shared;

/// <summary>
/// Writes a line as each test starts and ends, to <c>&lt;HAMMOCK_TEST_PROGRESS&gt;/&lt;test assembly&gt;.log</c>, when that
/// variable names a folder. If the test process crashes (a native fault takes it down with no failing test), the last
/// tests started without an end are the ones that were running. Each line goes straight to the file, so a crash loses
/// none. With <c>HAMMOCK_TEST_COLLECT=1</c>, garbage is collected and finalizers run after every test, so anything
/// left to a finalizer that is still in use shows up at once, near the test that left it.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
internal sealed class TestProgressAttribute : BeforeAfterTestAttribute
{
    private static readonly Lock Gate = new();
    private static readonly StreamWriter? Log = Open();
    private static readonly bool Collect = Environment.GetEnvironmentVariable("HAMMOCK_TEST_COLLECT") == "1";

    public override void Before(MethodInfo methodUnderTest, IXunitTest test) => Write("start", test);

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        if (Collect)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        Write("end", test);
    }

    private static void Write(string what, IXunitTest test)
    {
        if (Log is null)
        {
            return;
        }

        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"{DateTime.UtcNow:HH:mm:ss.fff} {what} [thread {Environment.CurrentManagedThreadId}] {test.TestDisplayName}");
        lock (Gate)
        {
            Log.WriteLine(line);
        }
    }

    private static StreamWriter? Open()
    {
        if (Environment.GetEnvironmentVariable("HAMMOCK_TEST_PROGRESS") is not { Length: > 0 } folder)
        {
            return null;
        }

        Directory.CreateDirectory(folder);
        var name = Assembly.GetExecutingAssembly().GetName().Name;
        var stream = new FileStream(Path.Combine(folder, $"{name}.log"), FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        return new StreamWriter(stream) { AutoFlush = true };
    }
}

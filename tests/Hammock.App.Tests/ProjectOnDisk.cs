using Hammock.Model.Tests.Editing;
using Hammock.Persistence;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

internal static class ProjectOnDisk
{
    /// <summary>Saves the sample game (six fields, one set) in a new folder and returns its path.</summary>
    public static string Sample(TempFolder temp, int cards = 3)
    {
        var path = temp.Sub("game-" + Guid.NewGuid().ToString("N")[..6]);
        ProjectFolder.Create(path, new Sample(cards).Document.Current);
        return path;
    }
}

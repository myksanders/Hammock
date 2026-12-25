using Hammock.Persistence;
using Hammock.Services.Looks;

namespace Hammock.Services.Layouts;

/// <summary>
/// A layout the New template window offers. <see cref="IsOwn"/> is false for the ones that come with Hammock; <see cref="File"/>
/// is where one of the person's own is kept (null when the library has no folder).
/// </summary>
public sealed record SavedLayout(StartingLayout Layout, bool IsOwn, string? File);

/// <summary>
/// The starting layouts every project can use (ADR 0056): Hammock's own, which come with the app, and the person's, one
/// <see cref="LayoutFile"/> each in a folder in the settings folder, as their look recipes are. Without a folder (tests) it
/// keeps them in memory. A file in the folder that doesn't read is left alone and counted in <see cref="Unreadable"/>, never deleted.
/// </summary>
public sealed class LayoutLibrary
{
    private readonly string? _folder;
    private readonly List<SavedLayout> _memory = [];
    private readonly Lazy<IReadOnlyList<SavedLayout>> _shipped;

    /// <param name="folder">Where the person's own layouts are kept, or null to keep them in memory.</param>
    /// <param name="shipped">The content of the layout files that come with Hammock, in the order to offer them.</param>
    public LayoutLibrary(string? folder, Func<IEnumerable<byte[]>>? shipped = null)
    {
        if (folder is not null && !Path.IsPathFullyQualified(folder))
        {
            throw new ArgumentException("The layouts folder needs a full path.", nameof(folder));
        }

        _folder = folder;
        _shipped = new(() => [.. (shipped?.Invoke() ?? []).Select(b => new SavedLayout(StartingLayout.Read(b), IsOwn: false, File: null))]);
    }

    /// <summary>The extension layout files have, dot included.</summary>
    public const string Extension = LayoutFile.Extension;

    /// <summary>How many files in the folder didn't read as layouts at the last <see cref="Own"/>.</summary>
    public int Unreadable { get; private set; }

    /// <summary>The layouts that come with Hammock.</summary>
    public IReadOnlyList<SavedLayout> Shipped => _shipped.Value;

    /// <summary>The person's own layouts, by name.</summary>
    public IReadOnlyList<SavedLayout> Own()
    {
        Unreadable = 0;
        var found = new List<SavedLayout>(_memory);
        if (_folder is not null && Directory.Exists(_folder))
        {
            foreach (var file in Directory.EnumerateFiles(_folder, "*" + Extension))
            {
                try
                {
                    found.Add(new SavedLayout(Load(file), IsOwn: true, file));
                }
                catch (LayoutUnreadableException)
                {
                    Unreadable++;
                }
            }
        }

        return [.. found.OrderBy(l => l.Layout.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>The person's layout called <paramref name="name"/>, whatever its capitals; null for none.</summary>
    public SavedLayout? Find(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Own().FirstOrDefault(l => string.Equals(l.Layout.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Keeps a layout as one of the person's own, in place of one of the same name.</summary>
    public SavedLayout Save(StartingLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var old = Find(layout.Name);
        if (_folder is null)
        {
            _memory.RemoveAll(l => ReferenceEquals(l, old));
            var kept = new SavedLayout(layout, IsOwn: true, File: null);
            _memory.Add(kept);
            return kept;
        }

        var file = old?.File ?? FreeFile(layout.Name);
        Export(layout, file);
        return new SavedLayout(layout, IsOwn: true, file);
    }

    /// <summary>Takes one of the person's own layouts away. Templates made from it are untouched.</summary>
    public void Remove(SavedLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (!layout.IsOwn)
        {
            throw new ArgumentException("A layout that comes with Hammock can't be removed.", nameof(layout));
        }

        if (layout.File is { } file)
        {
            File.Delete(file);
        }
        else
        {
            _memory.RemoveAll(l => l.Layout.Name == layout.Layout.Name);
        }
    }

    /// <summary>Reads a layout file from anywhere, such as one someone shared.</summary>
    /// <exception cref="LayoutUnreadableException">It isn't a layout, or can't be read.</exception>
    public static StartingLayout Load(string file)
    {
        ArgumentNullException.ThrowIfNull(file);
        try
        {
            return new FileInfo(file).Length <= LayoutFile.MaxBytes
                ? StartingLayout.Read(File.ReadAllBytes(file))
                : throw new LayoutUnreadableException("The file is far larger than any layout.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new LayoutUnreadableException(e.Message, isNewer: false, e);
        }
    }

    /// <summary>Writes a layout to <paramref name="file"/>, to share it.</summary>
    public static void Export(StartingLayout layout, string file)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(file);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);

        // Written beside it first, so a layout is never half written.
        var partial = file + ".partial";
        File.WriteAllBytes(partial, layout.Write());
        File.Move(partial, file, overwrite: true);
    }

    /// <summary>A file name for a layout: its name with characters no system allows taken out, numbered if taken.</summary>
    public static string FileName(string name, int number = 1) =>
        Path.ChangeExtension(RecipeLibrary.FileName(name, number), null) + Extension;

    private string FreeFile(string name)
    {
        for (var n = 1; ; n++)
        {
            var file = Path.Combine(_folder!, FileName(name, n));
            if (!File.Exists(file))
            {
                return file;
            }
        }
    }
}

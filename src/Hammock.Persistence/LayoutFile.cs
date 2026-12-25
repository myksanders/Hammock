using System.IO.Compression;
using Hammock.Model;

namespace Hammock.Persistence;

/// <summary>What a layout file holds: a project of one template, and the files it uses, by their path in the project folder.</summary>
public sealed record LayoutContents(Project Project, IReadOnlyDictionary<string, byte[]> Files);

/// <summary>
/// A starting layout as a file of its own, to keep or to share (ADR 0056). The file is a zip archive of a small project in
/// the usual format (<see cref="ProjectFormat"/>): the template, the fields and swatches it uses, its fonts and its pictures. Being
/// a project, it is upgraded by the same migrations, so layouts saved by an earlier Hammock keep opening. A layout may
/// carry one sample card, to be shown with, and that card's picture (<see cref="SampleArt"/>).
/// <para>A layout may come from anyone, so reading it checks sizes and names; anything that isn't part of a layout is ignored.</para>
/// </summary>
public static class LayoutFile
{
    /// <summary>The extension layout files have, dot included.</summary>
    public const string Extension = ".hammock-layout";

    /// <summary>The sample card's picture: this name at the top of the archive, with a picture's extension.</summary>
    public const string SampleArt = "sample";

    /// <summary>The most a layout may hold, unpacked: room for large fonts and frame textures.</summary>
    public const long MaxBytes = 256L * 1024 * 1024;

    private const int MaxEntries = 2000;

    // The same project always gives the same archive, whatever day it is packed.
    private static readonly DateTimeOffset Packed = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static byte[] Write(LayoutContents layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var files = ProjectWriter.AllFiles(layout.Project);
        foreach (var (path, bytes) in layout.Files)
        {
            files[path] = IsLayoutFile(path) ? bytes : throw new ArgumentException($"{path} can't be part of a layout.", nameof(layout));
        }

        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, bytes) in files)
            {
                var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
                entry.LastWriteTime = Packed;
                using var stream = entry.Open();
                stream.Write(bytes);
            }
        }

        return buffer.ToArray();
    }

    /// <summary>Reads a layout file. Throws <see cref="ProjectLoadException"/>, and nothing else, when it isn't one that can be read.</summary>
    public static LayoutContents Read(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var model = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var own = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        try
        {
            using var zip = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read);
            if (zip.Entries.Count > MaxEntries)
            {
                throw Damaged("It holds too many files.");
            }

            var left = MaxBytes;
            foreach (var entry in zip.Entries)
            {
                var into = ProjectFormat.IsProjectFile(entry.FullName) ? model : IsLayoutFile(entry.FullName) ? own : (IDictionary<string, byte[]>?)null;
                if (into is null)
                {
                    continue;
                }

                // Counted as it unpacks: the size an archive states for a file isn't to be trusted.
                var content = Unpack(entry, left);
                left -= content.Length;
                if (!into.TryAdd(entry.FullName, content))
                {
                    throw Damaged($"It holds {entry.FullName} twice.");
                }
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException or NotSupportedException or ArgumentException)
        {
            throw Damaged(e.Message, e);
        }

        var (project, _) = ProjectReader.Decode(ProjectReader.ReadFiles(model), ProjectFormat.Migrations);
        return new LayoutContents(project, own);
    }

    /// <summary>
    /// Whether a path in the archive is one of the files a layout brings along: a font, a picture in the assets folder, or
    /// the sample card's picture.
    /// </summary>
    public static bool IsLayoutFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!ArtFile.IsRelativeName(path))
        {
            return false;
        }

        var extension = Path.GetExtension(path).ToLowerInvariant();
        var parts = path.Split('/');
        return parts switch
        {
            [var name] => Path.GetFileNameWithoutExtension(name) == SampleArt && ProjectFormat.AssetFileExtensions.Contains(extension),
            [ProjectFormat.FontsFolder, _] => ProjectFormat.IsOwnFile(path) && ProjectFormat.FontFileExtensions.Contains(extension),
            [ProjectFormat.AssetsFolder, ..] => ProjectFormat.IsOwnFile(path) && ProjectFormat.AssetFileExtensions.Contains(extension),
            _ => false,
        };
    }

    private static byte[] Unpack(ZipArchiveEntry entry, long most)
    {
        using var from = entry.Open();
        using var to = new MemoryStream();
        var chunk = new byte[81920];
        for (int read; (read = from.Read(chunk)) > 0;)
        {
            to.Write(chunk, 0, read);
            if (to.Length > most)
            {
                throw Damaged("It is far larger than any layout.");
            }
        }

        return to.ToArray();
    }

    private static ProjectLoadException Damaged(string why, Exception? inner = null) =>
        new(LoadProblem.Corrupt, null, $"The file isn't a layout Hammock can read. {why}", inner);
}

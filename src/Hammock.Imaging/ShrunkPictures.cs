using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Hammock.Rendering;
using SkiaSharp;

namespace Hammock.Imaging;

/// <summary>
/// Large pictures shrunk to the sizes the screen needs, kept on disk so each is decoded once: card art is large
/// (300 ppi originals, hundreds of cards) and lives outside the project, so reading it afresh every time the project
/// opens would be slow. Kept in the project's <c>.hammock/art-cache/</c>, never in snapshots.
/// </summary>
/// <remarks>
/// A shrunk copy is found by the original's full path, size, time it was saved and the size asked for, so a changed
/// original is never served from an old copy. The copy's file name also holds its resolution. When the folder grows
/// past <see cref="Limit"/>, the copies used longest ago are deleted. Any thread may call it; failing to write a copy
/// only means decoding the original next time.
/// </remarks>
public sealed class ShrunkPictures
{
    /// <summary>How many bytes of copies are kept: enough for every card's art of a large set at screen sizes.</summary>
    public const long DefaultLimit = 1L << 30;

    private readonly string _folder;
    private readonly Lock _pruning = new();

    public ShrunkPictures(string folder, long limit = DefaultLimit)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        (_folder, Limit) = (folder, limit);
    }

    public long Limit { get; }

    /// <summary>
    /// The picture at <paramref name="path"/>, as <see cref="PictureFiles.Read"/> gives it: from a copy made before
    /// when there is one, otherwise read from the original and copied for next time.
    /// </summary>
    /// <exception cref="UnreadablePictureException">The original is missing, damaged, or not a picture Hammock reads.</exception>
    public SourceImage Read(string path, int maxSide)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSide, 1);
        if (Key(path, maxSide) is not { } key)
        {
            throw new UnreadablePictureException(path, "the file isn't there");
        }

        if (Find(key) is { } copy)
        {
            return copy;
        }

        var image = PictureFiles.Read(path, maxSide);
        Write(key, image);
        return image;
    }

    // The original's identity and the size asked for, hashed: one name per version of the file and size.
    private static string? Key(string path, int maxSide)
    {
        FileInfo info;
        try
        {
            info = new FileInfo(path);
            if (!info.Exists)
            {
                return null;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }

        var identity = string.Create(CultureInfo.InvariantCulture, $"{Path.GetFullPath(path)}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{maxSide}");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity)).AsSpan(0, 16));
    }

    private SourceImage? Find(string key)
    {
        try
        {
            if (!Directory.Exists(_folder))
            {
                return null;
            }

            foreach (var file in Directory.EnumerateFiles(_folder, key + "@*.png"))
            {
                var ppiText = Path.GetFileNameWithoutExtension(file)[(key.Length + 1)..];
                if (!double.TryParse(ppiText, NumberStyles.Float, CultureInfo.InvariantCulture, out var ppi) || !(ppi > 0))
                {
                    continue;
                }

                using var data = SKData.Create(file);
                if (data is not null && SKImage.FromEncodedData(data) is { } image)
                {
                    File.SetLastWriteTimeUtc(file, DateTime.UtcNow); // used: kept longest when pruning
                    return new SourceImage(image.ToRasterImage(ensurePixelData: true), ppi);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A copy that can't be read is as good as none.
        }

        return null;
    }

    private void Write(string key, SourceImage image)
    {
        try
        {
            Directory.CreateDirectory(_folder);
            var name = string.Create(CultureInfo.InvariantCulture, $"{key}@{image.PixelsPerInch:R}.png");
            var file = Path.Combine(_folder, name);
            var partial = file + ".partial";
            using (var data = image.Image.Encode(SKEncodedImageFormat.Png, 100))
            {
                if (data is null)
                {
                    return;
                }

                using var stream = File.Create(partial);
                data.SaveTo(stream);
            }

            File.Move(partial, file, overwrite: true);
            Prune();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not kept: the original is read again next time.
        }
    }

    /// <summary>Deletes the copies used longest ago until the folder holds at most three quarters of the limit.</summary>
    private void Prune()
    {
        lock (_pruning)
        {
            var files = new DirectoryInfo(_folder).EnumerateFiles("*.png").ToList();
            var total = files.Sum(f => f.Length);
            if (total <= Limit)
            {
                return;
            }

            foreach (var file in files.OrderBy(f => f.LastWriteTimeUtc))
            {
                if (total <= Limit / 4 * 3)
                {
                    break;
                }

                try
                {
                    total -= file.Length;
                    file.Delete();
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // In use or locked: try again next time.
                }
            }
        }
    }
}

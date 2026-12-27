using System.Buffers;
using System.Buffers.Binary;

namespace Hammock.Imaging;

/// <summary>
/// Writes a looping GIF (ADR 0064). A GIF has 256 colours a frame, so each frame gets its own, chosen for the pixels that changed since the last one; pixels
/// that didn't stay as they are, which keeps a still background still and the file small. In between two of its colours, dots of both are mixed, always by the
/// same pattern, so nothing crawls. Frames are packed in the background and written in order.
/// </summary>
public sealed class GifWriter : IDisposable
{
    // A colour may drift by this much of 255 in a channel before its pixel is written again. Nobody sees it.
    private const int Unseen = 1;

    private readonly Stream _file;
    private readonly int _width;
    private readonly int _height;
    private readonly int _hundredths;
    private readonly byte[] _shown;
    private readonly Queue<Task<byte[]>> _packing = [];
    private bool _started;

    /// <param name="file">Where it goes; stays open.</param>
    /// <param name="hundredths">How long each frame is shown, in hundredths of a second: at least 2, as many programs slow down anything faster.</param>
    public GifWriter(Stream file, int width, int height, int hundredths)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, ushort.MaxValue);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, ushort.MaxValue);
        ArgumentOutOfRangeException.ThrowIfLessThan(hundredths, 2);
        (_file, _width, _height, _hundredths) = (file, width, height, hundredths);
        _shown = new byte[width * height * 3];
    }

    /// <summary>Adds a frame: four bytes a pixel, red first, none of them see-through. The pixels may be used again afterwards.</summary>
    public void Add(ReadOnlySpan<byte> rgba)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(rgba.Length, _width * _height * 4);
        if (!_started)
        {
            Start();
        }

        // What changed, and the smallest rectangle round it.
        var (left, top, right, bottom) = (_width, _height, 0, 0);
        var changed = new bool[_width * _height];
        for (var y = 0; y < _height; y++)
        {
            for (var x = 0; x < _width; x++)
            {
                var (from, to) = (((y * _width) + x) * 4, ((y * _width) + x) * 3);
                if (_started && Math.Abs(rgba[from] - _shown[to]) <= Unseen && Math.Abs(rgba[from + 1] - _shown[to + 1]) <= Unseen && Math.Abs(rgba[from + 2] - _shown[to + 2]) <= Unseen)
                {
                    continue;
                }

                rgba.Slice(from, 3).CopyTo(_shown.AsSpan(to));
                changed[(y * _width) + x] = true;
                (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
            }
        }

        _started = true;
        if (right == 0)
        {
            // Nothing did. A frame of one pixel that isn't there still takes its time.
            (left, top, right, bottom) = (0, 0, 1, 1);
        }

        var (width, height) = (right - left, bottom - top);
        var colours = new int[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var at = ((y + top) * _width) + x + left;
                colours[(y * width) + x] = changed[at] ? (_shown[at * 3] << 16) | (_shown[(at * 3) + 1] << 8) | _shown[(at * 3) + 2] : GifColours.Nothing;
            }
        }

        _packing.Enqueue(Task.Run(() => Frame(colours, left, top, width, height)));
        while (_packing.Count > Environment.ProcessorCount)
        {
            _file.Write(_packing.Dequeue().GetAwaiter().GetResult());
        }
    }

    /// <summary>Writes what is still being packed, and the end.</summary>
    public void Finish()
    {
        while (_packing.TryDequeue(out var frame))
        {
            _file.Write(frame.GetAwaiter().GetResult());
        }

        _file.Write([0x3B]);
    }

    /// <summary>Waits for what is still being packed; the file isn't whole without <see cref="Finish"/>.</summary>
    public void Dispose()
    {
        while (_packing.TryDequeue(out var frame))
        {
            frame.ContinueWith(_ => { }, TaskScheduler.Default).Wait();
        }
    }

    private void Start()
    {
        Span<byte> head = stackalloc byte[13];
        "GIF89a"u8.CopyTo(head);
        BinaryPrimitives.WriteUInt16LittleEndian(head[6..], (ushort)_width);
        BinaryPrimitives.WriteUInt16LittleEndian(head[8..], (ushort)_height);
        head[10] = 0x70; // eight bits a channel, and no colours for the whole file
        _file.Write(head);

        // Again and again, for ever: every program understands Netscape's way of saying so.
        _file.Write([0x21, 0xFF, 11, .. "NETSCAPE2.0"u8, 3, 1, 0, 0, 0]);
    }

    private byte[] Frame(int[] colours, int left, int top, int width, int height)
    {
        var (palette, indices, nothing) = GifColours.Choose(colours, left, top, width);
        var bits = 2;
        while (1 << bits < palette.Length)
        {
            bits++;
        }

        using var frame = new MemoryStream();
        frame.Write([0x21, 0xF9, 4, (byte)((1 << 2) | (nothing >= 0 ? 1 : 0)), (byte)_hundredths, (byte)(_hundredths >> 8), (byte)Math.Max(nothing, 0), 0]);
        Span<byte> place = stackalloc byte[10];
        place[0] = 0x2C;
        BinaryPrimitives.WriteUInt16LittleEndian(place[1..], (ushort)left);
        BinaryPrimitives.WriteUInt16LittleEndian(place[3..], (ushort)top);
        BinaryPrimitives.WriteUInt16LittleEndian(place[5..], (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(place[7..], (ushort)height);
        place[9] = (byte)(0x80 | (bits - 1));
        frame.Write(place);
        for (var i = 0; i < 1 << bits; i++)
        {
            var c = i < palette.Length ? palette[i] : 0;
            frame.Write([(byte)(c >> 16), (byte)(c >> 8), (byte)c]);
        }

        Pack(indices, bits, frame);
        return frame.ToArray();
    }

    // GIF's kind of LZW: codes that grow from one bit more than a pixel's to twelve, then start again.
    private static void Pack(byte[] pixels, int bits, MemoryStream to)
    {
        const int Slots = 1 << 14;
        const int Most = 4096;
        var (clear, end) = (1 << bits, (1 << bits) + 1);
        var keys = ArrayPool<int>.Shared.Rent(Slots);
        var values = ArrayPool<ushort>.Shared.Rent(Slots);
        var block = new byte[256];
        var (filled, held, count) = (0, 0u, 0);
        to.WriteByte((byte)bits);

        var (next, size) = (end + 1, bits + 1);
        Array.Fill(keys, -1, 0, Slots);
        Put(clear);
        var run = (int)pixels[0];
        for (var i = 1; i < pixels.Length; i++)
        {
            var key = (run << 8) | pixels[i];
            var slot = (int)((uint)(key * -1640531527) >> 18);
            while (keys[slot] != key && keys[slot] >= 0)
            {
                slot = (slot + 1) & (Slots - 1);
            }

            if (keys[slot] == key)
            {
                run = values[slot];
                continue;
            }

            Put(run);
            run = pixels[i];
            if (next < Most)
            {
                (keys[slot], values[slot]) = (key, (ushort)next);

                // Whoever reads is one code behind.
                if (next++ == 1 << size)
                {
                    size++;
                }
            }
            else
            {
                Put(clear);
                Array.Fill(keys, -1, 0, Slots);
                (next, size) = (end + 1, bits + 1);
            }
        }

        Put(run);
        if (next == 1 << size && size < 12)
        {
            size++;
        }

        Put(end);
        if (count > 0)
        {
            Byte((byte)held);
        }

        if (filled > 0)
        {
            Block();
        }

        to.WriteByte(0);
        ArrayPool<int>.Shared.Return(keys);
        ArrayPool<ushort>.Shared.Return(values);

        void Put(int code)
        {
            held |= (uint)code << count;
            count += size;
            while (count >= 8)
            {
                Byte((byte)held);
                held >>= 8;
                count -= 8;
            }
        }

        void Byte(byte value)
        {
            block[++filled] = value;
            if (filled == 255)
            {
                Block();
            }
        }

        void Block()
        {
            block[0] = (byte)filled;
            to.Write(block, 0, filled + 1);
            filled = 0;
        }
    }
}

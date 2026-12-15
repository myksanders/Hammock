using System.Reflection;
using System.Runtime.InteropServices;

namespace Hammock.Spikes.PrintPdf.Color;

/// <summary>
/// The handful of LittleCMS 2 functions Hammock needs. LittleCMS is MIT-licensed C; this thin binding is ours.
/// Native library: liblcms2.so.2 (Linux), lcms2.dll (Windows), liblcms2.2.dylib (macOS) — bundling for
/// Windows/macOS is an open packaging task (spike runs on Linux).
/// </summary>
internal static partial class Lcms
{
    private const string Lib = "lcms2";

    public const uint TypeRgb8 = (4 << 16) | (3 << 3) | 1;            // PT_RGB, 3 channels, 1 byte
    public const uint TypeRgba8 = (4 << 16) | (1 << 7) | (3 << 3) | 1; // + 1 extra (alpha) channel
    public const uint TypeCmyk8 = (6 << 16) | (4 << 3) | 1;           // PT_CMYK, 4 channels, 1 byte
    public const uint TypeRgbDbl = (1 << 22) | (4 << 16) | (3 << 3);   // doubles, 0..1
    public const uint TypeCmykDbl = (1 << 22) | (6 << 16) | (4 << 3);  // doubles, 0..100 (LittleCMS convention)

    public const uint IntentPerceptual = 0;
    public const uint IntentRelativeColorimetric = 1;
    public const uint FlagBlackPointCompensation = 0x2000;

    static Lcms() => NativeLibrary.SetDllImportResolver(typeof(Lcms).Assembly, Resolve);

    private static IntPtr Resolve(string name, Assembly assembly, DllImportSearchPath? path)
    {
        if (name != Lib)
        {
            return IntPtr.Zero;
        }

        foreach (var candidate in new[] { "liblcms2.so.2", "liblcms2.so", "lcms2.dll", "liblcms2.2.dylib", "liblcms2.dylib" })
        {
            if (NativeLibrary.TryLoad(candidate, assembly, path, out var handle))
            {
                return handle;
            }
        }

        throw new DllNotFoundException("LittleCMS 2 not found (Linux: apt install liblcms2-2).");
    }

    [LibraryImport(Lib)]
    public static unsafe partial IntPtr cmsOpenProfileFromMem(byte* mem, uint size);

    [LibraryImport(Lib)]
    public static partial IntPtr cmsCreate_sRGBProfile();

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool cmsCloseProfile(IntPtr profile);

    [LibraryImport(Lib)]
    public static partial IntPtr cmsCreateTransform(IntPtr input, uint inputFormat, IntPtr output, uint outputFormat, uint intent, uint flags);

    [LibraryImport(Lib)]
    public static unsafe partial void cmsDoTransform(IntPtr transform, void* input, void* output, uint count);

    [LibraryImport(Lib)]
    public static partial void cmsDeleteTransform(IntPtr transform);
}

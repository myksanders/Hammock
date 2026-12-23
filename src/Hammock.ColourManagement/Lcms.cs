using System.Reflection;
using System.Runtime.InteropServices;

namespace Hammock.ColourManagement;

/// <summary>
/// The few LittleCMS 2 functions Hammock uses. LittleCMS is MIT-licensed C, built from source beside the app
/// (tools/build-lcms.sh); this thin binding is Hammock's own.
/// </summary>
internal static partial class Lcms
{
    private const string Lib = "lcms2";

    // Pixel formats (lcms2.h's TYPE_ macros): colour space << 16, extra channels << 7, channels << 3, bytes per channel.
    public const uint TypeRgb8 = (4 << 16) | (3 << 3) | 1;
    public const uint TypeRgba8 = (4 << 16) | (1 << 7) | (3 << 3) | 1;
    public const uint TypeCmyk8 = (6 << 16) | (4 << 3) | 1;
    public const uint TypeRgbDouble = (1 << 22) | (4 << 16) | (3 << 3);  // 0–1
    public const uint TypeCmykDouble = (1 << 22) | (6 << 16) | (4 << 3); // 0–100

    public const uint IntentPerceptual = 0;
    public const uint IntentRelativeColorimetric = 1;
    public const uint FlagBlackPointCompensation = 0x2000;

    public const uint SignatureCmyk = 0x434D594B;   // 'CMYK'
    public const uint SignatureOutput = 0x70727472; // 'prtr'
    public const uint InfoDescription = 0;

    static Lcms() => NativeLibrary.SetDllImportResolver(typeof(Lcms).Assembly, Resolve);

    // The one built beside the app first; on Linux, the system's if there is none.
    private static IntPtr Resolve(string name, Assembly assembly, DllImportSearchPath? path)
    {
        if (name != Lib)
        {
            return IntPtr.Zero;
        }

        var here = AppContext.BaseDirectory;
        foreach (var candidate in new[] { "liblcms2.so", "liblcms2.dylib", "lcms2.dll" })
        {
            if (NativeLibrary.TryLoad(Path.Combine(here, candidate), out var handle))
            {
                return handle;
            }
        }

        return NativeLibrary.TryLoad("liblcms2.so.2", assembly, path, out var system) ? system : IntPtr.Zero;
    }

    [LibraryImport(Lib)]
    public static unsafe partial IntPtr cmsOpenProfileFromMem(byte* data, uint size);

    [LibraryImport(Lib)]
    public static partial IntPtr cmsCreate_sRGBProfile();

    [LibraryImport(Lib)]
    public static unsafe partial IntPtr cmsCreateRGBProfile(double* whitePoint, double* primaries, IntPtr* curves);

    [LibraryImport(Lib)]
    public static partial IntPtr cmsBuildGamma(IntPtr context, double gamma);

    [LibraryImport(Lib)]
    public static partial void cmsFreeToneCurve(IntPtr curve);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool cmsCloseProfile(IntPtr profile);

    [LibraryImport(Lib)]
    public static partial uint cmsGetColorSpace(IntPtr profile);

    [LibraryImport(Lib)]
    public static partial uint cmsGetDeviceClass(IntPtr profile);

    [LibraryImport(Lib)]
    public static unsafe partial uint cmsGetProfileInfoASCII(IntPtr profile, uint info, byte* language, byte* country, byte* buffer, uint size);

    [LibraryImport(Lib)]
    public static partial IntPtr cmsCreateTransform(IntPtr input, uint inputFormat, IntPtr output, uint outputFormat, uint intent, uint flags);

    [LibraryImport(Lib)]
    public static unsafe partial void cmsDoTransform(IntPtr transform, void* input, void* output, uint count);

    [LibraryImport(Lib)]
    public static partial void cmsDeleteTransform(IntPtr transform);

    [LibraryImport(Lib)]
    public static partial int cmsGetEncodedCMMversion();
}

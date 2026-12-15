using System.Runtime.InteropServices;

namespace Hammock.Spikes.Canvas;

/// <summary>Names the graphics chip doing the drawing, so reports show whether "integrated graphics" took effect.</summary>
internal static partial class GpuInfo
{
    private const uint GlRenderer = 0x1F01;

    /// <summary>
    /// Render thread only, while Avalonia's OpenGL (ANGLE on Windows) context is current. ANGLE reports e.g.
    /// "ANGLE (NVIDIA, NVIDIA GeForce RTX 5070 Direct3D11 …)". Null where unavailable.
    /// </summary>
    public static string? OpenGlRenderer()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return Marshal.PtrToStringAnsi(AngleGetString(GlRenderer));
            }
        }
        catch (DllNotFoundException)
        {
        }
        catch (EntryPointNotFoundException)
        {
        }

        return null;
    }

    [LibraryImport("av_libglesv2", EntryPoint = "glGetString")]
    private static partial nint AngleGetString(uint name);
}

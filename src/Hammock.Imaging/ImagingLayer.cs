namespace Hammock.Imaging;

/// <summary>
/// The imaging layer: reads picture files into images the renderer draws, at the size they're needed, and tells
/// how big a picture is meant to be. PNG and JPEG are read by SkiaSharp; TIFF, PSD and the rest by Magick.NET.
/// See ADR 0022.
/// </summary>
public static class ImagingLayer;

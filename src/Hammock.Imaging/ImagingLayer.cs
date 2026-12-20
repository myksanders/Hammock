namespace Hammock.Imaging;

/// <summary>
/// The imaging layer: reads picture files into images the renderer draws, at the size they're needed, and tells
/// how big a picture is meant to be. PNG, JPEG and WebP are read by SkiaSharp,
/// TIFF by LibTiff.NET and Photoshop files by Hammock itself.
/// See ADR 0022.
/// </summary>
public static class ImagingLayer;

using Avalonia;
using Avalonia.Media;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Rendering;

namespace Hammock.App.ViewModels;

/// <summary>Screen brushes for colour chips: the same conversion the canvas draws with.</summary>
internal static class ColourBrushes
{
    public static Color ToColor(Colour colour, Project project)
    {
        var c = ScreenColours.ToSrgb(project.Resolve(colour));
        return Color.FromArgb((byte)Math.Round(c.Alpha * 255), (byte)Math.Round(c.Red * 255), (byte)Math.Round(c.Green * 255), (byte)Math.Round(c.Blue * 255));
    }

    public static IBrush For(Colour colour, Project project) => new SolidColorBrush(ToColor(colour, project));

    /// <summary>A chip for a paint: flat for a colour, a left-to-right blend of its stops for a gradient, nothing for none.</summary>
    public static IBrush? For(Paint? paint, Project project) => paint switch
    {
        SolidPaint s => For(s.Colour, project),
        LinearGradient or RadialGradient => Gradient(paint, project),
        _ => null,
    };

    private static LinearGradientBrush Gradient(Paint paint, Project project)
    {
        var stops = paint is LinearGradient l ? l.Stops : ((RadialGradient)paint).Stops;
        var brush = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative) };
        foreach (var stop in stops)
        {
            var c = ToColor(stop.Colour, project);
            brush.GradientStops.Add(new Avalonia.Media.GradientStop(Color.FromArgb((byte)(c.A * stop.Opacity), c.R, c.G, c.B), stop.Offset));
        }

        return brush;
    }
}

using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation;

/// <summary>
/// What to draw for one card, independent of resolution and output. Coordinates are physical lengths with
/// the origin at the top-left trim corner, x to the right and y down; <see cref="Bleed"/> extends the
/// drawing that far past each trim edge. <see cref="Ops"/> are in drawing order, first at the bottom.
/// Lists compare by content, so an unchanged card gives an equal list.
/// </summary>
public sealed record DisplayList(PhysicalSize Size, Length Bleed, ValueList<DrawOp> Ops);

/// <summary>
/// One drawing step. <see cref="Transform"/> places it in its parent's space: move to (X, Y), then rotate
/// (degrees, clockwise) and scale around that point. <see cref="Opacity"/> applies to the whole step.
/// </summary>
public abstract record DrawOp(Transform Transform, double Opacity);

/// <summary>
/// Steps drawn together. With <see cref="Clip"/>, everything in the group is cut to that shape's outline;
/// the shape itself is also <see cref="Children"/>' first step, drawn with its own fill and stroke (none
/// makes it a pure mask).
/// </summary>
public sealed record GroupOp(Transform Transform, double Opacity, ValueList<DrawOp> Children, ShapeOp? Clip = null)
    : DrawOp(Transform, Opacity);

/// <summary>A filled and/or stroked outline.</summary>
public sealed record ShapeOp(Transform Transform, double Opacity, Outline Outline, Paint? Fill, Stroke? Stroke)
    : DrawOp(Transform, Opacity);

/// <summary>The shape of a <see cref="ShapeOp"/>, in its own space.</summary>
public abstract record Outline;

/// <summary>A rectangle from (0, 0), with optionally rounded corners.</summary>
public sealed record RectangleOutline(Length Width, Length Height, Length CornerRadius) : Outline;

/// <summary>The ellipse inside the box from (0, 0) to (<see cref="Width"/>, <see cref="Height"/>).</summary>
public sealed record EllipseOutline(Length Width, Length Height) : Outline;

public sealed record PathOutline(PathGeometry Path) : Outline;

/// <summary>A picture from the project's assets, fitted into its box.</summary>
public sealed record ImageOp(Transform Transform, double Opacity, string Asset, Length Width, Length Height, ImageFit Fit)
    : DrawOp(Transform, Opacity);

/// <summary>The card's own art, in a frame. Whoever draws the list finds the art for <see cref="Card"/>.</summary>
public sealed record ArtOp(
    Transform Transform, double Opacity, CardId Card, Length Width, Length Height, ImageFit Fit, LengthPoint Offset, double Scale)
    : DrawOp(Transform, Opacity);

/// <summary>
/// Text with its fields filled in, to be laid out in a box. Laying it out into lines and glyphs is the text
/// layer's job (ADR 0003, <c>Hammock.Text</c>), so the list keeps the text and style.
/// </summary>
public sealed record TextOp(Transform Transform, double Opacity, string Text, TextStyle Style, Length Width, Length Height)
    : DrawOp(Transform, Opacity);

/// <summary>
/// A text frame once laid out: its glyphs as outlines, in points from the frame's top-left, to be filled with the
/// style's colour. Outlines draw the same on screen, in pictures and in print, and need no fonts afterwards.
/// </summary>
/// <param name="Glyphs">The outlines of the glyphs that fit in the frame.</param>
/// <param name="FittedSize">The size the text was set at: the style's, or smaller when it shrank to fit.</param>
/// <param name="Overset">Text that didn't fit, even at the smallest size allowed; it isn't drawn.</param>
/// <param name="FontMissing">The style's font couldn't be found, so a stand-in was used. Never silent: report it.</param>
public sealed record LaidOutText(PathGeometry Glyphs, Length FittedSize, bool Overset, bool FontMissing);

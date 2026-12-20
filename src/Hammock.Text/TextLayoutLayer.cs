namespace Hammock.Text;

/// <summary>
/// The text layer: turns a text frame's words and style into glyph outlines, with Avalonia's text formatter
/// doing shaping, line breaking and bidirectional text (ADR 0003). Nothing outside this project touches
/// Avalonia's text types; what leaves it is Hammock's own <see cref="Evaluation.LaidOutText"/>.
/// </summary>
public static class TextLayoutLayer;

namespace Hammock.Print;

/// <summary>
/// The print layer: writes <see cref="Evaluation.DisplayList"/>s as print PDF with Hammock's own PDF writer (ADR 0007).
/// It sits on Rendering, which it shares geometry, pictures and laid-out text with, so a card prints as it shows
/// (ADR 0039).
/// </summary>
public static class PrintLayer;

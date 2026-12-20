namespace Hammock.Text;

/// <summary>One face of a font family, as a style names it: its weight (400 regular, 700 bold) and slant.</summary>
public readonly record struct FontFace(int Weight, bool Italic);

/// <summary>A font family that text can use, and the faces it has.</summary>
/// <param name="Name">The family's name, as a text style stores it.</param>
/// <param name="InProject">Whether it comes from the project's <c>fonts/</c> folder (otherwise it is installed).</param>
/// <param name="Faces">Its faces, lightest first, upright before italic.</param>
public sealed record FontFamilyInfo(string Name, bool InProject, IReadOnlyList<FontFace> Faces);

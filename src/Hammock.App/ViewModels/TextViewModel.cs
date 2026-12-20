using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Conversion;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;
using Hammock.Services.Projects;
using Hammock.Text;
using TextAlignment = Hammock.Model.Templates.TextAlignment;
using VerticalAlignment = Hammock.Model.Templates.VerticalAlignment;

namespace Hammock.App.ViewModels;

/// <summary>A font family in the font list: the project's own first, then the installed ones, then one that's missing.</summary>
internal sealed record FontFamilyItem(string Name, string Label, IReadOnlyList<FontFace> Faces, bool Missing = false)
{
    public override string ToString() => Label;
}

/// <summary>A face of the chosen family, e.g. Bold Italic.</summary>
internal sealed record FaceItem(int Weight, bool Italic, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// The Text panel: the selected text frame's words (fixed words with fields in braces), its font, face and size,
/// colour, alignment, line spacing and shrink-to-fit, and adding font files to the project. It shows the first
/// selected frame; a change applies to every selected frame (decision G: one style per frame).
/// </summary>
internal sealed partial class TextViewModel : ObservableObject
{
    // Faces a family is offered in when its own aren't known (a missing font).
    private static readonly FontFace[] UsualFaces = [new(TextStyle.Regular, false), new(TextStyle.Regular, true), new(TextStyle.Bold, false), new(TextStyle.Bold, true)];

    private static readonly Length DefaultMinimum = Length.Point(6);

    private readonly DesignViewModel _design;
    private readonly IDialogs _dialogs;
    private List<FontFamilyItem>? _available;
    private bool _refreshing;

    public TextViewModel(DesignViewModel design, IDialogs dialogs)
    {
        _design = design;
        _dialogs = dialogs;
    }

    private static CultureInfo Culture => Wording.Culture;

    private Project Current => _design.Owner.Document.Current;

    private DesignSession? Session => _design.Session;

    private TextLayer? Frame => Session?.SelectedText is [var first, ..] ? first : null;

    [ObservableProperty]
    private bool _hasText;

    /// <summary>The words as typed: fixed words with fields in braces.</summary>
    [ObservableProperty]
    private string _words = "";

    /// <summary>Why the words typed can't be used; null when they can.</summary>
    [ObservableProperty]
    private string? _wordsProblem;

    public ObservableCollection<FontFamilyItem> Families { get; } = [];

    [ObservableProperty]
    private FontFamilyItem? _family;

    public ObservableCollection<FaceItem> Faces { get; } = [];

    [ObservableProperty]
    private FaceItem? _face;

    /// <summary>The font size in points, the unit type is set in.</summary>
    [ObservableProperty]
    private string _size = "";

    [ObservableProperty]
    private string _colour = "";

    [ObservableProperty]
    private IBrush? _chip;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLeft), nameof(IsCentre), nameof(IsRight), nameof(IsJustified))]
    private TextAlignment _alignment;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTop), nameof(IsMiddle), nameof(IsBottom))]
    private VerticalAlignment _verticalAlignment;

    public bool IsLeft => Alignment == TextAlignment.Left;

    public bool IsCentre => Alignment == TextAlignment.Centre;

    public bool IsRight => Alignment == TextAlignment.Right;

    public bool IsJustified => Alignment == TextAlignment.Justify;

    public bool IsTop => VerticalAlignment == VerticalAlignment.Top;

    public bool IsMiddle => VerticalAlignment == VerticalAlignment.Middle;

    public bool IsBottom => VerticalAlignment == VerticalAlignment.Bottom;

    /// <summary>The line spacing as a percentage of the size, e.g. "120%".</summary>
    [ObservableProperty]
    private string _leading = "";

    [ObservableProperty]
    private bool _shrink;

    /// <summary>The smallest size the text may shrink to, in points.</summary>
    [ObservableProperty]
    private string _minimumSize = "";

    /// <summary>What's wrong with the frame on the preview card (its font is missing, or words don't fit); null when nothing is.</summary>
    [ObservableProperty]
    private string? _notice;

    public void Refresh()
    {
        _refreshing = true;
        try
        {
            var frame = Frame;
            HasText = frame is not null;
            if (frame is null)
            {
                Notice = null;
                WordsProblem = null;
                return;
            }

            var style = frame.Style;
            Words = TextContent.Format(frame.Content, Current.Schema);
            WordsProblem = null;
            ShowFamily(style);
            Size = Points(style.Size);
            Colour = ColourText.Format(style.Colour, Current, Culture);
            Chip = ColourBrushes.For(style.Colour, Current);
            Alignment = style.Alignment;
            VerticalAlignment = style.VerticalAlignment;
            Leading = (style.Leading * 100).ToString("0.#", Culture) + "%";
            Shrink = style.MinimumSize is not null;
            MinimumSize = style.MinimumSize is { } min ? Points(min) : "";
            Notice = NoticeFor(frame);
        }
        finally
        {
            _refreshing = false;
        }
    }

    /// <summary>The fonts changed (one was added to the project): list them again.</summary>
    public void FontsChanged()
    {
        _available = null;
        Refresh();
    }

    private string? NoticeFor(TextLayer frame)
    {
        var set = _design.Sources.Frames.FirstOrDefault(f => f.Frame.Text.Layer == frame.Id)?.Set;
        return set switch
        {
            { FontMissing: true } => Strings.Text_FontMissing,
            { Overset: true } => Strings.Text_Overset,
            _ => null,
        };
    }

    private void ShowFamily(TextStyle style)
    {
        _available ??= [.. _design.Owner.Typesetter.Fonts.Families().Select(f =>
            new FontFamilyItem(f.Name, f.InProject ? $"{f.Name} · {Strings.Text_InProject}" : f.Name, f.Faces))];
        var family = _available.FirstOrDefault(f => string.Equals(f.Name, style.FontFamily, StringComparison.OrdinalIgnoreCase))
            ?? new FontFamilyItem(style.FontFamily, Wording.Format(Strings.Text_Missing, style.FontFamily), UsualFaces, Missing: true);
        List<FontFamilyItem> items = family.Missing ? [family, .. _available] : _available;
        if (!items.SequenceEqual(Families))
        {
            Families.Clear();
            foreach (var item in items)
            {
                Families.Add(item);
            }
        }

        Family = family;
        ShowFaces(family);
        Face = Faces.FirstOrDefault(f => f.Weight == style.Weight && f.Italic == style.Italic)
            ?? AddFace(style.Weight, style.Italic);
    }

    private void ShowFaces(FontFamilyItem family)
    {
        Faces.Clear();
        foreach (var face in family.Faces.Count > 0 ? family.Faces : UsualFaces)
        {
            Faces.Add(new FaceItem(face.Weight, face.Italic, FaceName(face.Weight, face.Italic)));
        }
    }

    // A face the style asks for that the family doesn't have: shown as it is, so nothing changes by looking.
    private FaceItem AddFace(int weight, bool italic)
    {
        var face = new FaceItem(weight, italic, FaceName(weight, italic));
        Faces.Add(face);
        return face;
    }

    /// <summary>"Bold Italic", "Light", "Italic": the usual names of a face's weight (to the nearest hundred) and slant.</summary>
    public static string FaceName(int weight, bool italic)
    {
        var nearest = Math.Clamp((int)Math.Round(weight / 100.0) * 100, 100, 900);
        var name = Strings.ResourceManager.GetString($"Weight_{nearest}", Strings.Culture) ?? weight.ToString(CultureInfo.InvariantCulture);
        return !italic ? name : nearest == TextStyle.Regular ? Strings.Face_Italic : $"{name} {Strings.Face_Italic}";
    }

    private static string Points(Length length) => LengthText.Format(length, LengthUnit.Point, Culture);

    private void Change(string label, Func<TextStyle, TextStyle> change)
    {
        if (!_refreshing)
        {
            _design.Do(() => Session?.SetTextStyle(label, change));
        }
    }

    // --- Words ---

    public void CommitWords()
    {
        var reading = TextContent.Parse(Words, Current.Schema);
        WordsProblem = reading.Problem switch
        {
            TextContentProblem.UnknownField => Wording.Format(Strings.Text_UnknownField, reading.Field),
            TextContentProblem.Unclosed => Strings.Text_Unclosed,
            _ => null,
        };
        if (reading.Succeeded && Frame is { } frame && !reading.Parts.Equals(frame.Content))
        {
            _design.Do(() => Session?.SetTextContent(reading.Parts));
        }
    }

    // --- Font and face ---

    partial void OnFamilyChanged(FontFamilyItem? value)
    {
        if (_refreshing || value is null || Frame is not { } frame || value.Missing)
        {
            return;
        }

        // The new family's face closest to the one in use: the same slant if it has it, then the nearest weight.
        var faces = value.Faces.Count > 0 ? value.Faces : UsualFaces;
        var style = frame.Style;
        var face = faces.OrderBy(f => f.Italic != style.Italic).ThenBy(f => Math.Abs(f.Weight - style.Weight)).First();
        Change(EditLabels.Font, s => s with { FontFamily = value.Name, Weight = face.Weight, Italic = face.Italic });
    }

    partial void OnFaceChanged(FaceItem? value)
    {
        if (value is not null)
        {
            Change(EditLabels.Font, s => s with { Weight = value.Weight, Italic = value.Italic });
        }
    }

    /// <summary>Copies font files into the project's fonts folder, so the project carries them to other computers.</summary>
    [RelayCommand]
    private async Task AddFontAsync()
    {
        var files = await _dialogs.PickFontFilesAsync(Strings.Text_AddFontTitle);
        var added = false;
        foreach (var file in files)
        {
            try
            {
                switch (_design.Owner.Session.Fonts.Add(file))
                {
                    case AddFontResult.Added:
                        added = true;
                        break;
                    case AddFontResult.NotAFontFile:
                        _design.Owner.ShowError(Wording.Format(Strings.Text_NotAFont, Path.GetFileName(file)));
                        break;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _design.Owner.ShowError(Wording.Format(Strings.Text_NotAFont, Path.GetFileName(file)));
            }
        }

        if (added)
        {
            // Redraws the card and lists the fonts again (through the typesetter's Changed).
            _design.Owner.Typesetter.Reload();
            if (_design.Owner.Typesetter.Fonts.UnreadableFiles is [var bad, ..])
            {
                _design.Owner.ShowError(Wording.Format(Strings.Text_NotAFont, Path.GetFileName(bad)));
            }
        }
    }

    // --- Size, colour, line spacing ---

    public void CommitSize()
    {
        if (LengthText.TryParse(Size, Culture, LengthUnit.Point, out var size) && size > Length.Zero && Frame is not null)
        {
            // A smaller size than the smallest it may shrink to takes that down with it.
            Change(EditLabels.FontSize, s => s with { Size = size, MinimumSize = s.MinimumSize is { } min && min > size ? size : s.MinimumSize });
        }
        else
        {
            Refresh();
        }
    }

    public void CommitColour()
    {
        var space = Frame is { } frame && Current.Resolve(frame.Style.Colour) is RgbColour rgb ? rgb.Space : RgbSpace.Srgb;
        if (ColourText.TryParse(Colour, Current, Culture, space, out var colour))
        {
            ApplyColour(colour);
        }
        else
        {
            Refresh();
        }
    }

    /// <summary>The text colour's field, when the selected frame's colour comes from one.</summary>
    public BoundNote ColourNote => _design.Bindings.TextColour;

    /// <summary>The text colour from the colour picker, or from a card field (Colour by field).</summary>
    [RelayCommand]
    private Task PickColourAsync()
    {
        var frames = Session?.SelectedText ?? [];
        var start = frames is [var first, ..] ? first.Style.Colour : RgbColour.Black;
        return _design.PickLayerColourAsync(start, BoundProperty.TextColour, [.. frames.Select(f => f.Id)], ApplyColour);
    }

    /// <summary>Gives the selected frames' text one colour (a swatch, say).</summary>
    public void ApplyColour(Colour colour) => Change(EditLabels.TextColour, s => s with { Colour = colour });

    public void CommitLeading()
    {
        var text = Leading.Trim().TrimEnd('%').Trim();
        if (decimal.TryParse(text, NumberStyles.Number, Culture, out var percent) && percent > 0)
        {
            Change(EditLabels.Leading, s => s with { Leading = (double)percent / 100 });
        }
        else
        {
            Refresh();
        }
    }

    // --- Alignment ---

    [RelayCommand]
    private void Align(TextAlignment alignment) => Change(EditLabels.AlignText, s => s with { Alignment = alignment });

    [RelayCommand]
    private void AlignInFrame(VerticalAlignment alignment) => Change(EditLabels.AlignText, s => s with { VerticalAlignment = alignment });

    // --- Shrink to fit ---

    partial void OnShrinkChanged(bool value) =>
        Change(EditLabels.ShrinkToFit, s => s with { MinimumSize = value ? (s.MinimumSize ?? Length.Min(DefaultMinimum, s.Size)) : null });

    public void CommitMinimumSize()
    {
        if (LengthText.TryParse(MinimumSize, Culture, LengthUnit.Point, out var min) && min > Length.Zero && Frame is { } frame && min <= frame.Style.Size)
        {
            Change(EditLabels.ShrinkToFit, s => s with { MinimumSize = min });
        }
        else
        {
            Refresh();
        }
    }
}

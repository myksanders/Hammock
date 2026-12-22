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

/// <summary>A paragraph of the selected text frame in the paragraph list: its number and its first words.</summary>
internal sealed record ParagraphItem(int Index, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A choice in the paragraph style list: a project style, or none (the paragraph has a look of its own).</summary>
internal sealed record ParagraphStyleItem(ParagraphStyleId? Id, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// The Text panel: the selected text frame's paragraphs (decision P), each with its words (fixed words with fields in
/// braces, Markdown for emphasis) and look: font, face, size, colour, alignment, line spacing, space around it and a line
/// above it, or a paragraph style it shares; how the frame fits them (down the frame, shrinking); and adding font
/// files to the project. It shows the first selected frame. With one frame selected the look applies to the chosen
/// paragraph, and to its paragraph style when it has one (every paragraph in that style changes); with several, it
/// applies to all their paragraphs.
/// </summary>
internal sealed partial class TextViewModel : ObservableObject
{
    // Faces a family is offered in when its own aren't known (a missing font).
    private static readonly FontFace[] UsualFaces = [new(TextStyle.Regular, false), new(TextStyle.Regular, true), new(TextStyle.Bold, false), new(TextStyle.Bold, true)];

    private const double DefaultShrinkTo = 0.6d;

    private static readonly Length DefaultDivider = Length.Point(0.5m);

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

    /// <summary>The chosen paragraph of the first selected frame.</summary>
    private TextParagraph? Paragraph => Frame is { } frame ? frame.Paragraphs[Math.Clamp(SelectedParagraph, 0, frame.Paragraphs.Count - 1)] : null;

    /// <summary>Whether exactly one text frame is selected: its paragraphs can be added, removed and moved one by one.</summary>
    [ObservableProperty]
    private bool _isSingle;

    public ObservableCollection<ParagraphItem> Paragraphs { get; } = [];

    /// <summary>The paragraph the words and look show, counted from 0.</summary>
    [ObservableProperty]
    private int _selectedParagraph;

    [ObservableProperty]
    private bool _hasParagraphs;

    public ObservableCollection<ParagraphStyleItem> ParagraphStyles { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStyled))]
    private ParagraphStyleItem? _paragraphStyle;

    /// <summary>Whether the chosen paragraph takes its look from a paragraph style.</summary>
    public bool IsStyled => ParagraphStyle?.Id is not null;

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

    /// <summary>The space above the paragraph, in points, where another comes before it.</summary>
    [ObservableProperty]
    private string _spaceBefore = "";

    /// <summary>The space below the paragraph, in points, where another comes after it.</summary>
    [ObservableProperty]
    private string _spaceAfter = "";

    /// <summary>The space between the paragraphs of a field's value, one per line of it, in points (decision S, ADR 0035).</summary>
    [ObservableProperty]
    private string _spaceBetween = "";

    /// <summary>The mark before a bulleted paragraph (a line of a value starting <c>- </c>).</summary>
    [ObservableProperty]
    private string _bullet = "";

    /// <summary>How far a bulleted paragraph's lines start in, in points; empty for just past the bullet.</summary>
    [ObservableProperty]
    private string _bulletIndent = "";

    /// <summary>Whether a line is drawn above the paragraph, between it and the one before.</summary>
    [ObservableProperty]
    private bool _divider;

    /// <summary>Whether the paragraph is rules text: keywords and text rules style it (ADR 0031, 0032).</summary>
    [ObservableProperty]
    private bool _rulesText;

    /// <summary>How thick the line above is, in points.</summary>
    [ObservableProperty]
    private string _dividerThickness = "";

    /// <summary>How far in from each side of the frame the line above stops, in points.</summary>
    [ObservableProperty]
    private string _dividerInset = "";

    [ObservableProperty]
    private string _dividerColour = "";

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

    /// <summary>How far the text may shrink, as a percentage of its size, e.g. "60%".</summary>
    [ObservableProperty]
    private string _shrinkTo = "";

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

            IsSingle = Session?.SelectedText.Count == 1;
            ShowParagraphs(frame);
            var paragraph = Paragraph!;
            var style = paragraph.Style;
            ShowParagraphStyles(paragraph);
            Words = TextContent.Format(paragraph.Content, Current.Schema, IsSymbol);
            WordsProblem = null;
            ShowFamily(style);
            Size = Points(style.Size);
            Colour = ColourText.Format(style.Colour, Current, Culture);
            Chip = ColourBrushes.For(style.Colour, Current);
            Alignment = style.Alignment;
            Leading = Percent(style.Leading);
            SpaceBefore = Points(style.SpaceBefore);
            SpaceAfter = Points(style.SpaceAfter);
            SpaceBetween = Points(style.SpaceBetween);
            Bullet = style.Bullet;
            BulletIndent = style.BulletIndent is { } indent ? Points(indent) : string.Empty;
            Divider = style.Divider is not null;
            RulesText = style.RulesText;
            DividerThickness = Points(style.Divider?.Thickness ?? DefaultDivider);
            DividerInset = Points(style.Divider?.Inset ?? Length.Zero);
            DividerColour = ColourText.Format(style.Divider?.Colour ?? style.Colour, Current, Culture);
            VerticalAlignment = frame.Fit.VerticalAlignment;
            Shrink = frame.Fit.ShrinkTo is not null;
            ShrinkTo = Percent(frame.Fit.ShrinkTo ?? DefaultShrinkTo);
            Notice = NoticeFor(frame);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void ShowParagraphs(TextLayer frame)
    {
        SelectedParagraph = Math.Clamp(SelectedParagraph, 0, frame.Paragraphs.Count - 1);
        var items = frame.Paragraphs.Select((p, i) => new ParagraphItem(i, ParagraphLabel(i, p))).ToList();
        if (!items.SequenceEqual(Paragraphs))
        {
            var keep = SelectedParagraph;
            Paragraphs.Clear();
            foreach (var item in items)
            {
                Paragraphs.Add(item);
            }

            // The list lost its selection while refilling; show the chosen paragraph again even if its number didn't change.
            SelectedParagraph = keep;
            OnPropertyChanged(nameof(SelectedParagraph));
        }

        HasParagraphs = frame.Paragraphs.Count > 1;
    }

    // "2 · Effect: {Effect}": the paragraph's number and the start of its words.
    private string ParagraphLabel(int index, TextParagraph paragraph)
    {
        const int Longest = 28;
        var words = TextContent.Format(paragraph.Content, Current.Schema, IsSymbol).ReplaceLineEndings(" ");
        if (words.Length > Longest)
        {
            words = string.Concat(words.AsSpan(0, Longest - 1), "…");
        }

        return Wording.Format(Strings.Text_ParagraphItem, index + 1, words);
    }

    private void ShowParagraphStyles(TextParagraph paragraph)
    {
        List<ParagraphStyleItem> items = [new(null, Strings.Text_NoParagraphStyle), .. Current.ParagraphStyles.Select(s => new ParagraphStyleItem(s.Id, s.Name))];
        if (!items.SequenceEqual(ParagraphStyles))
        {
            ParagraphStyles.Clear();
            foreach (var item in items)
            {
                ParagraphStyles.Add(item);
            }
        }

        ParagraphStyle = ParagraphStyles.FirstOrDefault(i => i.Id == paragraph.Linked) ?? ParagraphStyles[0];
        OnPropertyChanged(nameof(ParagraphStyle));
    }

    /// <summary>
    /// The paragraph of <paramref name="frame"/> that words go into: the one chosen here when the panel shows that frame,
    /// else its first.
    /// </summary>
    public int ParagraphOf(TextLayer frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return Frame?.Id == frame.Id && SelectedParagraph < frame.Paragraphs.Count ? Math.Max(0, SelectedParagraph) : 0;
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
            { HasUnknownSymbols: true } => Strings.Text_UnknownSymbols,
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

    private static string Percent(double fraction) => (fraction * 100).ToString("0.#", Culture) + "%";

    private static bool TryPercent(string text, out double fraction)
    {
        var number = text.Trim().TrimEnd('%').Trim();
        var parsed = decimal.TryParse(number, NumberStyles.Number, Culture, out var percent) && percent > 0;
        fraction = parsed ? (double)percent / 100 : 0;
        return parsed;
    }

    // A change to the look: of the chosen paragraph's style when it has one (so every paragraph in it changes), else of
    // the chosen paragraph of the one selected frame, else of every paragraph of the selected frames.
    private void Change(string label, Func<TextStyle, TextStyle> change)
    {
        if (_refreshing || Session is not { } session)
        {
            return;
        }

        if (IsSingle && Paragraph?.Linked is { } linked && Current.FindParagraphStyle(linked) is not null)
        {
            _design.Do(() => _design.Owner.Session.ParagraphStyles.Redefine(label, linked, change));
        }
        else
        {
            _design.Do(() => session.SetTextStyle(label, change, IsSingle ? SelectedParagraph : null));
        }
    }

    private void ChangeFit(string label, Func<TextFit, TextFit> change)
    {
        if (!_refreshing)
        {
            _design.Do(() => Session?.SetTextFit(label, change));
        }
    }

    // --- Paragraphs ---

    partial void OnSelectedParagraphChanged(int value)
    {
        if (!_refreshing && value >= 0)
        {
            Refresh();
        }
    }

    /// <summary>Adds a paragraph after the chosen one, in its look, and chooses it.</summary>
    [RelayCommand]
    private void AddParagraph()
    {
        if (IsSingle)
        {
            var after = SelectedParagraph;
            _design.Do(() => Session?.AddParagraph(after, [new LiteralText(_design.Names.Text)]));
            SelectedParagraph = after + 1;
        }
    }

    [RelayCommand]
    private void RemoveParagraph()
    {
        if (IsSingle && Frame is { Paragraphs.Count: > 1 })
        {
            var index = SelectedParagraph;
            _design.Do(() => Session?.RemoveParagraph(index));
        }
    }

    [RelayCommand]
    private void MoveParagraphUp() => MoveParagraph(-1);

    [RelayCommand]
    private void MoveParagraphDown() => MoveParagraph(1);

    private void MoveParagraph(int by)
    {
        if (IsSingle && Frame is { } frame)
        {
            var (from, to) = (SelectedParagraph, SelectedParagraph + by);
            if (to >= 0 && to < frame.Paragraphs.Count)
            {
                _design.Do(() => Session?.MoveParagraph(from, to));
                SelectedParagraph = to;
            }
        }
    }

    // --- Paragraph styles ---

    partial void OnParagraphStyleChanged(ParagraphStyleItem? value)
    {
        if (_refreshing || value is null || Paragraph is not { } paragraph || value.Id == paragraph.Linked)
        {
            return;
        }

        var style = value.Id is { } id ? Current.FindParagraphStyle(id) : null;
        var index = SelectedParagraph;
        _design.Do(() => Session?.LinkParagraphStyle(index, style));
    }

    /// <summary>Makes a paragraph style from the chosen paragraph's look, and gives it that style.</summary>
    [RelayCommand]
    private async Task NewParagraphStyleAsync()
    {
        if (!IsSingle || Session is not { } session || Frame is not { } frame)
        {
            return;
        }

        var (template, index) = (session.TemplateId, SelectedParagraph);
        var styles = _design.Owner.Session.ParagraphStyles;
        var name = await _dialogs.PromptAsync(Strings.Text_NewStyleTitle, Strings.Text_StyleName, styles.FreeName(Strings.Text_NewStyleName), NameProblem(null));
        if (name is not null && Session?.TemplateId == template && Current.FindTemplate(template)?.FindLayer(frame.Id) is TextLayer)
        {
            _design.Do(() => styles.NewFromParagraph(template, frame.Id, index, name));
        }
    }

    [RelayCommand]
    private async Task RenameParagraphStyleAsync()
    {
        if (ParagraphStyle?.Id is not { } id || Current.FindParagraphStyle(id) is not { } style)
        {
            return;
        }

        var name = await _dialogs.PromptAsync(Strings.Text_RenameStyleTitle, Strings.Text_StyleName, style.Name, NameProblem(id));
        if (name is not null && Current.FindParagraphStyle(id) is not null)
        {
            _design.Do(() => _design.Owner.Session.ParagraphStyles.Rename(id, name));
        }
    }

    /// <summary>Deletes the chosen paragraph's style; the paragraphs in it keep their look.</summary>
    [RelayCommand]
    private void DeleteParagraphStyle()
    {
        if (ParagraphStyle?.Id is { } id && Current.FindParagraphStyle(id) is not null)
        {
            _design.Do(() => _design.Owner.Session.ParagraphStyles.Delete(id));
        }
    }

    private Func<string, string?> NameProblem(ParagraphStyleId? renaming) => name =>
        string.IsNullOrWhiteSpace(name) ? Strings.Text_StyleNameEmpty
        : Current.ParagraphStyles.Any(s => s.Id != renaming && string.Equals(s.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)) ? Strings.Text_StyleNameTaken
        : null;

    // --- Words ---

    // In the frame's own words, {Name} is a symbol when no field has the name (ADR 0030), or a keyword when no symbol has
    // it either (ADR 0031): both keep their braces in the frame's words.
    private bool IsSymbol(string name) => Current.FindSymbol(name) is not null || Current.FindKeyword(name) is not null;

    public void CommitWords()
    {
        var reading = TextContent.Parse(Words, Current.Schema, IsSymbol);
        WordsProblem = reading.Problem switch
        {
            TextContentProblem.UnknownField => Wording.Format(Strings.Text_UnknownFieldOrSymbol, reading.Field),
            TextContentProblem.Unclosed => Strings.Text_Unclosed,
            _ => null,
        };
        if (reading.Succeeded && Paragraph is { } paragraph && !reading.Parts.Equals(paragraph.Content))
        {
            var index = SelectedParagraph;
            _design.Do(() => Session?.SetTextContent(reading.Parts, index));
        }
    }

    // --- Font and face ---

    partial void OnFamilyChanged(FontFamilyItem? value)
    {
        if (_refreshing || value is null || Paragraph is not { } paragraph || value.Missing)
        {
            return;
        }

        // The new family's face closest to the one in use: the same slant if it has it, then the nearest weight.
        var faces = value.Faces.Count > 0 ? value.Faces : UsualFaces;
        var style = paragraph.Style;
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
            Change(EditLabels.FontSize, s => s with { Size = size });
        }
        else
        {
            Refresh();
        }
    }

    public void CommitColour()
    {
        var space = Paragraph is { } paragraph && Current.Resolve(paragraph.Style.Colour) is RgbColour rgb ? rgb.Space : RgbSpace.Srgb;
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
        var start = Paragraph?.Style.Colour ?? RgbColour.Black;
        return _design.PickLayerColourAsync(start, BoundProperty.TextColour, [.. frames.Select(f => f.Id)], ApplyColour);
    }

    /// <summary>Gives the selected frames' text one colour (a swatch, say).</summary>
    public void ApplyColour(Colour colour) => Change(EditLabels.TextColour, s => s with { Colour = colour });

    public void CommitLeading()
    {
        if (TryPercent(Leading, out var leading))
        {
            Change(EditLabels.Leading, s => s with { Leading = leading });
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
    private void AlignInFrame(VerticalAlignment alignment) => ChangeFit(EditLabels.AlignTextDown, f => f with { VerticalAlignment = alignment });

    // --- Space around paragraphs, and the line above ---

    public void CommitSpaceBefore() => CommitSpace(SpaceBefore, (s, space) => s with { SpaceBefore = space });

    public void CommitSpaceAfter() => CommitSpace(SpaceAfter, (s, space) => s with { SpaceAfter = space });

    public void CommitSpaceBetween() => CommitSpace(SpaceBetween, (s, space) => s with { SpaceBetween = space });

    /// <summary>Sets the bullet's mark as typed; left empty, the round bullet comes back.</summary>
    public void CommitBullet()
    {
        var mark = Bullet.Trim();
        Change(EditLabels.ParagraphBullet, s => s with { Bullet = mark.Length > 0 ? mark : TextStyle.DefaultBullet });
    }

    /// <summary>Sets how far a bullet's lines start in; left empty, they start just past the bullet.</summary>
    public void CommitBulletIndent()
    {
        if (string.IsNullOrWhiteSpace(BulletIndent))
        {
            Change(EditLabels.ParagraphBullet, s => s with { BulletIndent = null });
        }
        else if (LengthText.TryParse(BulletIndent, Culture, LengthUnit.Point, out var indent) && indent >= Length.Zero)
        {
            Change(EditLabels.ParagraphBullet, s => s with { BulletIndent = indent });
        }
        else
        {
            Refresh();
        }
    }

    private void CommitSpace(string text, Func<TextStyle, Length, TextStyle> change)
    {
        if (LengthText.TryParse(text, Culture, LengthUnit.Point, out var space) && space >= Length.Zero)
        {
            Change(EditLabels.ParagraphSpacing, s => change(s, space));
        }
        else
        {
            Refresh();
        }
    }

    partial void OnRulesTextChanged(bool value) => Change(EditLabels.ParagraphRulesText, s => s with { RulesText = value });

    partial void OnDividerChanged(bool value) =>
        Change(EditLabels.ParagraphDivider, s => s with { Divider = value ? s.Divider ?? new ParagraphDivider(s.Colour, DefaultDivider) : null });

    public void CommitDivider()
    {
        var parsed = LengthText.TryParse(DividerThickness, Culture, LengthUnit.Point, out var thickness) & thickness > Length.Zero
            & LengthText.TryParse(DividerInset, Culture, LengthUnit.Point, out var inset) & inset >= Length.Zero
            & ColourText.TryParse(DividerColour, Current, Culture, RgbSpace.Srgb, out var colour);
        if (parsed && Divider)
        {
            Change(EditLabels.ParagraphDivider, s => s with { Divider = new ParagraphDivider(colour, thickness, inset) });
        }
        else
        {
            Refresh();
        }
    }

    // --- Shrink to fit ---

    partial void OnShrinkChanged(bool value) =>
        ChangeFit(EditLabels.ShrinkToFit, f => f with { ShrinkTo = value ? f.ShrinkTo ?? DefaultShrinkTo : null });

    public void CommitShrinkTo()
    {
        if (TryPercent(ShrinkTo, out var fraction) && fraction < 1 && Shrink)
        {
            ChangeFit(EditLabels.ShrinkToFit, f => f with { ShrinkTo = fraction });
        }
        else
        {
            Refresh();
        }
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Hammock.Services.Help;

namespace Hammock.App.Controls;

/// <summary>A paragraph of the guide: styled words that can be selected and copied, with links that can be clicked.</summary>
public sealed class GuideText : SelectableTextBlock
{
    public static readonly StyledProperty<IBrush?> LinkBrushProperty = AvaloniaProperty.Register<GuideText, IBrush?>(nameof(LinkBrush));

    public static readonly StyledProperty<IBrush?> CodeBrushProperty = AvaloniaProperty.Register<GuideText, IBrush?>(nameof(CodeBrush));

    public static readonly StyledProperty<IBrush?> StrongBrushProperty = AvaloniaProperty.Register<GuideText, IBrush?>(nameof(StrongBrush));

    // Where each link's words are, counted in characters from the paragraph's start.
    private readonly List<(int Start, int End, GuideLink Link)> _links = [];

    public GuideText(IReadOnlyList<GuideSpan> spans)
    {
        ArgumentNullException.ThrowIfNull(spans);
        TextWrapping = TextWrapping.Wrap;
        var at = 0;
        foreach (var span in spans)
        {
            var run = new Run(span.Text);
            if (span.Bold)
            {
                run.FontWeight = FontWeight.SemiBold;
            }

            if (span.Italic)
            {
                run.FontStyle = FontStyle.Italic;
            }

            if (span.Link is { } link)
            {
                _links.Add((at, at + span.Text.Length, link));
                run[!TextElement.ForegroundProperty] = this[!LinkBrushProperty];
                run.TextDecorations = Avalonia.Media.TextDecorations.Underline;
            }
            else if (span.Code)
            {
                run[!TextElement.ForegroundProperty] = this[!CodeBrushProperty];
            }
            else if (span.Bold)
            {
                run[!TextElement.ForegroundProperty] = this[!StrongBrushProperty];
            }

            Inlines!.Add(run);
            at += span.Text.Length;
        }
    }

    /// <summary>A link was clicked.</summary>
    public event EventHandler<GuideLink>? Followed;

    public IBrush? LinkBrush
    {
        get => GetValue(LinkBrushProperty);
        set => SetValue(LinkBrushProperty, value);
    }

    /// <summary>For text shown as typed, such as <c>{Name}</c>.</summary>
    public IBrush? CodeBrush
    {
        get => GetValue(CodeBrushProperty);
        set => SetValue(CodeBrushProperty, value);
    }

    /// <summary>For bold words, which name things in the app.</summary>
    public IBrush? StrongBrush
    {
        get => GetValue(StrongBrushProperty);
        set => SetValue(StrongBrushProperty, value);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (LinkAt(e.GetPosition(this)) is null)
        {
            ClearValue(CursorProperty);
        }
        else
        {
            Cursor = new Cursor(StandardCursorType.Hand);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerReleased(e);

        // Dragging across a link selects its words rather than following it.
        if (e.InitialPressMouseButton == MouseButton.Left && SelectionStart == SelectionEnd && LinkAt(e.GetPosition(this)) is { } link)
        {
            Followed?.Invoke(this, link);
        }
    }

    private GuideLink? LinkAt(Point point)
    {
        if (_links.Count == 0)
        {
            return null;
        }

        var hit = TextLayout.HitTestPoint(point);
        return hit.IsInside ? _links.Find(l => hit.TextPosition >= l.Start && hit.TextPosition < l.End).Link : null;
    }
}

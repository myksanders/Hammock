using CommunityToolkit.Mvvm.ComponentModel;
using Hammock.App.Resources;
using Hammock.Model.Units;

namespace Hammock.App.ViewModels;

/// <summary>A card size to choose, with its name; without a size, one to type.</summary>
internal sealed record CardSizeChoice(string Label, PhysicalSize? Size)
{
    public override string ToString() => Label;
}

/// <summary>A card size: one with a name, or a width and height to type. Either follows the other.</summary>
internal sealed partial class SizePickerViewModel : ObservableObject
{
    private static readonly Length Smallest = Length.Millimetre(10);
    private static readonly Length Largest = Length.Millimetre(400);

    private readonly Action _changed;
    private bool _following;

    /// <param name="size">The size to start with.</param>
    /// <param name="changed">Called when another size is chosen or typed.</param>
    public SizePickerViewModel(PhysicalSize size, Action changed)
    {
        _changed = changed;
        _choice = Choices[^1];
        _width = _height = string.Empty;
        Show(size);
    }

    /// <summary>The sizes with names of their own, the usual one first, and one to type.</summary>
    public static IReadOnlyList<CardSizeChoice> Choices { get; } =
    [
        Named(Strings.Size_Poker, PhysicalSize.Cards.Poker),
        Named(Strings.Size_UsPoker, PhysicalSize.Cards.UsPoker),
        Named(Strings.Size_Bridge, PhysicalSize.Cards.Bridge),
        Named(Strings.Size_Japanese, PhysicalSize.Cards.Japanese),
        Named(Strings.Size_Euro, PhysicalSize.Cards.Euro),
        Named(Strings.Size_Tarot, PhysicalSize.Cards.Tarot),
        Named(Strings.Size_MiniAmerican, PhysicalSize.Cards.MiniAmerican),
        Named(Strings.Size_MiniEuropean, PhysicalSize.Cards.MiniEuropean),
        Named(Strings.Size_Square, PhysicalSize.Cards.Square),
        Named(Strings.Size_MiniSquare, PhysicalSize.Cards.MiniSquare),
        Named(Strings.Size_Jumbo, PhysicalSize.Cards.Jumbo),
        new CardSizeChoice(Strings.Size_Custom, null),
    ];

    [ObservableProperty]
    private CardSizeChoice _choice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Problem))]
    private string _width;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Problem))]
    private string _height;

    /// <summary>The size, or null while what is typed isn't one.</summary>
    public PhysicalSize? Size => Read(Width) is { } w && Read(Height) is { } h ? new PhysicalSize(w, h) : null;

    /// <summary>What is wrong with what is typed, or null.</summary>
    public string? Problem => Size is null ? Wording.Format(Strings.Size_Problem, Text(Smallest), Text(Largest)) : null;

    /// <summary>Shows another size, without calling it a change.</summary>
    public void Show(PhysicalSize size)
    {
        _following = true;
        (Width, Height) = (Text(size.Width), Text(size.Height));
        Choice = NameOf(size);
        _following = false;
    }

    private static CardSizeChoice Named(string name, PhysicalSize size) => new(Wording.Format(Strings.Size_Preset, name, ProjectViewModel.SizeText(size)), size);

    private static CardSizeChoice NameOf(PhysicalSize? size) =>
        Choices.FirstOrDefault(c => c.Size is { } named && (named == size || named.Rotated == size)) ?? Choices[^1];

    private static string Text(Length length) => LengthText.Format(length, LengthUnit.Millimetre, Wording.Culture);

    private static Length? Read(string text) =>
        LengthText.TryParse(text, Wording.Culture, LengthUnit.Millimetre, out var length) && length >= Smallest && length <= Largest ? length : null;

    // A named size, the way up that the size is now. Choosing "Custom size" keeps the numbers, to change them.
    partial void OnChoiceChanged(CardSizeChoice value)
    {
        if (!_following && value?.Size is { } size)
        {
            Show(Size is { IsPortrait: false } ? size.Rotated : size);
            _changed();
        }
    }

    partial void OnWidthChanged(string value) => Typed();

    partial void OnHeightChanged(string value) => Typed();

    private void Typed()
    {
        if (!_following)
        {
            _following = true;
            Choice = NameOf(Size);
            _following = false;
            _changed();
        }
    }
}

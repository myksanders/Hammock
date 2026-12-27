using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.Rendering.Space;
using Hammock.Services.Export;
using SkiaSharp;

namespace Hammock.App.ViewModels;

/// <summary>What was chosen the last time a picture or a turning card was saved, as places in the lists.</summary>
internal sealed record Save3DChoices(int Shape = 0, int PictureSize = 1, int GifSize = 1, int Backdrop = 0, int Movement = 0, int Length = 2, int Rate = 2, int Format = 0);

/// <summary>
/// Save picture and Save turning card, from the 3D window (ADR 0064): the card as it is held there, in a frame of a chosen shape where it can still be turned,
/// zoomed and lit. A picture is a PNG; a turning card a GIF that goes round for ever, or a folder of pictures for a video program.
/// </summary>
internal sealed partial class Save3DViewModel : ObservableObject, IDisposable
{
    // The longest side in pixels.
    private static readonly int[] PictureSizes = [1080, 1920, 2880, 3840];
    private static readonly int[] GifSizes = [480, 640, 800, 1080];
    private static readonly (int Wide, int High)[] Shapes = [(4, 5), (1, 1), (16, 9), (9, 16)];
    private static readonly int[] Lengths = [2, 3, 4, 6, 8];
    private static readonly int[] Rates = [24, 25, 30, 60];

    // A GIF counts in hundredths of a second: 25 pictures a second.
    private const int GifHundredths = 4;

    private readonly ProjectViewModel _project;
    private readonly Card3DViewModel _card;
    private readonly IDialogs _dialogs;
    private CancellationTokenSource? _cancel;

    public Save3DViewModel(ProjectViewModel project, Card3DViewModel card, IDialogs dialogs, bool isTurning)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(card);
        (_project, _card, _dialogs, IsTurning) = (project, card, dialogs, isTurning);
        (_shape, _pictureSize, _gifSize, _backdrop, _movement, _length, _rate, _format) = project.Save3D;
        Lighting = card.Lighting;
        _light = card.Light;
        _body = card.Body;
        Motion.TipsTheOtherWay = card.Motion.TipsTheOtherWay;
        Motion.Place(card.Motion.Held(), card.Motion.Zoom, card.Motion.Shift);
        card.PropertyChanged += OnCardChanged;
        Take();
    }

    /// <summary>A turning card, not one picture.</summary>
    public bool IsTurning { get; }

    public bool IsStill => !IsTurning;

    public string Title => IsTurning ? Strings.Save3D_TurningTitle : Strings.Save3D_PictureTitle;

    public CardMotion Motion { get; } = new() { Sways = false };

    /// <summary>What draws the pictures. The window's view does, where there is a graphics card.</summary>
    internal ICardPainter3D Painter { get; set; } = ProcessorPainter.Instance;

    [ObservableProperty]
    private CardBody? _body;

    public int Lighting { get; }

    [ObservableProperty]
    private LightAngle _light;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Ratio), nameof(SizeText))]
    private int _shape;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeText))]
    private int _pictureSize;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeText))]
    private int _gifSize;

    /// <summary>The place of the <see cref="CardBackdrop"/> in the list.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownBackdrop), nameof(IsSeeThrough))]
    private int _backdrop;

    /// <summary>0: all the way round, 1: a sway.</summary>
    [ObservableProperty]
    private int _movement;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeText))]
    private int _length;

    /// <summary>How many pictures a second, for a video program.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeText))]
    private int _rate;

    /// <summary>0: a GIF, 1: a folder of pictures.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGif), nameof(IsPictures), nameof(IsFolder), nameof(CanBeSeeThrough), nameof(ShownBackdrop), nameof(IsSeeThrough), nameof(SizeText))]
    private int _format;

    public bool IsGif => IsTurning && Format == 0;

    /// <summary>Pictures as large as a screen may show: one, or a folder of them.</summary>
    public bool IsPictures => !IsGif;

    public bool IsFolder => IsTurning && Format == 1;

    /// <summary>In a GIF a pixel is there or it isn't, so neither a soft shadow nor a clean outline would survive.</summary>
    public bool CanBeSeeThrough => !IsGif;

    public CardBackdrop ShownBackdrop => CanBeSeeThrough ? (CardBackdrop)Backdrop : CardBackdrop.Scene;

    public bool IsSeeThrough => ShownBackdrop != CardBackdrop.Scene;

    public double Ratio => Shapes[Shape].Wide / (double)Shapes[Shape].High;

    /// <summary>The picture's size in pixels.</summary>
    public SKSizeI Size
    {
        get
        {
            var longest = IsGif ? GifSizes[GifSize] : PictureSizes[PictureSize];
            var (wide, high) = Shapes[Shape];
            var unit = longest / (double)Math.Max(wide, high);

            // Even numbers, as video programs want them.
            return new SKSizeI(2 * (int)Math.Round(unit * wide / 2), 2 * (int)Math.Round(unit * high / 2));
        }
    }

    private int Seconds => Lengths[Length];

    private int Count => IsGif ? Seconds * 100 / GifHundredths : Seconds * Rates[Rate];

    /// <summary>"1536 × 1920 px", "100 pictures of 512 × 640 px".</summary>
    public string SizeText
    {
        get
        {
            var size = Wording.Format(Strings.Export_PixelSize, Size.Width, Size.Height);
            return IsTurning ? Wording.Format(Strings.Save3D_Frames, Count, size) : size;
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChoose))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private bool _isRunning;

    public bool CanChoose => !IsRunning;

    [ObservableProperty]
    private int _done;

    [ObservableProperty]
    private int _total;

    [ObservableProperty]
    private string? _problem;

    /// <summary>What was saved, once it is.</summary>
    [ObservableProperty]
    private string? _result;

    // Where the last file is.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFolder))]
    private string? _folder;

    public bool HasFolder => Folder is not null;

    private bool CanSave => !IsRunning && Body is not null;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        (Problem, Result, Folder) = (null, null, null);
        var name = ExportNames.Safe(Wording.Format(IsTurning ? Strings.Save3D_TurningName : Strings.Save3D_PictureName, _card.Label));
        var path = IsFolder ? await _dialogs.PickExportFolderAsync(Strings.Save3D_ChooseFolder)
            : await _dialogs.PickPictureToSaveAsync(Title, name + (IsGif ? ".gif" : ".png"), IsGif ? ".gif" : ".png");
        if (path is null)
        {
            return;
        }

        var (size, view) = (Size, new CardView(Motion.Held(), Motion.Zoom, (CardLighting)Lighting, Light, ShownBackdrop) { Shift = Motion.Shift });
        (Done, Total, IsRunning) = (0, IsTurning ? Count : 0, true);
        using var cancel = _cancel = new CancellationTokenSource();
        try
        {
            if (Body is not { } shown || await _card.Faces.AtLeastAsync(CardSpace.PixelsPerMillimetre(size, shown.Size, view.Zoom)) is not { } body)
            {
                return;
            }

            cancel.Token.ThrowIfCancellationRequested();
            var progress = new Progress<int>(n => Done = n);
            if (IsStill)
            {
                await CardPictureFiles.WritePictureAsync(path, view, size, body, Painter, cancel.Token);
            }
            else
            {
                var loop = Loop;
                CardView[] views = [.. Enumerable.Range(0, Count).Select(i => view with { Pose = loop.At(view.Pose, i / (double)Count) })];
                if (IsGif)
                {
                    await CardPictureFiles.WriteGifAsync(path, views, GifHundredths, size, body, Painter, progress, cancel.Token);
                }
                else
                {
                    path = NewFolder(path, name);
                    await CardPictureFiles.WritePicturesAsync(path, name, views, size, body, Painter, progress, cancel.Token);
                }
            }

            Folder = IsFolder ? path : Path.GetDirectoryName(path);
            Result = IsFolder ? Wording.Format(Strings.Save3D_SavedPictures, Count, Path.GetFileName(path))
                : Wording.Format(Strings.Save3D_Saved, Path.GetFileName(path), Wording.Format(Strings.Save3D_Megabytes, Math.Max(new FileInfo(path).Length / 1e6, 0.1).ToString("0.0", Wording.Culture)));
        }
        catch (OperationCanceledException)
        {
            Result = Strings.Export_Cancelled;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Problem = Wording.Format(Strings.Save3D_Failed, e.Message);
        }
        finally
        {
            _cancel = null;
            IsRunning = false;
        }
    }

    [RelayCommand]
    private void Cancel() => _cancel?.Cancel();

    [RelayCommand]
    private Task ShowFolderAsync() => Folder is { } folder ? _dialogs.ShowFolderAsync(folder) : Task.CompletedTask;

    public void Dispose()
    {
        _cancel?.Cancel();
        _card.PropertyChanged -= OnCardChanged;
    }

    private CardLoop Loop => new(Movement == 0, Seconds);

    // Never into a folder that is there already: the pictures of two cards would mix.
    private static string NewFolder(string parent, string name)
    {
        var folder = Path.Combine(parent, name);
        for (var n = 2; Path.Exists(folder); n++)
        {
            folder = Path.Combine(parent, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{name} ({n})"));
        }

        return folder;
    }

    private void Take()
    {
        Motion.Loop = IsTurning ? Loop : null;
        _project.Save3D = new Save3DChoices(Shape, PictureSize, GifSize, Backdrop, Movement, Length, Rate, Format);
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(Shape) or nameof(PictureSize) or nameof(GifSize) or nameof(Backdrop) or nameof(Movement) or nameof(Length) or nameof(Rate) or nameof(Format))
        {
            Take();
        }
    }

    // The card may be drawn more finely, or changed, while the window is open.
    private void OnCardChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Card3DViewModel.Body))
        {
            Body = _card.Body;
            SaveCommand.NotifyCanExecuteChanged();
        }
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Rendering.Space;
using Hammock.Services.Preferences;

namespace Hammock.App.ViewModels;

/// <summary>
/// View &gt; Card in 3D (ADR 0064): the current card as an object to turn in the hand, front and back, with its foil, gloss and height in the light. It
/// follows the card chosen in Cards and Design and every change to it; opened from a card's own window, it follows that one.
/// </summary>
internal sealed partial class Card3DViewModel : ObservableObject
{
    private readonly ProjectViewModel _project;
    private readonly CardWindowViewModel? _window;
    private readonly CardFaces _faces = new();
    private readonly LightAngle[] _lights = [.. Enum.GetValues<CardLighting>().Select(CardView.LightOf)];
    private bool _stopped;

    public Card3DViewModel(ProjectViewModel project, CardWindowViewModel? window = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        (_project, _window) = (project, window);
        _lighting = project.Lighting3D;
        Light = _lights[_lighting];
        Motion.Place(new CardPose(-0.42, 0.12));
        _faces.Drawn += OnDrawn;
        _project.Document.Changed += OnDocumentChanged;
        _project.Preferences.Changed += OnPreferencesChanged;
        if (window is null)
        {
            _project.Design.PropertyChanged += OnDesignChanged;
        }
        else
        {
            window.PropertyChanged += OnWindowChanged;
        }

        TakePreferences();
        Refresh();
    }

    /// <summary>How the card is held and moves. The window's view moves it on and draws it.</summary>
    public CardMotion Motion { get; } = new();

    /// <summary>The card as it was last drawn, or null before the first time.</summary>
    [ObservableProperty]
    private CardBody? _body;

    [ObservableProperty]
    private string _title = Strings.Card3D_Title;

    /// <summary>The card's name, or what the window is called when it has none.</summary>
    public string Label { get; private set; } = Strings.Card3D_Title;

    /// <summary>There is no card to show, or none that has a template.</summary>
    [ObservableProperty]
    private bool _cannotShow;

    /// <summary>The place of the <see cref="CardLighting"/> in the list.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStudio), nameof(IsWindow), nameof(IsLamp))]
    private int _lighting;

    /// <summary>Where the main light is.</summary>
    [ObservableProperty]
    private LightAngle _light;

    /// <summary>The computer has no graphics card Hammock can use, so the card holds still and is drawn once it is let go.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSway))]
    private bool _isOnProcessor;

    public bool CanSway => !IsOnProcessor;

    /// <summary>Whether the card sways when it is left alone.</summary>
    public bool Sways
    {
        get => _project.Preferences.Current.CardSways;
        set => _project.Preferences.Set(_project.Preferences.Current with { CardSways = value });
    }

    /// <summary>It follows a card's own window, not the current card.</summary>
    public bool IsOfCardWindow => _window is not null;

    public bool IsStudio => Lighting == (int)CardLighting.Studio;

    public bool IsWindow => Lighting == (int)CardLighting.Window;

    public bool IsLamp => Lighting == (int)CardLighting.Lamp;

    /// <summary>The window should close: the project is closing, or the card is gone.</summary>
    public event EventHandler? Gone;

    /// <summary>Something moves again, so the view has to go on drawing.</summary>
    public event EventHandler? Moved;

    /// <summary>For whoever waits for the drawing.</summary>
    internal CardFaces Faces => _faces;

    [RelayCommand]
    private void LightWith(CardLighting lighting) => Lighting = (int)lighting;

    [RelayCommand]
    private void TurnOver()
    {
        Motion.TurnOver();
        Moved?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Straight ahead at its first size, with the light back in its place.</summary>
    [RelayCommand]
    private void Straighten()
    {
        Motion.Straighten();
        Light = CardView.LightOf((CardLighting)Lighting);
        Moved?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private Task SavePictureAsync() => _project.SaveIn3DAsync(this, isTurning: false);

    [RelayCommand]
    private Task SaveTurningAsync() => _project.SaveIn3DAsync(this, isTurning: true);

    /// <summary>Tips and turns the card by the keyboard, in parts of a drag across the window.</summary>
    public void Nudge(double right, double down)
    {
        Motion.Grab();
        Motion.Drag(right, down);
        Motion.Release();
        Moved?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The card as it is seen now.</summary>
    public CardView View() => new(Motion.Pose, Motion.Zoom, (CardLighting)Lighting, Light) { Shift = Motion.Shift };

    /// <summary>Stops following the project; done when nothing uses it any more.</summary>
    public Task StopAsync()
    {
        if (!_stopped)
        {
            _stopped = true;
            _project.Document.Changed -= OnDocumentChanged;
            _project.Preferences.Changed -= OnPreferencesChanged;
            _project.Design.PropertyChanged -= OnDesignChanged;
            if (_window is not null)
            {
                _window.PropertyChanged -= OnWindowChanged;
            }

            _project.Closed3D(this);
            Gone?.Invoke(this, EventArgs.Empty);
        }

        return _faces.StopAsync();
    }

    partial void OnLightingChanged(int value)
    {
        _project.Lighting3D = value;
        Light = _lights[value];
    }

    // Each lighting keeps the place its light was dragged to.
    partial void OnLightChanged(LightAngle value) => _lights[Lighting] = value;

    partial void OnIsOnProcessorChanged(bool value) => TakePreferences();

    private Project Current => _project.Document.Current;

    private void Refresh()
    {
        if (_stopped)
        {
            return;
        }

        var (card, front, back) = _window is null ? Designed() : Shown();
        var known = card is not null && Current.Cards.ContainsKey(card.Id);
        Label = known ? _project.CardLabel(card!) : Strings.Card3D_Title;
        Title = known ? Wording.Format(Strings.Card3D_TitleOf, Label) : Strings.Card3D_Title;
        CannotShow = front is null;
        if (front is null)
        {
            Body = null;
            return;
        }

        _faces.Show(new WantedCard(front, _project.Prepare(front), back, back is null ? CardSources.None : _project.Prepare(back), Current.Finishes));
    }

    // What Design shows, from both sides: the template open there with the card it is tried with, words being typed and all.
    private (Card? Card, DisplayList? Front, DisplayList? Back) Designed()
    {
        var design = _project.Design;
        var card = design.PreviewCardOrBlank;
        if (design.SelectedTemplate?.Id is not { } id || Current.FindTemplate(id) is not { } template)
        {
            return (card, null, null);
        }

        var typed = design.TextEditor?.Preview(card) ?? card;
        return (card, CardEvaluator.Evaluate(Current, template, typed, ProjectViewModel.ArtNames),
            Current.BackOf(template) is { } back ? CardEvaluator.Evaluate(Current, back, typed, ProjectViewModel.ArtNames) : null);
    }

    private (Card? Card, DisplayList? Front, DisplayList? Back) Shown()
    {
        if (Current.Cards.GetValueOrDefault(_window!.Card) is not { } card)
        {
            return default;
        }

        var typed = _window.TextEditor?.Preview(card) ?? card;
        return (card, CardEvaluator.Evaluate(Current, typed, ProjectViewModel.ArtNames), CardEvaluator.EvaluateBack(Current, typed, ProjectViewModel.ArtNames));
    }

    private void OnDrawn(object? sender, CardBody body)
    {
        if (!CannotShow)
        {
            Body = body;
        }
    }

    private void TakePreferences()
    {
        Motion.Sways = Sways && CanSway;
        Motion.TipsTheOtherWay = _project.Preferences.Current.TiltDrag == TiltDrag.AgainstPointer;
        OnPropertyChanged(nameof(Sways));
        Moved?.Invoke(this, EventArgs.Empty);
    }

    private void OnPreferencesChanged(object? sender, EventArgs e) => TakePreferences();

    // Design draws its canvas again for every change to its card, its template or a picture; the back and the stock may change without it.
    private void OnDocumentChanged(object? sender, Model.Editing.ChangeSet changes) => Refresh();

    private void OnDesignChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // Two cards may draw the same, and yet have a name each.
        if (e.PropertyName is nameof(DesignViewModel.Drawing) or nameof(DesignViewModel.PreviewCard))
        {
            Refresh();
        }
    }

    private void OnWindowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CardWindowViewModel.Drawing) or nameof(CardWindowViewModel.Card))
        {
            Refresh();
        }
    }
}

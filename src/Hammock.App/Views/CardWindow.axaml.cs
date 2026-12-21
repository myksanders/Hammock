using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Hammock.App.ViewModels;

namespace Hammock.App.Views;

/// <summary>A card shown large, from the gallery, with its text editable in place (<see cref="CardWindowViewModel"/>).</summary>
internal sealed partial class CardWindow : Window
{
    public CardWindow()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
        Canvas.TextDoubleClicked += (_, point) =>
        {
            if (Model?.EditTextAt(point) == true)
            {
                PlaceTextEditor();
                Dispatcher.UIThread.Post(TextEditBox.FocusWords, DispatcherPriority.Input);
            }
        };
        Canvas.ViewChanged += (_, _) => PlaceTextEditor();
        Canvas.PropertyChanged += (_, e) =>
        {
            // The card fills the window as it is resized.
            if (e.Property == BoundsProperty)
            {
                Canvas.FitCard();
            }
        };
    }

    private CardWindowViewModel? Model => DataContext as CardWindowViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Model is { } model)
        {
            model.Gone += (_, _) => Close();
            model.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(CardWindowViewModel.TextEditor))
                {
                    PlaceTextEditor();
                }
            };
        }
    }

    // Left and right step through the gallery's cards, unless the text is being edited.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Model is not { TextEditor: null } model)
        {
            return;
        }

        if (e.Key == Key.Left && model.PreviousCommand.CanExecute(null))
        {
            model.PreviousCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Right && model.NextCommand.CanExecute(null))
        {
            model.NextCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void PlaceTextEditor()
    {
        if (Model?.TextEditor is { } editor)
        {
            TextEditBox.PlaceUnder(Canvas, editor.Frame);
        }
    }
}

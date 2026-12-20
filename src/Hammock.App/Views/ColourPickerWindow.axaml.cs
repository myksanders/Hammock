using Avalonia.Controls;
using Avalonia.Input;
using Hammock.App.Controls;
using Hammock.App.ViewModels;

namespace Hammock.App.Views;

/// <summary>The colour picker. OK closes with true; the boxes apply when left, on Enter, or when dragged.</summary>
internal sealed partial class ColourPickerWindow : Window
{
    public ColourPickerWindow()
    {
        InitializeComponent();
        OkButton.Click += (_, _) =>
        {
            // A box still being typed in counts, as if it had been left.
            CommitAll();
            Close(true);
        };
        CancelButton.Click += (_, _) => Close(false);
        foreach (var box in new[] { HueBox, SaturationBox, BrightnessBox })
        {
            Wire(box, m => m.CommitHsb());
        }

        foreach (var box in new[] { RedBox, GreenBox, BlueBox })
        {
            Wire(box, m => m.CommitRgb());
        }

        foreach (var box in new[] { CyanBox, MagentaBox, YellowBox, BlackBox })
        {
            Wire(box, m => m.CommitCmyk());
        }

        Wire(HexBox, m => m.CommitHex());
    }

    private ColourPickerViewModel? Model => DataContext as ColourPickerViewModel;

    private TextBox? _editing;

    private void Wire(TextBox box, Action<ColourPickerViewModel> commit)
    {
        box.GotFocus += (_, _) => _editing = box;
        box.LostFocus += (_, _) =>
        {
            _editing = null;
            if (Model is { } m)
            {
                commit(m);
            }
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Model is { } m)
            {
                commit(m);
            }
        };
        if (box is NumberBox number)
        {
            number.Stepped += (_, _) =>
            {
                if (Model is { } m)
                {
                    commit(m);
                }
            };
        }
    }

    private void CommitAll()
    {
        if (_editing is { } box && Model is { } m)
        {
            if (box == HexBox)
            {
                m.CommitHex();
            }
            else if (box == RedBox || box == GreenBox || box == BlueBox)
            {
                m.CommitRgb();
            }
            else if (box == CyanBox || box == MagentaBox || box == YellowBox || box == BlackBox)
            {
                m.CommitCmyk();
            }
            else
            {
                m.CommitHsb();
            }
        }
    }
}

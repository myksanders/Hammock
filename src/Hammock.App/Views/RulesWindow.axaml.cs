using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Hammock.App.ViewModels;

namespace Hammock.App.Views;

/// <summary>The Variant rules window. Typed values apply when their box is left or on Enter, as the designer's boxes do.</summary>
internal sealed partial class RulesWindow : Window
{
    public RulesWindow()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
        foreach (var list in new Control[] { ClauseList, ChangeList })
        {
            list.AddHandler(LostFocusEvent, (_, e) => Commit(e));
            list.AddHandler(KeyDownEvent, (_, e) =>
            {
                if (e.Key == Key.Enter && Commit(e))
                {
                    e.Handled = true;
                }
            });
        }
    }

    // The row of the box the event came from, told to apply what was typed in it.
    private static bool Commit(RoutedEventArgs e)
    {
        if (e.Source is not TextBox box)
        {
            return false;
        }

        switch (box.DataContext)
        {
            case ClauseRow clause:
                clause.CommitText();
                return true;
            case ChangeRow change:
                change.CommitText();
                return true;
            default:
                return false;
        }
    }
}

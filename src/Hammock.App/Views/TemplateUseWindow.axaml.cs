using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Hammock.App.ViewModels;

namespace Hammock.App.Views;

/// <summary>The Templates for cards window. Typed values apply when their box is left, on Enter, or on OK.</summary>
internal sealed partial class TemplateUseWindow : Window
{
    public TemplateUseWindow()
    {
        InitializeComponent();
        OkButton.Click += (_, _) =>
        {
            if (FocusManager?.GetFocusedElement() is TextBox { DataContext: ClauseRow row })
            {
                row.CommitText();
            }

            Close(true);
        };
        CancelButton.Click += (_, _) => Close(false);
        ExceptionList.AddHandler(LostFocusEvent, (_, e) => Commit(e));
        ExceptionList.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && Commit(e))
            {
                e.Handled = true;
            }
        });
    }

    private static bool Commit(RoutedEventArgs e)
    {
        if (e.Source is TextBox { DataContext: ClauseRow row })
        {
            row.CommitText();
            return true;
        }

        return false;
    }
}

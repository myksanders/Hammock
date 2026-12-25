using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Hammock.App.Views;

/// <summary>The New template window.</summary>
internal sealed partial class NewTemplateWindow : Window
{
    public NewTemplateWindow()
    {
        InitializeComponent();
        CreateButton.Click += (_, _) => Close(true);
        CancelButton.Click += (_, _) => Close(false);
        StartList.DoubleTapped += (_, e) =>
        {
            // Only on a picture, not on the space between them.
            if (CreateButton.IsEffectivelyEnabled && e.Source is Avalonia.Visual v && v.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not null)
            {
                Close(true);
            }
        };
        // The suggested name changes with the choice, and stays selected to type over.
        StartList.SelectionChanged += (_, _) => Dispatcher.UIThread.Post(NameBox.SelectAll);
        Opened += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }
}

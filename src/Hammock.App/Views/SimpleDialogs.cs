using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Hammock.App.Resources;
using Hammock.App.ViewModels;

namespace Hammock.App.Views;

/// <summary>Asks for one line of text, showing a problem with it as the person types.</summary>
internal sealed class PromptWindow : Window
{
    private readonly TextBox _box;
    private readonly TextBlock _problem;
    private readonly Button _ok;
    private readonly Func<string, string?> _validate;

    public PromptWindow(string title, string label, string initial, Func<string, string?> validate)
    {
        _validate = validate;
        Title = title;
        Classes.Add("dialog");
        SizeToContent = SizeToContent.Height;
        Width = 420;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _box = new TextBox { Text = initial };
        _problem = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, Classes = { "problem" } };
        _ok = new Button { Content = Strings.Button_OK, IsDefault = true, Classes = { "accent" } };
        var cancel = new Button { Content = Strings.Button_Cancel, IsCancel = true };
        _ok.Click += (_, _) => Close(_box.Text?.Trim());
        cancel.Click += (_, _) => Close(null);
        _box.TextChanged += (_, _) => Check();
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = label },
                _box,
                _problem,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { _ok, cancel } },
            },
        };
        Check();
        Opened += (_, _) =>
        {
            _box.Focus();
            _box.SelectAll();
        };
    }

    private void Check()
    {
        var problem = _validate(_box.Text ?? "");
        _problem.Text = problem ?? "";
        _problem.IsVisible = problem is not null;
        _ok.IsEnabled = problem is null;
    }
}

/// <summary>A message with a row of buttons; returns the index of the button pressed.</summary>
internal sealed class ChooseWindow : Window
{
    public ChooseWindow(string title, string message, IReadOnlyList<DialogOption> options)
    {
        Title = title;
        Classes.Add("dialog");
        SizeToContent = SizeToContent.Height;
        Width = 480;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        for (var i = 0; i < options.Count; i++)
        {
            var index = i;
            var option = options[i];
            var button = new Button { Content = option.Text, IsDefault = option.IsDefault, Margin = new Thickness(8, 4, 0, 0) };
            if (option.IsDefault)
            {
                button.Classes.Add("accent");
            }

            button.Click += (_, _) => Close(index);
            buttons.Children.Add(button);
        }

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children = { new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap }, buttons },
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close(null);
            }
        };
    }
}

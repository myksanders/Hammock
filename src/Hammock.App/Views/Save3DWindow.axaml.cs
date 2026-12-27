using Avalonia.Controls;
using Hammock.App.ViewModels;

namespace Hammock.App.Views;

/// <summary>The Save picture and Save turning card windows (<see cref="Save3DViewModel"/>).</summary>
internal sealed partial class Save3DWindow : Window
{
    public Save3DWindow()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
        Space.TurnedOver += (_, _) =>
        {
            Model?.Motion.TurnOver();
            Space.Wake();
        };
    }

    private Save3DViewModel? Model => DataContext as Save3DViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Model is { } model)
        {
            model.Painter = Space;
            model.PropertyChanged += (_, _) => Space.Wake();
        }
    }
}

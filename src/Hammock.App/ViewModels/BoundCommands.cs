using CommunityToolkit.Mvvm.Input;

namespace Hammock.App.ViewModels;

/// <summary>
/// Turns a command that takes an item into one that already knows it, for rows whose menus open in a popup, outside
/// the visual tree, where a binding can't climb up to the panel that owns the command.
/// </summary>
internal static class BoundCommands
{
    public static IRelayCommand Bind<T>(this IRelayCommand<T> command, T item) =>
        new RelayCommand(() => command.Execute(item), () => command.CanExecute(item));

    public static IAsyncRelayCommand Bind<T>(this IAsyncRelayCommand<T> command, T item) =>
        new AsyncRelayCommand(() => command.ExecuteAsync(item), () => command.CanExecute(item));
}

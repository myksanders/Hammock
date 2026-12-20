using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Hammock.Model;

namespace Hammock.App.ViewModels;

/// <summary>Small converters for the views.</summary>
internal static class FieldTypeText
{
    /// <summary>A field type in the person's language.</summary>
    public static readonly IValueConverter Converter = new FuncValueConverter<FieldType, string>(t => Wording.Of(t));

    public static readonly IValueConverter ItalicIfTrue = new FuncValueConverter<bool, FontStyle>(b => b ? FontStyle.Italic : FontStyle.Normal);
}

/// <summary>Converters for the designer's panels.</summary>
internal static class Converters
{
    /// <summary>A left margin of the given width, for indenting rows.</summary>
    public static readonly IValueConverter LeftMargin = new FuncValueConverter<double, Avalonia.Thickness>(w => new Avalonia.Thickness(w, 0, 0, 0));

    /// <summary>An opacity that shows something faintly when true, e.g. a layer hidden with its folder.</summary>
    public static readonly IValueConverter FaintIfTrue = new FuncValueConverter<bool, double>(b => b ? 0.45 : 1);

    /// <summary>An opacity that hides something when true, keeping its place.</summary>
    public static readonly IValueConverter HiddenIfTrue = new FuncValueConverter<bool, double>(b => b ? 0 : 1);

    /// <summary>The icon geometry with the given resource key, from <c>Theme/Icons.axaml</c>.</summary>
    public static readonly IValueConverter IconResource = new FuncValueConverter<string, Geometry?>(key =>
        key is not null && Avalonia.Application.Current?.TryFindResource(key, out var value) == true ? value as Geometry : null);
}

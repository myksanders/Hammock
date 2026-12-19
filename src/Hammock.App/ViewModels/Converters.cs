using Avalonia.Data.Converters;
using Avalonia.Media;
using Hammock.Model;

namespace Hammock.App.ViewModels;

/// <summary>Small converters for the views.</summary>
internal static class FieldTypeText
{
    /// <summary>A field type in the person's language.</summary>
    public static readonly IValueConverter Converter = new FuncValueConverter<FieldType, string>(t => Text.Of(t));

    public static readonly IValueConverter ItalicIfTrue = new FuncValueConverter<bool, FontStyle>(b => b ? FontStyle.Italic : FontStyle.Normal);
}

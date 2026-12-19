using System.Globalization;
using Avalonia.Data.Converters;

namespace Hammock.App.Controls;

/// <summary>
/// Shows a label in capitals, as panel titles and section labels are styled. The text itself stays in
/// normal case in the resources, so translations are written naturally; the casing follows the language.
/// </summary>
public static class Caps
{
    public static readonly IValueConverter Converter = new FuncValueConverter<string?, string?>(
        text => text?.ToUpper(CultureInfo.CurrentUICulture));
}

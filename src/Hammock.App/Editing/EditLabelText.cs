using System.Globalization;
using Hammock.App.Resources;

namespace Hammock.App.Editing;

/// <summary>Turns an edit's label key (see <c>Hammock.Services.Editing.EditLabels</c>) into text in the user's language.</summary>
internal static class EditLabelText
{
    public static string For(string key, CultureInfo? culture = null) =>
        Strings.ResourceManager.GetString($"Edit_{key}", culture ?? CultureInfo.CurrentUICulture) ?? key;
}

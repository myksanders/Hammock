using System.Globalization;
using Hammock.App.Editing;
using Hammock.Services.Editing;

namespace Hammock.App.Tests;

public sealed class EditLabelTextTests
{
    [Fact]
    public void Edit_labels_are_shown_as_text_in_the_users_language() =>
        Assert.Equal("Rename Field", EditLabelText.For(EditLabels.RenameField, CultureInfo.GetCultureInfo("en")));
}

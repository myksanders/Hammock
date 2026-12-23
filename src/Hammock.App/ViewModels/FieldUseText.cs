using Hammock.App.Resources;
using Hammock.Model.Templates;

namespace Hammock.App.ViewModels;

/// <summary>How a template's use of a field reads when deleting the field or a choice would take it out.</summary>
internal static class FieldUseText
{
    public static string Of(FieldUse use)
    {
        ArgumentNullException.ThrowIfNull(use);
        return use.Kind switch
        {
            FieldUseKind.Text => Wording.Format(Strings.FieldUses_Text, use.Layer, use.Owner),
            FieldUseKind.Binding => Wording.Format(Strings.FieldUses_Binding, use.Layer, use.Owner, Property(use.Property)),
            FieldUseKind.ShowCondition when use.Removed => Wording.Format(Strings.FieldUses_ShowCondition, use.Layer, use.Owner),
            FieldUseKind.ShowCondition => Wording.Format(Strings.FieldUses_ShowConditionNarrowed, use.Layer, use.Owner),
            FieldUseKind.VariantRule when use.Removed => Wording.Format(Strings.FieldUses_VariantRule, use.Rule, use.Owner),
            FieldUseKind.VariantRule => Wording.Format(Strings.FieldUses_VariantRuleNarrowed, use.Rule, use.Owner),
            FieldUseKind.Look => Wording.Format(Strings.FieldUses_Look, use.Layer, use.Owner),
            FieldUseKind.TemplateRule when use.Removed => Wording.Format(Strings.FieldUses_TemplateRule, use.Rule, use.Owner),
            _ => Wording.Format(Strings.FieldUses_TemplateRuleNarrowed, use.Rule, use.Owner),
        };
    }

    private static string Property(BoundProperty? property) => property switch
    {
        BoundProperty.Opacity => Strings.Data_Opacity,
        BoundProperty.Fill => Strings.Data_Fill,
        BoundProperty.StrokeColour => Strings.Data_Outline,
        BoundProperty.TextColour => Strings.Data_TextColour,
        _ => "",
    };
}

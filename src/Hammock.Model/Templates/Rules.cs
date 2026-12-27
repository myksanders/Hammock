namespace Hammock.Model.Templates;

/// <summary>A change a variant rule makes to one layer of the template, for the cards it matches.</summary>
public abstract record LayerChange(LayerId Layer);

/// <summary>Shows or hides the layer.</summary>
public sealed record ShowLayer(LayerId Layer, bool Visible) : LayerChange(Layer);

/// <summary>Gives a shape another fill; null leaves it unfilled.</summary>
public sealed record SetFill(LayerId Layer, Paint? Fill) : LayerChange(Layer);

/// <summary>Gives a shape's outline another colour or gradient.</summary>
public sealed record SetStrokePaint(LayerId Layer, Paint Paint) : LayerChange(Layer);

/// <summary>Gives a text frame another text colour.</summary>
public sealed record SetTextColour(LayerId Layer, Colour Colour) : LayerChange(Layer);

/// <summary>Gives the layer other finishes than its own: foil on rare cards, say.</summary>
public sealed record SetFinish(LayerId Layer, LayerFinish Finish) : LayerChange(Layer);

/// <summary>Gives the layer another opacity, from 0 to 1.</summary>
public sealed record SetOpacity(LayerId Layer, double Opacity) : LayerChange(Layer);

/// <summary>
/// Within a template: for cards matching <see cref="When"/>, make <see cref="Changes"/>, e.g. Type is Attack →
/// fill the frame red; Target is empty → hide the target icon. Rules apply in order, so a later rule wins where
/// two change the same thing.
/// </summary>
public sealed record VariantRule(Condition When, ValueList<LayerChange> Changes);

/// <summary>Within a set: cards matching <see cref="When"/> use <see cref="Template"/>. The first matching rule wins.</summary>
public sealed record TemplateRule(Condition When, TemplateId Template);

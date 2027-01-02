using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;

namespace Hammock.Services.Editing;

/// <summary>
/// Everything the template designer does to a project, each as one undoable edit with its label
/// (<see cref="EditLabels"/>). Drags are gestures (<see cref="BeginChange"/>): live while dragging, one undo
/// step when released.
/// </summary>
public sealed class TemplateCommands(Document document)
{
    public Document Document { get; } = document ?? throw new ArgumentNullException(nameof(document));

    private Project Current => Document.Current;

    public Template Get(TemplateId id) =>
        Current.FindTemplate(id) ?? SymbolDrawings.View(Current, id) ?? throw new KeyNotFoundException($"Template {id} doesn't exist.");

    /// <summary>
    /// Puts <paramref name="template"/> back where it came from: the project's template with its ID, or, for the view of
    /// a drawn symbol (<see cref="SymbolDrawings"/>), that symbol's drawing.
    /// </summary>
    internal static void Put(Transaction t, Template template)
    {
        if (t.Project.FindTemplate(template.Id) is null && t.Project.FindSymbol(SymbolDrawings.SymbolOf(template.Id)) is not null)
        {
            t.UpdateSymbol(SymbolDrawings.Write(t.Project, template));
        }
        else
        {
            t.UpdateTemplate(template);
        }
    }

    /// <summary>Changes the foil and height all of the project's cards are finished with, or how round and thick they are cut.</summary>
    public void SetFinishes(ProjectFinishes finishes)
    {
        ArgumentNullException.ThrowIfNull(finishes);
        if (finishes != Current.Finishes)
        {
            var foil = Current.Finishes with { Corners = finishes.Corners, Thickness = finishes.Thickness } != finishes;
            Document.Edit(foil ? EditLabels.ProjectFinishes : EditLabels.CardShape, t => t.SetFinishes(finishes));
        }
    }

    /// <summary>A free template name: <paramref name="wanted"/>, or with a number after it.</summary>
    public string FreeName(string wanted) => FreeName(Current, wanted);

    internal static string FreeName(Project project, string wanted)
    {
        var taken = project.Templates.Values.Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!taken.Contains(wanted))
        {
            return wanted;
        }

        for (var n = 2; ; n++)
        {
            var name = $"{wanted} {n}";
            if (!taken.Contains(name))
            {
                return name;
            }
        }
    }

    /// <summary>
    /// Makes a template the size of the set's cards. A set without a template starts using it.
    /// </summary>
    public TemplateId NewTemplate(SetId set, string name)
    {
        var cards = Current.FindSet(set) ?? throw new KeyNotFoundException($"Set {set} doesn't exist.");
        var template = Template.Create(FreeName(name.Trim()), cards.CardSize);
        Document.Edit(EditLabels.NewTemplate, t =>
        {
            t.AddTemplate(template);
            if (cards.Template is null)
            {
                t.UpdateSet(cards with { Template = template.Id });
            }
        });
        return template.Id;
    }

    /// <summary>
    /// Copies a template under a free name like <paramref name="name"/>, with everything on it; the copy shares its back, and
    /// text rules kept to the original apply to it too. A set given as <paramref name="useIn"/> starts using the copy if it
    /// has no template.
    /// </summary>
    public TemplateId DuplicateTemplate(TemplateId id, string name, SetId? useIn = null)
    {
        var copy = TemplateId.New();
        var free = FreeName(name.Trim());
        Document.Edit(EditLabels.DuplicateTemplate, t =>
        {
            AddCopy(t, id, copy, free);
            if (useIn is { } set && t.Project.FindSet(set) is { Template: null } cards)
            {
                t.UpdateSet(cards with { Template = copy });
            }
        });
        return copy;
    }

    internal static void AddCopy(Transaction t, TemplateId of, TemplateId id, string name)
    {
        t.AddTemplate(LayerPanelEdits.CopyOf(t.GetTemplate(of), id, name));
        foreach (var rule in t.Project.TextRules.Where(r => r.Templates?.Contains(of) == true).ToList())
        {
            t.UpdateTextRule(rule with { Templates = rule.Templates!.Value.Add(id) });
        }
    }

    /// <summary>
    /// Chooses which template each card of a set is drawn with, first making the templates in <paramref name="copies"/>, as one
    /// undo step. Their names must be free.
    /// </summary>
    public void ChooseTemplates(SetId set, TemplateUse use, IReadOnlyList<TemplateCopy> copies)
    {
        ArgumentNullException.ThrowIfNull(use);
        ArgumentNullException.ThrowIfNull(copies);
        Document.Edit(EditLabels.UseTemplate, t =>
        {
            var cards = t.Project.FindSet(set) ?? throw new KeyNotFoundException($"Set {set} doesn't exist.");
            foreach (var copy in copies)
            {
                if (copy.Of is { } of)
                {
                    AddCopy(t, of, copy.Id, copy.Name);
                }
                else
                {
                    t.AddTemplate(Template.Create(copy.Name, cards.CardSize) with { Id = copy.Id });
                }
            }

            t.UpdateSet(use.Apply(cards));
        });
    }

    /// <summary>
    /// Turns a template on its side, or upright again: its width and height change places. Layers stay where they are. A front
    /// and its back turn one at a time, so a sideways card can have the game's usual upright back.
    /// </summary>
    public void Turn(TemplateId id) =>
        Document.Edit(EditLabels.TurnTemplate, t => t.UpdateTemplate(id, x => x with { Size = new PhysicalSize(x.Size.Height, x.Size.Width) }));

    public void RenameTemplate(TemplateId id, string name) =>
        Document.Edit(EditLabels.RenameTemplate, t => t.UpdateTemplate(id, x => x with { Name = name.Trim() }));

    /// <summary>Deletes a template. Sets that used it stop using it, and their rules that chose it go.</summary>
    public void DeleteTemplate(TemplateId id) => Document.Edit(EditLabels.DeleteTemplate, t =>
    {
        // A back only its front used goes with it: on its own it would turn up among the fronts.
        if (t.Project.FindTemplate(id)?.Back is { } back && !t.Project.Templates.Values.Any(x => x.Id != id && x.Back == back))
        {
            t.RemoveTemplate(back);
        }

        foreach (var set in t.Project.Sets.Where(s => s.Templates.Contains(id)).ToList())
        {
            t.UpdateSet(set with
            {
                Template = set.Template == id ? null : set.Template,
                TemplateRules = [.. set.TemplateRules.Where(r => r.Template != id)],
            });
        }

        t.RemoveTemplate(id);
    });

    /// <summary>
    /// Gives <paramref name="front"/> a new, empty back of its size, named <paramref name="name"/> (made free), in one
    /// undoable edit (decision X). A back it had stays for the fronts sharing it, or goes when it was its alone.
    /// </summary>
    public TemplateId NewBack(TemplateId front, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var of = Current.FindTemplate(front) ?? throw new KeyNotFoundException($"Template {front} doesn't exist.");
        var back = Template.Create(FreeName(name.Trim()), of.Size) with { Bleed = of.Bleed, SafeMargin = of.SafeMargin };
        Document.Edit(EditLabels.NewBack, t =>
        {
            var old = of.Back;
            t.AddTemplate(back);
            t.UpdateTemplate(of with { Back = back.Id });
            RemoveIfUnused(t, old);
        });
        return back.Id;
    }

    /// <summary>
    /// Makes <paramref name="back"/>, another front's back, <paramref name="front"/>'s too, or takes its back away when
    /// it is null. A back no front uses any more is deleted with the change, in the same undoable edit.
    /// </summary>
    public void UseBack(TemplateId front, TemplateId? back) => Document.Edit(EditLabels.UseBack, t =>
    {
        var of = t.GetTemplate(front);
        if (of.Back == back)
        {
            return;
        }

        t.UpdateTemplate(of with { Back = back });
        RemoveIfUnused(t, of.Back);
    });

    /// <summary>The backs the project's fronts use, in name order, for another front to share.</summary>
    public IReadOnlyList<Template> Backs() =>
        [.. Current.Templates.Values.Where(t => Current.IsBack(t.Id)).OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)];

    private static void RemoveIfUnused(Transaction t, TemplateId? back)
    {
        if (back is { } id && !t.Project.IsBack(id))
        {
            t.RemoveTemplate(id);
        }
    }

    /// <summary>Makes <paramref name="template"/> the set's template (null: none) for every card no rule gives another.</summary>
    public void UseTemplate(SetId set, TemplateId? template) =>
        Document.Edit(EditLabels.UseTemplate, t => t.UpdateSet(t.Project.FindSet(set)! with { Template = template }));

    public void AddLayer(TemplateId id, Layer layer, LayerId? parent = null, int? index = null) =>
        Change(EditLabels.AddLayer, id, x => x.AddLayer(layer, parent, index));

    public void DeleteLayers(TemplateId id, IReadOnlyCollection<LayerId> layers) =>
        Change(EditLabels.DeleteLayers, id, x => layers.Where(l => x.FindLayer(l) is not null).Aggregate(x, (t, l) => t.FindLayer(l) is null ? t : t.RemoveLayer(l)));

    public void RenameLayer(TemplateId id, LayerId layer, string name) =>
        Change(EditLabels.RenameLayer, id, x => x.UpdateLayer(layer, l => l with { Name = name.Trim() }));

    public void SetVisible(TemplateId id, LayerId layer, bool visible) =>
        Change(visible ? EditLabels.ShowLayer : EditLabels.HideLayer, id, x => x.UpdateLayer(layer, l => l with { Visible = visible }));

    public void SetLocked(TemplateId id, LayerId layer, bool locked) =>
        Change(locked ? EditLabels.LockLayer : EditLabels.UnlockLayer, id, x => x.UpdateLayer(layer, l => l with { Locked = locked }));

    /// <summary>Changes one layer as the properties panel does, e.g. its position or opacity.</summary>
    public void UpdateLayer(TemplateId id, LayerId layer, Func<Layer, Layer> change) =>
        Change(EditLabels.EditLayer, id, x => x.UpdateLayer(layer, change));

    /// <summary>Binds a layer's property to a field, or unbinds it when <paramref name="field"/> is null.</summary>
    public void Bind(TemplateId id, LayerId layer, BoundProperty property, FieldId? field) =>
        Change(field is null ? EditLabels.UnbindProperty : EditLabels.BindProperty, id, x => x.Bind(layer, property, field));

    /// <summary>Shows a layer only on cards that meet <paramref name="when"/>, or on every card when it is null.</summary>
    public void ShowWhen(TemplateId id, LayerId layer, Condition? when) =>
        Change(when is null ? EditLabels.ShowAlways : EditLabels.ShowWhen, id, x => x.ShowWhen(layer, when));

    /// <summary>Replaces the template's variant rules, as the rules editor does for each change: one undo step each.</summary>
    public void SetRules(string label, TemplateId id, ValueList<VariantRule> rules) =>
        Change(label, id, x => x with { Rules = rules });

    /// <summary>Applies a designer action (align, distribute, arrange…) as one edit.</summary>
    public void Apply(string label, TemplateId id, Func<Template, Template> change) => Change(label, id, change);

    public LayerId Group(TemplateId id, IReadOnlyCollection<LayerId> layers, string name)
    {
        var group = default(LayerId);
        Change(EditLabels.Group, id, x =>
        {
            var (result, g) = TemplateEdits.Group(x, layers, name);
            group = g;
            return result;
        });
        return group;
    }

    /// <summary>Moves layers to where they were dropped in the layers panel.</summary>
    public void MoveInPanel(TemplateId id, IReadOnlyCollection<LayerId> layers, LayerId target, DropPlace place) =>
        Change(EditLabels.MoveInPanel, id, x => LayerPanelEdits.Move(x, layers, target, place));

    /// <summary>Copies layers, each just above its original; returns the copies.</summary>
    public IReadOnlyList<LayerId> Duplicate(TemplateId id, IReadOnlyCollection<LayerId> layers, Func<string, string> copyName)
    {
        IReadOnlyList<LayerId> copies = [];
        Change(EditLabels.Duplicate, id, x =>
        {
            (var result, copies) = LayerPanelEdits.Duplicate(x, layers, copyName);
            return result;
        });
        return copies;
    }

    /// <summary>Copies layers and reflects the copies to the other side of the card, as one edit; returns the copies.</summary>
    public IReadOnlyList<LayerId> ReflectCopy(TemplateId id, IReadOnlyCollection<LayerId> layers, ReflectAcross across, Func<string, string> copyName)
    {
        IReadOnlyList<LayerId> copies = [];
        Change(EditLabels.ReflectCopy, id, x =>
        {
            (var result, copies) = Reflection.Copy(x, layers, across, copyName);
            return result;
        });
        return copies;
    }

    /// <summary>
    /// Pastes copied layers on top, where they were on the card; returns the copies. What no longer fits the project's fields
    /// (one deleted since the copy) is left out.
    /// </summary>
    public IReadOnlyList<LayerId> Paste(TemplateId id, CopiedLayers copied, LayerId? parent, Func<string, string> copyName)
    {
        IReadOnlyList<LayerId> pasted = [];
        Change(EditLabels.PasteLayers, id, x =>
        {
            (var result, pasted) = LayerClipboard.Paste(x, copied, parent, copyName);
            return FieldUses.Repair(result, Current.Schema);
        });
        return pasted;
    }

    /// <summary>Takes layers away once they are copied.</summary>
    public void Cut(TemplateId id, IReadOnlyCollection<LayerId> layers) =>
        Change(EditLabels.CutLayers, id, x => layers.Where(l => x.FindLayer(l) is not null).Aggregate(x, (t, l) => t.FindLayer(l) is null ? t : t.RemoveLayer(l)));

    /// <summary>Puts layers into a new folder, or adds an empty one when none are given; returns the folder.</summary>
    public LayerId NewFolder(TemplateId id, IReadOnlyCollection<LayerId> layers, string name)
    {
        var folder = default(LayerId);
        Change(EditLabels.NewFolder, id, x =>
        {
            (var result, folder) = LayerPanelEdits.NewFolder(x, layers, name);
            return result;
        });
        return folder;
    }

    public void Ungroup(TemplateId id, LayerId group) => Change(EditLabels.Ungroup, id, x => TemplateEdits.Ungroup(x, group));

    /// <summary>
    /// Starts a drag on a template. Each <see cref="TemplateChange.Show"/> replaces the template with what the
    /// drag makes of it as it was at the start; <see cref="TemplateChange.Finish"/> keeps the result as one
    /// undo step, and disposing without finishing puts it back.
    /// </summary>
    public TemplateChange BeginChange(string label, TemplateId id) => new(Document.BeginGesture(label), Get(id));

    private void Change(string label, TemplateId id, Func<Template, Template> change) =>
        Document.Edit(label, t =>
        {
            if (t.Project.FindTemplate(id) is not null)
            {
                t.UpdateTemplate(id, change);
                return;
            }

            var view = SymbolDrawings.View(t.Project, id) ?? throw new KeyNotFoundException($"Template {id} doesn't exist.");
            var changed = change(view);
            if (changed.Id != id)
            {
                throw new InvalidOperationException("A template's ID can't change.");
            }

            Put(t, changed);
        });
}

/// <summary>A drag in progress on one template; see <see cref="TemplateCommands.BeginChange"/>.</summary>
public sealed class TemplateChange : IDisposable
{
    private readonly Document.Gesture _gesture;

    internal TemplateChange(Document.Gesture gesture, Template start)
    {
        _gesture = gesture;
        Start = start;
    }

    /// <summary>The template when the drag began.</summary>
    public Template Start { get; }

    /// <summary>Shows the drag's current effect. A result that breaks the rules is ignored.</summary>
    public void Show(Func<Template, Template> fromStart)
    {
        ArgumentNullException.ThrowIfNull(fromStart);
        var next = fromStart(Start);
        try
        {
            _gesture.Update(t => TemplateCommands.Put(t, next));
        }
        catch (InvalidEditException)
        {
            // Keep the last good state; a drag can pass through shapes the rules refuse (a zero size).
        }
    }

    public void Finish() => _gesture.Commit();

    public void Dispose() => _gesture.Dispose();
}

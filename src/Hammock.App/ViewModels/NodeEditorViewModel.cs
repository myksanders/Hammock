using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Rendering;
using Hammock.Services.Design;
using Hammock.Services.Editing;
using Hammock.Services.Looks;
using Effect = Hammock.Evaluation.Looks.Effect;

namespace Hammock.App.ViewModels;

/// <summary>One step of the node panel's bar: the layer, then each group opened inside it.</summary>
internal sealed record NodeCrumb(string Name, int Depth, bool IsLast)
{
    public bool HasSeparator => Depth > 0;
}

/// <summary>
/// A kind of node offered by Add node, with its family for grouping and searching; or one of the person's own recipes
/// (<see cref="Recipe"/> set), added as a group.
/// </summary>
internal sealed record NodeChoice(string Kind, string Title, string Family, string Help)
{
    /// <summary>The port of the new node that takes the wire it is added on; null when it is added on its own.</summary>
    public string? Port { get; init; }

    /// <summary>One of the nodes most often wanted there: listed first.</summary>
    public bool IsSuggested { get; init; }

    /// <summary>The colour of what it is for, as its header will have.</summary>
    public string ColourKey => NodeText.FamilyColour(Kind);

    /// <summary>One of the person's own recipes, which they can remove.</summary>
    public SavedRecipe? Recipe { get; init; }

    /// <summary>A recipe that comes with Hammock, named in the user's language.</summary>
    public LookRecipe? BuiltIn { get; init; }

    public bool IsRecipe => Recipe is not null;
}

/// <summary>The wire a node is being added on: from a port of a node already there, or into one.</summary>
internal sealed record WireStart(NodeId Node, string Port, bool FromOutput, PortType Type);

/// <summary>A port as a node's help lists it.</summary>
internal sealed record NodeHelpPort(string Name, string Type, string ColourKey);

/// <summary>What a node's "?" shows: what it does, and what it takes and gives.</summary>
internal sealed record NodeHelp(string Title, string Family, string ColourKey, string Text, IReadOnlyList<NodeHelpPort> Inputs, IReadOnlyList<NodeHelpPort> Outputs)
{
    public bool HasInputs => Inputs.Count > 0;

    public bool HasOutputs => Outputs.Count > 0;
}

/// <summary>
/// The node panel under the canvas (Phase 5 step 2, ADR 0044): the look of the one selected layer, the group open in it,
/// the nodes selected, and the edits the panel makes. Positions are panel units; the control draws and turns pointer
/// gestures into these calls.
/// </summary>
internal sealed partial class NodeEditorViewModel : ObservableObject
{
    private readonly DesignViewModel _design;
    private readonly List<NodeId> _path = [];
    private readonly HashSet<NodeId> _selected = [];
    private TemplateChange? _move;
    private LayerId? _layer;
    private TemplateId? _template;

    public NodeEditorViewModel(DesignViewModel design)
    {
        _design = design;
        var ui = SynchronizationContext.Current ?? throw new InvalidOperationException("The node panel belongs to the UI thread.");
        _previews = new Drawing.WirePreviews(ui);
        _thumbnails = new Drawing.Thumbnails(design.Owner.Pictures);
        _previews.Ready += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        _onRefined = (_, _) => ui.Post(_ => RefreshTimes(), null);
        design.Owner.Live.Refined += _onRefined;
        _kinds = [.. NodeCatalogue.All
            .Select(k => new NodeChoice(k.Kind, NodeText.Kind(k.Kind), NodeText.Family(k.Kind), NodeText.Help(k.Kind))),
            .. BuiltInRecipes.All.Select(BuiltInChoice)];
    }

    private readonly IReadOnlyList<NodeChoice> _kinds;
    private readonly Drawing.WirePreviews _previews;
    private readonly Drawing.Thumbnails _thumbnails;
    private readonly EventHandler _onRefined;

    /// <summary>Stops the panel's background work, as the project closes; done once nothing of it uses the project's pictures.</summary>
    public Task StopAsync()
    {
        Project.Live.Refined -= _onRefined;
        return _previews.StopAsync();
    }

    /// <summary>Whether wire pictures are being drawn, for tests.</summary>
    internal bool IsDrawingPreviews => _previews.IsDrawing;

    private static NodeChoice BuiltInChoice(BuiltInRecipe recipe)
    {
        var name = NodeText.Recipe(recipe.Key);
        return new NodeChoice(LookGraph.GroupKind, name, Strings.NodeFamily_Effects, NodeText.RecipeHelp(recipe.Key)) { BuiltIn = recipe.Recipe with { Name = name } };
    }

    /// <summary>Raised when what the panel draws changed: the graph, the selection, the previews.</summary>
    public event EventHandler? Changed;

    private ProjectViewModel Project => _design.Owner;

    private LookCommands Looks => new(Project.Session.Templates);

    /// <summary>The graph shown: the layer's look, or the group open in it; null with no look.</summary>
    public LookGraph? Graph { get; private set; }

    /// <summary>The shown graph's nodes as drawn.</summary>
    public IReadOnlyList<NodeBox> Boxes { get; private set; } = [];

    /// <summary>What each wire carries for the preview card, as text; picture wires get pictures in step 3.</summary>
    public IReadOnlyDictionary<LookLink, string> WireText { get; private set; } = new Dictionary<LookLink, string>();

    /// <summary>The colour each colour wire carries for the preview card.</summary>
    public IReadOnlyDictionary<LookLink, Colour> WireColours { get; private set; } = new Dictionary<LookLink, Colour>();

    /// <summary>The layer drawn through what flows along each picture wire, for the preview card.</summary>
    public IReadOnlyDictionary<LookLink, Bitmap> WirePictures => _previews.Pictures;

    /// <summary>Whether pictures show on the wires between nodes; kept as a preference. Off, they aren't drawn either.</summary>
    public bool ShowsWirePictures
    {
        get => Project.Preferences.Current.ShowWirePictures;
        set
        {
            if (value != ShowsWirePictures)
            {
                Project.Preferences.Set(Project.Preferences.Current with { ShowWirePictures = value });
                OnPropertyChanged();
                Refresh();
            }
        }
    }

    /// <summary>How long each node of the shown graph took the last time the canvas drew the look in full; those not drawn are missing.</summary>
    public IReadOnlyDictionary<NodeId, TimeSpan> NodeTimes { get; private set; } = new Dictionary<NodeId, TimeSpan>();

    /// <summary>How long the whole look took, or nothing until it has been drawn.</summary>
    public TimeSpan? LookTime { get; private set; }

    /// <summary>The look's drawing time for the panel's bar, e.g. "18 ms"; empty until it has been drawn.</summary>
    [ObservableProperty]
    private string? _lookTimeText;

    /// <summary>The values the layer node's properties have on the preview card, by output, as text.</summary>
    public IReadOnlyDictionary<string, string> LayerText { get; private set; } = new Dictionary<string, string>();

    /// <summary>The colours among them.</summary>
    public IReadOnlyDictionary<string, Colour> LayerColours { get; private set; } = new Dictionary<string, Colour>();

    /// <summary>The shown graph's nodes that passed their input through for the preview card, and why.</summary>
    public IReadOnlyDictionary<NodeId, string> Problems { get; private set; } = new Dictionary<NodeId, string>();

    public IReadOnlySet<NodeId> Selected => _selected;

    /// <summary>Changes when the panel shows another graph (another layer, or a group opened or left): the control frames it.</summary>
    public string ViewKey => $"{_template}/{_layer}/{string.Join('/', _path)}";

    /// <summary>What Add node offers: every kind in the catalogue, then the person's recipes.</summary>
    public IReadOnlyList<NodeChoice> Choices =>
        [.. _kinds, .. Project.Recipes.List().Select(r => new NodeChoice(LookGraph.GroupKind, r.Recipe.Name, Strings.NodeFamily_Recipes, r.Recipe.Note ?? Strings.NodeHelp_group) { Recipe = r })];

    /// <summary>Add node's list: the kinds whose name or family holds <see cref="Search"/>, by family.</summary>
    public ObservableCollection<NodeChoice> ShownChoices { get; } = [];

    [ObservableProperty]
    private string _search = "";

    [ObservableProperty]
    private NodeChoice? _chosen;

    partial void OnSearchChanged(string value) => FilterChoices();

    /// <summary>What the node being added is wired to; null when it is added on its own.</summary>
    public WireStart? AddingOn { get; private set; }

    // Between a node and one put after it: room for the wire and the picture on it.
    private const double Gap = 80;

    // Whether only what fits the wire is offered (it was dropped on empty space), or that comes first (one node is selected).
    private bool _onlyFitting;

    /// <summary>Under Add node's title: what the suggested nodes will be wired to.</summary>
    [ObservableProperty]
    private string? _addingHint;

    /// <summary>
    /// Clears the search for a new Add node. With one node selected, what usually follows it comes first and is wired
    /// after it; every kind is listed.
    /// </summary>
    public void StartAdding()
    {
        AddingOn = null;
        if (Graph is { } graph && _selected.Count == 1 && graph.Find(_selected.First()) is { } node
            && NodeLayout.Ports(graph, node).Outputs is [var first, ..] && first.Type is { } type)
        {
            AddingOn = new WireStart(node.Id, first.Name, true, type);
        }

        Start(onlyFitting: false);
    }

    /// <summary>Starts Add node for a wire let go over empty space: only what fits it is listed, best first.</summary>
    public void StartAdding(WireStart wire)
    {
        AddingOn = wire;
        Start(onlyFitting: true);
    }

    private void Start(bool onlyFitting)
    {
        _onlyFitting = onlyFitting;
        AddingHint = AddingOn is { } on && Graph?.Find(on.Node) is { } node
            ? Wording.Format(!on.FromOutput ? Strings.Nodes_AddingBefore : onlyFitting ? Strings.Nodes_AddingAfter : Strings.Nodes_SuggestedAfter,
                NodeText.Title(node), NodeText.Type(on.Type))
            : null;
        Search = "";
        FilterChoices();
    }

    // Every choice in the order Add node lists them: suggestions, then the rest by family.
    private IEnumerable<NodeChoice> Ordered()
    {
        var all = Choices;
        var byFamily = all.OrderBy(c => c.Family, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.Title, StringComparer.CurrentCultureIgnoreCase);
        if (AddingOn is not { } on || Graph is not { } graph)
        {
            return byFamily;
        }

        var kind = graph.Find(on.Node)?.Kind;
        var fitting = new List<NodeChoice>();
        foreach (var s in on.FromOutput ? NodeSuggestions.Following(on.Type, kind) : NodeSuggestions.Giving(on.Type))
        {
            if (all.FirstOrDefault(c => c.Kind == s.Kind && c.Recipe is null && c.BuiltIn is null) is { } choice)
            {
                fitting.Add(choice with { Port = s.Port, IsSuggested = s.IsLikely });
            }
        }

        // Whole effects fit wherever a picture flows, and are what someone starting from the layer, or adding to an effect, most often wants.
        var effects = all.Where(c => (c.Recipe?.Recipe ?? c.BuiltIn) is not null)
            .Select(c => c with
            {
                Port = NodeSuggestions.PortOf((c.Recipe?.Recipe ?? c.BuiltIn)!, on.Type, giving: !on.FromOutput),
                IsSuggested = kind is NodeCatalogue.LayerIn or LookGraph.GroupKind && on is { FromOutput: true, Type: PortType.Picture } && c.BuiltIn is not null,
            })
            .Where(c => c.Port is not null)
            .ToList();
        var ranked = fitting.Where(c => c.IsSuggested).Concat(effects.Where(c => c.IsSuggested)).ToList();
        return _onlyFitting
            ? [.. ranked, .. effects.Where(c => !c.IsSuggested), .. fitting.Where(c => !c.IsSuggested)]
            : [.. ranked, .. byFamily.Where(c => !ranked.Any(r => r.Kind == c.Kind && r.Title == c.Title))];
    }

    private void FilterChoices()
    {
        var words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        ShownChoices.Clear();
        foreach (var choice in Ordered()
            .Where(c => words.All(w => c.Title.Contains(w, StringComparison.CurrentCultureIgnoreCase) || c.Family.Contains(w, StringComparison.CurrentCultureIgnoreCase))))
        {
            ShownChoices.Add(choice);
        }

        Chosen = ShownChoices.FirstOrDefault();
        NothingMatches = ShownChoices.Count == 0;
    }

    /// <summary>Whether Add node's search leaves no kinds to list.</summary>
    [ObservableProperty]
    private bool _nothingMatches;

    public ObservableCollection<NodeCrumb> Crumbs { get; } = [];

    /// <summary>The selected node's settings, for the panel's side.</summary>
    public ObservableCollection<NodeSettingRow> Settings { get; } = [];

    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private bool _canAddLook;

    [ObservableProperty]
    private bool _hasGraph;

    [ObservableProperty]
    private bool _isInGroup;

    [ObservableProperty]
    private string? _selectedTitle;

    [ObservableProperty]
    private string? _selectedLabel;

    [ObservableProperty]
    private bool _selectedMuted;

    [ObservableProperty]
    private bool _hasSelectedNode;

    [ObservableProperty]
    private string? _selectedProblem;

    /// <summary>Under the selected node's settings: where a layer node's properties are changed.</summary>
    [ObservableProperty]
    private bool _isLayerNode;

    /// <summary>Brings the panel up to date with the project, the canvas's selection and the preview card.</summary>
    public void Refresh()
    {
        var session = _design.Session;
        var template = _design.ShownTemplate;
        var layers = session?.Selection ?? [];
        LayerId? layer = layers.Count == 1 ? layers[0] : null;
        if (layer != _layer || session?.TemplateId != _template)
        {
            _layer = layer;
            _template = session?.TemplateId;
            _path.Clear();
            _selected.Clear();
            NodeTimes = new Dictionary<NodeId, TimeSpan>();
            OnPropertyChanged(nameof(ViewKey));
        }

        var look = layer is { } id ? template?.LookOf(id) : null;

        // A group that went (deleted, or its making undone) closes, back to the graph that still holds the path.
        while (look is not null && !Opens(look, _path))
        {
            _path.RemoveAt(_path.Count - 1);
            OnPropertyChanged(nameof(ViewKey));
        }

        Graph = look?.At(_path);
        _selected.RemoveWhere(n => Graph?.Find(n) is null);
        RefreshLayer(template, layer);
        Boxes = Graph is { } g ? NodeLayout.Lay(g, _shownLayer) : [];
        HasGraph = Graph is not null;
        IsInGroup = _path.Count > 0;
        var name = layer is { } l2 ? template?.FindLayer(l2)?.Name : null;
        CanAddLook = name is not null && look is null && _design.CanUseCardTools;
        Message = layers.Count switch
        {
            _ when template is null => null,
            0 => Strings.Nodes_SelectALayer,
            > 1 => Strings.Nodes_OneLayerOnly,
            _ when !_design.CanUseCardTools => Strings.Nodes_NotInSymbols,
            _ when look is null => Wording.Format(Strings.Nodes_NoLook, name),
            _ => null,
        };

        RefreshCrumbs(name, look);
        RefreshPreviews(look, template, layer);
        RefreshSettings();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Refreshes only when the canvas's selection now names another layer: the canvas reports every pointer move of a
    /// drag, and the graph doesn't change with them.
    /// </summary>
    public void RefreshIfLayerChanged()
    {
        var layers = _design.Session?.Selection ?? [];
        LayerId? layer = layers.Count == 1 ? layers[0] : null;
        if (layer != _layer || _design.Session?.TemplateId != _template || (layers.Count > 1) != (Message == Strings.Nodes_OneLayerOnly))
        {
            Refresh();
        }
    }

    // --- Selection ---

    /// <summary>Selects nodes: in place of the selection, or added to it (Shift), or toggled (Ctrl).</summary>
    public void Select(IEnumerable<NodeId> nodes, bool extend = false, bool toggle = false)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        if (!extend && !toggle)
        {
            _selected.Clear();
        }

        foreach (var node in nodes)
        {
            if (toggle && !_selected.Add(node))
            {
                _selected.Remove(node);
            }
            else
            {
                _selected.Add(node);
            }
        }

        RefreshSettings();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SelectAll() => Select(Graph?.Nodes.Select(n => n.Id) ?? []);

    /// <summary>The topmost node under a panel point; null for none.</summary>
    public NodeBox? NodeAt(Point at) => Boxes.LastOrDefault(b => b.Bounds.Contains(at));

    // --- Edits ---

    [RelayCommand]
    private void AddLook()
    {
        if (_template is { } t && _layer is { } l && CanAddLook)
        {
            Project.Try(() => Looks.AddLook(t, l));
        }
    }

    [RelayCommand]
    private void RemoveLook()
    {
        if (_template is { } t && _layer is { } l && Graph is not null)
        {
            Project.Try(() => Looks.RemoveLook(t, l));
        }
    }

    /// <summary>
    /// Adds a node of <paramref name="kind"/> with its top-left at <paramref name="at"/>, on <paramref name="wire"/> if
    /// there is one, and selects it.
    /// </summary>
    public void AddNode(string kind, Point at, NewNodeWire? wire = null)
    {
        if (_template is not { } t || _layer is not { } l || Graph is null)
        {
            return;
        }

        NodeId added = default;
        if (Project.Try(() => added = Looks.AddNode(t, l, _path, kind, Panel(at), wire)))
        {
            Select([added]);
        }
    }

    /// <summary>Adds what Add node offers: a node of a kind, or one of the person's recipes as a group.</summary>
    public void Add(NodeChoice choice, Point at)
    {
        ArgumentNullException.ThrowIfNull(choice);

        // A choice only offered as fitting its wire goes on it; one from the whole list goes on it if it was suggested.
        // A suggestion after the selected node also takes over that node's own wire, so it works at once.
        var wire = AddingOn is { } on && choice.Port is { } port ? new NewNodeWire(on.Node, on.Port, on.FromOutput, port) { Inserts = !_onlyFitting, Room = (decimal)(NodeLayout.Width + Gap) } : null;
        if (wire is { Inserts: true } && Graph is { } graph && Boxes.FirstOrDefault(b => b.Node.Id == wire.Other) is { } before)
        {
            // Beside the node it follows. Unless it goes into a wire, where the rest makes room, below what is there already.
            at = new Point(before.Bounds.Right + Gap, before.Bounds.Y);
            var inserted = graph.Links.Count(l => l.From == wire.Other && l.Output == wire.OtherPort) == 1;
            while (!inserted && Boxes.FirstOrDefault(b => b.Bounds.Intersects(new Rect(at, new Size(NodeLayout.Width, NodeLayout.HeaderHeight * 4)))) is { } taken)
            {
                at = at.WithY(taken.Bounds.Bottom + (Gap / 3));
            }
        }

        if (choice.Recipe is { } saved)
        {
            AddRecipe(saved.Recipe, at, wire);
        }
        else if (choice.BuiltIn is { } recipe)
        {
            AddRecipe(recipe, at, wire);
        }
        else
        {
            AddNode(choice.Kind, at, wire);
        }
    }

    /// <summary>Adds <paramref name="recipe"/> as a group at <paramref name="at"/>, fitted to this project, and selects it.</summary>
    public void AddRecipe(LookRecipe recipe, Point at, NewNodeWire? wire = null)
    {
        if (_template is not { } t || _layer is not { } l || Graph is null)
        {
            return;
        }

        NodeId added = default;
        if (Project.Try(() => added = Looks.AddRecipe(t, l, _path, recipe, Panel(at), wire)))
        {
            Select([added]);
        }
    }

    // --- Recipes (ADR 0045) ---

    /// <summary>Keeps the selected nodes (or the selected group) in the person's recipes, under a name they give.</summary>
    [RelayCommand]
    private async Task SaveRecipeAsync()
    {
        if (await RecipeOfSelectionAsync(Strings.Recipes_SaveTitle) is not { } recipe)
        {
            return;
        }

        var library = Project.Recipes;
        if (library.Find(recipe.Name) is not null)
        {
            var choice = await Dialogs.ChooseAsync(Strings.Recipes_SaveTitle, Wording.Format(Strings.Recipes_ReplaceQuestion, recipe.Name),
                [new DialogOption(Strings.Recipes_Replace, IsDestructive: true), new DialogOption(Strings.Button_Cancel, IsDefault: true)]);
            if (choice != 0)
            {
                return;
            }
        }

        if (Guard(() => library.Save(recipe)))
        {
            Project.ShowError(Wording.Format(Strings.Recipes_Saved, recipe.Name));
        }
    }

    /// <summary>Writes the selected nodes (or the selected group) to a recipe file, to share.</summary>
    [RelayCommand]
    private async Task ExportRecipeAsync()
    {
        if (await RecipeOfSelectionAsync(Strings.Recipes_ExportTitle) is not { } recipe
            || await Dialogs.PickRecipeToSaveAsync(Strings.Recipes_ExportTitle, RecipeLibrary.FileName(recipe.Name)) is not { } file)
        {
            return;
        }

        Guard(() => RecipeLibrary.Export(recipe, file));
    }

    /// <summary>Brings in a recipe file someone shared: keeps it with the person's recipes, and adds it here when there's a look.</summary>
    [RelayCommand]
    private async Task ImportRecipeAsync()
    {
        if (await Dialogs.PickRecipeToOpenAsync(Strings.Recipes_ImportTitle) is not { } file)
        {
            return;
        }

        LookRecipe recipe;
        try
        {
            recipe = RecipeLibrary.Load(file);
        }
        catch (RecipeUnreadableException e)
        {
            Project.ShowError(Wording.Format(
                e.IsNewer ? Strings.Recipes_Newer : Strings.Recipes_CantRead, Path.GetFileName(file)));
            return;
        }

        var library = Project.Recipes;
        if (library.Find(recipe.Name) is not null)
        {
            var choice = await Dialogs.ChooseAsync(Strings.Recipes_ImportTitle, Wording.Format(Strings.Recipes_ReplaceQuestion, recipe.Name),
                [new DialogOption(Strings.Recipes_Replace, IsDestructive: true), new DialogOption(Strings.Recipes_KeepBoth, IsDefault: true), new DialogOption(Strings.Button_Cancel)]);
            if (choice is null or 2)
            {
                return;
            }

            if (choice == 1)
            {
                recipe = recipe with { Name = FreeRecipeName(library, recipe.Name) };
            }
        }

        if (!Guard(() => library.Save(recipe)))
        {
            return;
        }

        if (Graph is not null)
        {
            var at = Boxes.Count > 0 ? NodeLayout.Extent(Boxes) : default;
            AddRecipe(recipe, new Point(at.X, at.Bottom + 40));
        }
    }

    /// <summary>Takes one of the person's recipes out of their library (Add node's ✕).</summary>
    [RelayCommand]
    private async Task RemoveRecipeAsync(NodeChoice? choice)
    {
        if (choice?.Recipe is not { } saved)
        {
            return;
        }

        var answer = await Dialogs.ChooseAsync(Strings.Recipes_RemoveTitle, Wording.Format(Strings.Recipes_RemoveQuestion, saved.Recipe.Name),
            [new DialogOption(Strings.Recipes_Remove, IsDestructive: true), new DialogOption(Strings.Button_Cancel, IsDefault: true)]);
        if (answer == 0 && Guard(() => Project.Recipes.Remove(saved)))
        {
            FilterChoices();
        }
    }

    private IDialogs Dialogs => _design.Dialogs;

    /// <summary>Whether any node is selected, for what works on several (keeping a recipe).</summary>
    [ObservableProperty]
    private bool _hasSelection;

    // A recipe of the selection, named by the person (a single group's name is offered first); null when cancelled.
    private async Task<LookRecipe?> RecipeOfSelectionAsync(string title)
    {
        if (Graph is not { } graph || _selected.Count == 0)
        {
            Project.ShowError(Strings.Recipes_ChooseNodes);
            return null;
        }

        var group = _selected.Count == 1 ? graph.Find(_selected.First()) : null;
        var offered = group?.Inner is not null ? NodeText.Title(group) : "";
        var name = await Dialogs.PromptAsync(title, Strings.Recipes_Name, offered,
            text => string.IsNullOrWhiteSpace(text) ? Strings.Recipes_NeedsName : null);
        if (name is null)
        {
            return null;
        }

        LookRecipe? recipe = null;
        return Project.Try(() => recipe = LookRecipes.Make(Current, graph, _selected.ToList(), name.Trim())) ? recipe : null;
    }

    private static string FreeRecipeName(RecipeLibrary library, string name)
    {
        for (var n = 2; ; n++)
        {
            var named = $"{name} {n}";
            if (library.Find(named) is null)
            {
                return named;
            }
        }
    }

    // The library is files on disk: a full disk or a locked file is a message, never a crash.
    private bool Guard(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Project.ShowError(Wording.Format(Strings.Recipes_CantWrite, e.Message));
            return false;
        }
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        if (_template is { } t && _layer is { } l && _selected.Count > 0)
        {
            var nodes = _selected.ToList();
            Project.Try(() => Looks.RemoveNodes(t, l, _path, nodes));
        }
    }

    [RelayCommand]
    private void DuplicateSelected()
    {
        if (_template is { } t && _layer is { } l && _selected.Count > 0)
        {
            IReadOnlyList<NodeId> copies = [];
            var nodes = _selected.ToList();
            if (Project.Try(() => copies = Looks.Duplicate(t, l, _path, nodes)))
            {
                Select(copies);
            }
        }
    }

    // What Copy or Cut took, for this project: Paste puts it in whichever layer's look, or group, is open.
    private LookGraph? _copied;

    /// <summary>Ctrl+C: copies the selected nodes and the wires among them.</summary>
    [RelayCommand]
    private void CopySelected() => _copied = Graph is { } g && NodeClipboard.Copy(g, _selected) is { } copied ? copied : _copied;

    /// <summary>Ctrl+X: copies the selected nodes and takes them away.</summary>
    [RelayCommand]
    private void CutSelected()
    {
        if (_template is { } t && _layer is { } l && Graph is { } g && NodeClipboard.Copy(g, _selected) is { } copied)
        {
            _copied = copied;
            var nodes = _selected.ToList();
            Project.Try(() => Looks.CutNodes(t, l, _path, nodes));
        }
    }

    /// <summary>Ctrl+V: pastes the copied nodes, their middle at <paramref name="at"/>. A layer without a look gets one.</summary>
    public void Paste(Point at)
    {
        if (_template is not { } t || _layer is not { } l || _copied is not { } copied || (Graph is null && !CanAddLook))
        {
            return;
        }

        var size = NodeLayout.Extent(NodeLayout.Lay(copied, _shownLayer)).Size;
        IReadOnlyList<NodeId> pasted = [];
        if (Project.Try(() => pasted = Looks.Paste(t, l, _path, copied, Panel(new Point(at.X - (size.Width / 2), at.Y - (size.Height / 2))))))
        {
            Select(pasted);
        }
    }

    [RelayCommand]
    private void GroupSelected()
    {
        if (_template is { } t && _layer is { } l && _selected.Count > 0)
        {
            NodeId group = default;
            var nodes = _selected.ToList();
            if (Project.Try(() => group = Looks.Group(t, l, _path, nodes, Strings.Nodes_NewGroupName)))
            {
                Select([group]);
            }
        }
    }

    [RelayCommand]
    private void UngroupSelected()
    {
        if (_template is not { } t || _layer is not { } l || Graph is null)
        {
            return;
        }

        foreach (var group in _selected.Where(n => Graph.Find(n)?.Inner is not null).ToList())
        {
            Project.Try(() => Looks.Ungroup(t, l, _path, group));
        }
    }

    /// <summary>Mutes the selected nodes, or unmutes them when they all are (M).</summary>
    [RelayCommand]
    private void MuteSelected()
    {
        if (_template is { } t && _layer is { } l && Graph is { } g && _selected.Count > 0)
        {
            var mute = !_selected.All(n => g.Find(n)?.Muted == true);
            var nodes = _selected.ToList();
            Project.Try(() => Looks.Mute(t, l, _path, nodes, mute));
        }
    }

    /// <summary>Opens the selected group to edit inside it (Tab).</summary>
    [RelayCommand]
    private void OpenGroup()
    {
        if (Graph is { } g && _selected.Count == 1 && g.Find(_selected.First())?.Inner is not null)
        {
            Open(_selected.First());
        }
    }

    public void Open(NodeId group)
    {
        if (Graph?.Find(group)?.Inner is null)
        {
            return;
        }

        _path.Add(group);
        _selected.Clear();
        OnPropertyChanged(nameof(ViewKey));
        Refresh();
    }

    /// <summary>Steps out of the open group (Tab or Escape in a group), selecting it.</summary>
    [RelayCommand]
    private void CloseGroup()
    {
        if (_path.Count > 0)
        {
            GoTo(_path.Count - 1);
        }
    }

    /// <summary>Goes to a step of the bar: 0 is the layer's own graph.</summary>
    public void GoTo(int depth)
    {
        if (depth < 0 || depth >= _path.Count)
        {
            return;
        }

        var left = _path[depth];
        _path.RemoveRange(depth, _path.Count - depth);
        _selected.Clear();
        _selected.Add(left);
        OnPropertyChanged(nameof(ViewKey));
        Refresh();
    }

    [RelayCommand]
    private void GoToCrumb(NodeCrumb crumb) => GoTo(crumb.Depth);

    /// <summary>Wires an output to an input. False when they don't fit: the control then shows nothing new.</summary>
    public bool Connect(NodeId from, string output, NodeId to, string input)
    {
        if (_template is not { } t || _layer is not { } l)
        {
            return false;
        }

        var connected = false;
        Project.Try(() => connected = Looks.Connect(t, l, _path, new LookLink(from, output, to, input)));
        return connected;
    }

    /// <summary>Whether a wire from this output into this input would be accepted: the control shows it while dragging.</summary>
    public bool Fits(NodeId from, string output, NodeId to, string input) =>
        Graph is { } g && NodeCatalogue.CanConnect(g, new LookLink(from, output, to, input));

    public void Disconnect(NodeId node, string input)
    {
        if (_template is { } t && _layer is { } l && Graph?.LinkInto(node, input) is not null)
        {
            Project.Try(() => Looks.Disconnect(t, l, _path, node, input));
        }
    }

    /// <summary>Starts dragging the selected nodes: one undo step when <see cref="FinishMove"/> is called.</summary>
    public void BeginMove()
    {
        _move?.Dispose();
        _move = _template is { } t && _layer is not null && _selected.Count > 0 ? Project.Session.Templates.BeginChange(EditLabels.MoveNodes, t) : null;
    }

    /// <summary>Shows the selected nodes moved by (<paramref name="dx"/>, <paramref name="dy"/>) panel units from where the drag began.</summary>
    public void ShowMove(double dx, double dy)
    {
        if (_move is null || _layer is not { } l)
        {
            return;
        }

        var nodes = _selected.ToList();
        var path = _path.ToList();
        _move.Show(t => LookCommands.InGraph(t, l, path, g => LookCommands.Moved(g, nodes, Round(dx), Round(dy))));
    }

    public void FinishMove()
    {
        _move?.Finish();
        _move?.Dispose();
        _move = null;
    }

    public void CancelMove()
    {
        _move?.Dispose();
        _move = null;
    }

    partial void OnSelectedLabelChanged(string? value)
    {
        if (_syncing || _template is not { } t || _layer is not { } l || _selected.Count != 1 || Graph?.Find(_selected.First()) is not { } node)
        {
            return;
        }

        if ((string.IsNullOrWhiteSpace(value) ? null : value.Trim()) != node.Label)
        {
            Project.Try(() => Looks.Rename(t, l, _path, node.Id, value));
        }
    }

    partial void OnSelectedMutedChanged(bool value)
    {
        if (_syncing || _template is not { } t || _layer is not { } l || _selected.Count != 1 || Graph?.Find(_selected.First()) is not { } node || node.Muted == value)
        {
            return;
        }

        Project.Try(() => Looks.Mute(t, l, _path, [node.Id], value));
    }

    /// <summary>Sets a setting of the selected node; the settings rows call this.</summary>
    internal void Set(NodeId node, string name, LookValue? value)
    {
        if (_template is { } t && _layer is { } l && Graph?.Find(node) is { } n && !Equals(n.SettingOf(name), value))
        {
            Project.Try(() =>
            {
                if (name == SharedLight.Port && value is YesNoSetting { Value: false })
                {
                    Looks.GiveOwnLight(t, l, _path, node);
                }
                else
                {
                    Looks.SetSetting(t, l, _path, node, name, value);
                }
            });
        }
    }

    /// <summary>Starts dragging a setting of the selected node: one undo step when the change is finished.</summary>
    internal TemplateChange? BeginSetting() =>
        _template is { } t && _layer is not null ? Project.Session.Templates.BeginChange(EditLabels.ChangeNodeSetting, t) : null;

    /// <summary>Shows a setting as it is while being dragged.</summary>
    internal void ShowSetting(TemplateChange change, NodeId node, string name, LookValue? value)
    {
        if (_layer is { } l)
        {
            var path = _path.ToList();
            change.Show(t => LookCommands.InGraph(t, l, path, g => g.UpdateNode(node, n => n.Set(name, value))));
        }
    }

    // --- The project's pictures, for the picture chooser ---

    internal IReadOnlyList<string> Assets() => Project.Session.Assets.All();

    internal Bitmap? Thumbnail(string asset) => _thumbnails.Of(asset);

    /// <summary>Copies a picture file into the project; null when none is chosen or it can't be read.</summary>
    internal async Task<string?> AddPictureAsync() =>
        await Dialogs.PickArtFileAsync(Strings.Nodes_AddPictureTitle) is { } file ? (await _design.AddPictureAsync(file))?.Asset : null;

    /// <summary>A picture was read, or changed on disk: a node laying it may work now, and the chooser can show it.</summary>
    public void PicturesChanged()
    {
        if (_template is { } t && _layer is { } l && Current.FindTemplate(t)?.LookOf(l) is { } look && look.Values().Any(v => v is AssetSetting))
        {
            Refresh();
        }
        else if (Settings.OfType<AssetSettingRow>().Any())
        {
            RefreshSettings();
        }
    }

    /// <summary>Who else moves when the shared light is changed here.</summary>
    internal string? SharedLightNote() =>
        _template is not { } t || _layer is not { } l ? null : SharedLight.OtherLayers(Current, t, l) switch
        {
            0 => Strings.Nodes_SharedLightAlone,
            1 => Strings.Nodes_SharedLightOne,
            var n => Wording.Format(Strings.Nodes_SharedLightMany, n),
        };

    /// <summary>Moves the project's light, which every light node using it follows (as Photoshop's global light).</summary>
    internal void SetProjectLight(GlobalLight light) => Project.Try(() => Looks.SetLight(light));

    internal Task<Colour?> PickColourAsync(Colour start) => _design.PickPlainColourAsync(start);

    internal Project Current => Project.Document.Current;

    // --- Working out what to show ---

    private bool _syncing;

    private static bool Opens(LookGraph look, IReadOnlyList<NodeId> path)
    {
        var graph = look;
        foreach (var id in path)
        {
            if (graph.Find(id)?.Inner is not { } inner)
            {
                return false;
            }

            graph = inner;
        }

        return true;
    }

    private void RefreshCrumbs(string? layerName, LookGraph? look)
    {
        var crumbs = new List<NodeCrumb>();
        if (look is not null && layerName is not null)
        {
            crumbs.Add(new NodeCrumb(layerName, 0, _path.Count == 0));
            var graph = look;
            for (var i = 0; i < _path.Count; i++)
            {
                var group = graph.Find(_path[i])!;
                crumbs.Add(new NodeCrumb(NodeText.Title(group), i + 1, i == _path.Count - 1));
                graph = group.Inner!;
            }
        }

        if (!crumbs.SequenceEqual(Crumbs))
        {
            Crumbs.Clear();
            foreach (var crumb in crumbs)
            {
                Crumbs.Add(crumb);
            }
        }
    }

    private void RefreshPreviews(LookGraph? look, Template? template, LayerId? layer)
    {
        if (look is null || template is null || layer is not { } id || Graph is not { } shown)
        {
            WireText = new Dictionary<LookLink, string>();
            WireColours = new Dictionary<LookLink, Colour>();
            Problems = new Dictionary<NodeId, string>();
            _previews.Clear();
            _ownPictures = new Dictionary<NodeId, IReadOnlySet<Effect>>();
            _lookEffect = null;
            RefreshTimes(tell: false);
            return;
        }

        var card = _design.PreviewCardOrBlank;
        var context = new LookContext(card, Current.Schema, v => Wording.Of(v)) { Light = Current.Light, Layer = _shownLayer, HasPicture = Project.Session.Assets.Has };
        var (values, problems) = LookEngine.WireValues(look, _path, context);
        var whole = LookEngine.Evaluate(look, context).Problems;
        WireText = values.Select(v => (v.Key, Text: Describe(v.Value))).Where(v => v.Text is not null).ToDictionary(v => v.Key, v => v.Text!);

        WireColours = values.Where(v => v.Value is ColourFlow).ToDictionary(v => v.Key, v => ((ColourFlow)v.Value).Colour);

        // The look exactly as the card draws it, swatches worked out: the pictures on its wires, and what each node costs.
        var drawn = CardEvaluator.ForCard(Current, template, card);
        var resolved = drawn.LookOf(id) ?? look;
        var drawnContext = context with { Layer = drawn.FindLayer(id) };
        var wires = LookEngine.WireValues(resolved, _path, drawnContext).Values;
        _ownPictures = LookCosts.OwnPictures(shown, wires);
        _lookEffect = LookEngine.Evaluate(resolved, drawnContext).Effect;
        RefreshTimes(tell: false);

        // How many points a spacing gives is only known on the layer's own outline.
        var spaced = wires.Where(v => v.Value is PointsFlow { Points: EdgePoints { Count: null } }).ToList();
        var effects = wires.Select(v => (v.Key, Picture: FlowPictures.Of(v.Value, RgbColour.Black))).Where(v => v.Picture is not null).ToDictionary(v => v.Key, v => v.Picture!);
        var showsPictures = effects.Count > 0 && ShowsWirePictures;
        if (!showsPictures)
        {
            _previews.Clear();
        }

        var tooMany = new HashSet<NodeId>();
        if (showsPictures || spaced.Count > 0)
        {
            var alone = CardEvaluator.Evaluate(Current, TemplateEdits.ShowingOnly(template, id), card, v => Wording.Of(v));
            var sources = Project.Prepare(alone);
            if (showsPictures)
            {
                _previews.Update(alone, effects, sources);
            }

            if (spaced.Count > 0 && alone.Looks() is [var (op, _), ..])
            {
                tooMany.UnionWith(spaced.Where(v => LookPlaces.Of(((PointsFlow)v.Value).Points, op.Children, sources).IsCut).Select(v => v.Key.From));
            }
        }

        // Problems in the shown graph mark their node; problems deeper inside mark the group that holds them.
        var marks = new Dictionary<NodeId, string>();
        foreach (var problem in problems.Concat(whole).Distinct())
        {
            if (problem.Path.Count == _path.Count && problem.Path.SequenceEqual(_path))
            {
                marks.TryAdd(problem.Node, NodeText.Problem(problem.Kind));
            }
            else if (problem.Path.Count > _path.Count && problem.Path.Take(_path.Count).SequenceEqual(_path))
            {
                marks.TryAdd(problem.Path[_path.Count], Strings.NodeProblem_Inside);
            }
        }

        foreach (var node in tooMany)
        {
            marks.TryAdd(node, NodeText.Problem(LookProblemKind.TooManyPoints));
        }

        Problems = marks;
    }

    private Layer? _shownLayer;
    private IReadOnlyDictionary<NodeId, IReadOnlySet<Effect>> _ownPictures = new Dictionary<NodeId, IReadOnlySet<Effect>>();
    private Effect? _lookEffect;

    // The layer as it is on the preview card, with colours still named by their swatches, and what its node shows of it.
    private void RefreshLayer(Template? template, LayerId? layer)
    {
        _shownLayer = template is not null && layer is { } id && Graph is not null
            ? CardEvaluator.Adapt(Current.ResolveParagraphStyles(template), _design.PreviewCardOrBlank, Current.Swatches).FindLayer(id)
            : null;
        var (texts, colours) = (new Dictionary<string, string>(), new Dictionary<string, Colour>());
        if (_shownLayer is { } shown)
        {
            foreach (var (name, _) in LayerValues.All.Where(v => LayerValues.Has(shown, v.Name)))
            {
                var value = LayerValues.Of(shown, name);
                texts[name] = value switch
                {
                    null => name == LayerValues.Fill && shown is ShapeLayer { Fill: not null } || name == LayerValues.OutlineColour && LayerOutline.Of(shown) is not null
                        ? Strings.Nodes_LayerGradient
                        : Strings.Nodes_LayerNone,
                    TextFlow t => t.Text,
                    LengthFlow l when name == LayerValues.Size => LengthText.Format(l.Length, LengthUnit.Point, Wording.Culture),
                    _ => Describe(value) ?? "",
                };
                if (value is ColourFlow c)
                {
                    colours[name] = c.Colour;
                }
            }
        }

        LayerText = texts;
        LayerColours = colours;
    }

    // The times of the last full drawing of this look, if there has been one since it last changed.
    private void RefreshTimes(bool tell = true)
    {
        var times = _lookEffect is { } effect ? Project.Live.TimesOf(effect) : null;
        if (times is null && _lookEffect is not null && NodeTimes.Count > 0 && !tell)
        {
            return; // Just changed: what is known stays until the new drawing is done, rather than the lights flickering.
        }

        NodeTimes = times is null ? new Dictionary<NodeId, TimeSpan>() : LookCosts.Times(_ownPictures, times);
        LookTime = times?.Values.Aggregate(TimeSpan.Zero, (sum, t) => sum + t);
        LookTimeText = LookTime is { } all ? Wording.Format(Strings.Nodes_Time, Milliseconds(all)) : null;
        if (tell)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private static string Milliseconds(TimeSpan time) => time.TotalMilliseconds.ToString(time.TotalMilliseconds < 10 ? "0.#" : "0", Wording.Culture);

    /// <summary>What a node's light says when pointed at: how long it takes, and its part of the look's time.</summary>
    public string? TimeTip(NodeId node) => NodeTimes.TryGetValue(node, out var time) && LookTime is { TotalMilliseconds: > 0 } all
        ? Wording.Format(Strings.Nodes_NodeTime, Milliseconds(time), Math.Round(100 * time / all).ToString("0", Wording.Culture))
        : null;

    /// <summary>A gradient's colours from end to end: its own, or what the wires into it carry for the preview card.</summary>
    internal ColourRow RowOf(LookGraph graph, LookNode node, string name)
    {
        Colour? Of(string input) => graph.LinkInto(node.Id, input) is { } link
            ? WireColours.GetValueOrDefault(link)
            : ((node.SettingOf(input) ?? NodeCatalogue.Find(node.Kind)?.Input(input)?.Default) as ColourSetting)?.Colour;
        var (start, middle, end) = NodeCatalogue.EndsOf(node.Kind);
        return new ColourRow(
            Of(start) ?? RgbColour.Black,
            middle is null ? null : Of(middle),
            Of(end) ?? RgbColour.White,
            node.SettingOf(name) is ColoursSetting row ? row.Row : []);
    }

    /// <summary>What a node's "?" shows.</summary>
    public NodeHelp? HelpFor(NodeId id)
    {
        if (Graph is not { } graph || graph.Find(id) is not { } node)
        {
            return null;
        }

        var (inputs, outputs, _) = NodeLayout.Ports(graph, node, _shownLayer);
        static IReadOnlyList<NodeHelpPort> Ports(IEnumerable<(string Name, PortType? Type)> ports) =>
            [.. ports.Select(p => new NodeHelpPort(NodeText.Port(p.Name), p.Type is { } t ? NodeText.Type(t) : "", "Hammock.Port." + (p.Type ?? PortType.Number)))];

        // An effect that comes with Hammock is a group by its name: its help is the effect's.
        var effect = node.Kind == LookGraph.GroupKind ? _kinds.FirstOrDefault(k => k.BuiltIn is not null && k.Title == node.Label) : null;
        return new NodeHelp(NodeText.Title(node), effect?.Family ?? NodeText.Family(node.Kind), NodeText.FamilyColour(node.Kind), effect?.Help ?? NodeText.Help(node.Kind), Ports(inputs), Ports(outputs));
    }

    private string? Describe(Flow flow) => flow switch
    {
        NumberFlow n => n.Number.ToString("0.###", Wording.Culture),
        LengthFlow l => LengthText.Format(l.Length, LengthUnit.Millimetre, Wording.Culture),
        ColourFlow c => ColourText.Format(c.Colour, Current, Wording.Culture),
        YesNoFlow b => b.Value ? Strings.Nodes_Yes : Strings.Nodes_No,
        ColoursFlow c => c.Row.Count == 1 ? Strings.Nodes_OneColour : Wording.Format(Strings.Nodes_ManyColours, c.Row.Count),
        PointsFlow p => CountOf(p.Points) is { } count ? count == 1 ? Strings.Nodes_OnePoint : Wording.Format(Strings.Nodes_ManyPoints, count) : null,
        TextFlow t => t.Text.Length > 24 ? $"“{t.Text[..23]}…”" : $"“{t.Text}”",
        _ => null,
    };

    // How many points there will be, where that is asked for rather than found out on the outline.
    private static int? CountOf(LookPoints points) => points switch
    {
        EdgePoints { OnCorners: false } e => e.Count,
        CirclePoints c => c.Count,
        GridPoints g => (int)Math.Min((long)g.Across * g.Down, LookPoints.Most),
        VariedPoints v => CountOf(v.Points),
        _ => null,
    };

    private void RefreshSettings()
    {
        var node = _selected.Count == 1 ? Graph?.Find(_selected.First()) : null;
        _syncing = true;
        try
        {
            HasSelectedNode = node is not null;
            HasSelection = _selected.Count > 0;
            SelectedTitle = node is null ? null : NodeText.Kind(node.Kind);
            SelectedLabel = node?.Label;
            SelectedMuted = node?.Muted ?? false;
            IsLayerNode = node?.Kind == NodeCatalogue.LayerIn;
            SelectedProblem = node is not null && Problems.TryGetValue(node.Id, out var problem) ? problem : null;
        }
        finally
        {
            _syncing = false;
        }

        var rows = node is null || Graph is null ? [] : NodeSettingRow.For(this, Graph, node);
        if (rows.Count == Settings.Count && Settings.Zip(rows).All(r => r.First.CanShow(r.Second)))
        {
            // The same rows, perhaps with new values: a number box being dragged must stay the same box to the end.
            foreach (var (row, now) in Settings.Zip(rows).ToList())
            {
                row.Show(now);
            }
        }
        else
        {
            Settings.Clear();
            foreach (var row in rows)
            {
                Settings.Add(row);
            }
        }
    }

    private static PanelPoint Panel(Point at) => new(Round(at.X), Round(at.Y));

    // Positions are kept to whole panel units, so files stay short.
    private static decimal Round(double value) => (decimal)Math.Round(value);
}

/// <summary>
/// A row of the selected node's settings on the panel's side: one per input (its own value, or where its wire comes
/// from) and one per option. <see cref="Key"/> says what the row shows, so unchanged rows aren't rebuilt.
/// </summary>
internal abstract partial class NodeSettingRow(NodeEditorViewModel owner, LookNode node, string name) : ObservableObject
{
    protected NodeEditorViewModel Owner { get; } = owner;

    protected LookNode Node { get; } = node;

    public string Name { get; } = name;

    public virtual string Label => NodeText.Port(Name);

    public abstract string Key { get; }

    /// <summary>Whether this row can go on showing what <paramref name="now"/> shows, without being replaced by it.</summary>
    public virtual bool CanShow(NodeSettingRow now) => now.Key == Key;

    /// <summary>Takes over the value of a row it <see cref="CanShow"/>.</summary>
    public virtual void Show(NodeSettingRow now)
    {
    }

    protected bool IsSameSetting(NodeSettingRow other) => other.GetType() == GetType() && other.Node.Id == Node.Id && other.Name == Name;

    protected void Set(LookValue? value) => Owner.Set(Node.Id, Name, value);

    public static IReadOnlyList<NodeSettingRow> For(NodeEditorViewModel owner, LookGraph graph, LookNode node)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(node);
        var rows = new List<NodeSettingRow>();
        var kind = NodeCatalogue.Find(node.Kind);
        if (node.Kind == NodeCatalogue.LayerIn)
        {
            return [.. LayerValues.All.Where(v => owner.LayerText.ContainsKey(v.Name)).Select(v => new LayerValueRow(owner, node, v.Name))];
        }

        var (inputs, _, _) = NodeLayout.Ports(graph, node);
        foreach (var (name, type) in inputs)
        {
            if (graph.LinkInto(node.Id, name) is { } link)
            {
                var from = graph.Find(link.From);
                rows.Add(new WiredSettingRow(owner, node, name, from is null ? "" : $"{NodeText.Title(from)} · {NodeText.Port(link.Output)}"));
                continue;
            }

            var value = node.SettingOf(name) ?? kind?.Input(name)?.Default;
            if (SharedLightRow(owner, graph, node, name) is { } lightRow)
            {
                rows.Add(lightRow);
                continue;
            }

            switch (type)
            {
                case PortType.Number:
                    rows.Add(new NumberSettingRow(owner, node, name, value is NumberSetting n ? n.Number : 0));
                    break;
                case PortType.Length:
                    rows.Add(new LengthSettingRow(owner, node, name, value is LengthSetting l ? l.Length : Length.Zero));
                    break;
                case PortType.Colour:
                    rows.Add(new ColourSettingRow(owner, node, name, value is ColourSetting c ? c.Colour : RgbColour.Black));
                    break;
                case PortType.YesNo:
                    rows.Add(new YesNoSettingRow(owner, node, name, value is YesNoSetting b && b.Value,
                        name == SharedLight.Port && SharedLight.Follows(graph, node, SharedLight.Angle) ? owner.SharedLightNote() : null));
                    break;
                case PortType.Text:
                    rows.Add(new TextSettingRow(owner, node, name, value is TextSetting t ? t.Text : ""));
                    break;
                case PortType.Colours:
                    rows.Add(new ColoursSettingRow(owner, node, name, ColourRow.Only(value is ColoursSetting row ? row.Row : []), NodeCatalogue.UsesColoursOneByOne(node)));
                    break;
                default:
                    rows.Add(new WiredSettingRow(owner, node, name, Strings.Nodes_NotWired));
                    break;
            }
        }

        foreach (var option in kind?.Options ?? [])
        {
            // A gradient's bar comes right under the colours at its ends; which picture comes before how it is laid.
            var place = option.Type switch
            {
                OptionType.Colours => rows.FindIndex(r => r.Name == NodeCatalogue.EndsOf(node.Kind).End) + 1,
                OptionType.Asset => 0,
                _ => rows.Count,
            };
            rows.Insert(place, option.Type switch
            {
                OptionType.Field => new FieldSettingRow(owner, node, option.Name, node.SettingOf(option.Name) is FieldSetting f ? f.Field : null),
                OptionType.Colours => new ColoursSettingRow(owner, node, option.Name, owner.RowOf(graph, node, option.Name)),
                OptionType.Asset => new AssetSettingRow(owner, node, option.Name, node.SettingOf(option.Name) is AssetSetting a ? a.Asset : null),
                _ => new ChoiceSettingRow(owner, node, option, node.SettingOf(option.Name) is ChoiceSetting c ? c.Choice : option.Default),
            });
        }

        return rows;
    }

    // An angle or altitude that follows the shared light shows that light, and changing it moves it for every node that
    // uses it, as Photoshop's "Use global light" does.
    private static NumberSettingRow? SharedLightRow(NodeEditorViewModel owner, LookGraph graph, LookNode node, string name)
    {
        var light = owner.Current.Light;
        return SharedLight.ValueOf(light, graph, node, name) is not { } value ? null
            : name == SharedLight.Angle
                ? new NumberSettingRow(owner, node, name, value, v => owner.SetProjectLight(light with { Angle = v }), Strings.Nodes_ProjectLightAngle)
                : new NumberSettingRow(owner, node, name, value, v => owner.SetProjectLight(light with { Altitude = v }), Strings.Nodes_ProjectLightAltitude);
    }
}

/// <summary>One of the layer's own properties, as the layer node gives it: shown here, changed in the layer's own panels.</summary>
internal sealed class LayerValueRow(NodeEditorViewModel owner, LookNode node, string name) : NodeSettingRow(owner, node, name)
{
    public string Text { get; } = owner.LayerText[name];

    public IBrush? Brush { get; } = owner.LayerColours.TryGetValue(name, out var colour) ? ColourBrushes.For(colour, owner.Current) : null;

    public override string Key => $"layer/{Node.Id}/{Name}/{Text}/{Brush}";
}

/// <summary>An input with a wire into it: where its value comes from.</summary>
internal sealed class WiredSettingRow(NodeEditorViewModel owner, LookNode node, string name, string from) : NodeSettingRow(owner, node, name)
{
    public string From { get; } = from;

    public override string Key => $"wired/{Node.Id}/{Name}/{From}";
}

internal sealed partial class NumberSettingRow : NodeSettingRow
{
    private decimal _value;
    private Action<decimal>? _apply;
    private readonly string? _label;

    /// <param name="apply">What a new number changes, when it isn't the node's own setting.</param>
    /// <param name="label">The row's words, when they aren't the port's.</param>
    public NumberSettingRow(NodeEditorViewModel owner, LookNode node, string name, decimal value, Action<decimal>? apply = null, string? label = null)
        : base(owner, node, name)
    {
        _value = value;
        _apply = apply;
        _label = label;
        _text = value.ToString("0.###", Wording.Culture);
    }

    [ObservableProperty]
    private string _text;

    public override string Label => _label ?? base.Label;

    /// <summary>Whether this is the shared light's value, not the node's own: marked with a sun.</summary>
    public bool IsSharedLight => _apply is not null;

    /// <summary>What the row's words don't say, when it changes something beyond the node; null otherwise.</summary>
    public string? Tip => _apply is null ? null : Strings.Nodes_ProjectLightTip;

    public override string Key => $"number/{Node.Id}/{Name}/{_value}/{_label}";

    public override bool CanShow(NodeSettingRow now) => IsSameSetting(now) && ((NumberSettingRow)now)._label == _label;

    public override void Show(NodeSettingRow now)
    {
        var row = (NumberSettingRow)now;
        _apply = row._apply;
        if (row._value != _value)
        {
            _value = row._value;
            Text = row.Text;
        }
    }

    partial void OnTextChanged(string value)
    {
        if (decimal.TryParse(value, NumberStyles.Float, Wording.Culture, out var number) && number != _value)
        {
            if (_apply is { } apply)
            {
                apply(number);
            }
            else
            {
                Set(new NumberSetting(number));
            }
        }
    }
}

internal sealed partial class LengthSettingRow : NodeSettingRow
{
    private Length _value;

    public LengthSettingRow(NodeEditorViewModel owner, LookNode node, string name, Length value)
        : base(owner, node, name)
    {
        _value = value;
        _text = LengthText.Format(value, LengthUnit.Millimetre, Wording.Culture);
    }

    [ObservableProperty]
    private string _text;

    public override string Key => $"length/{Node.Id}/{Name}/{_value.Emu}";

    public override bool CanShow(NodeSettingRow now) => IsSameSetting(now);

    public override void Show(NodeSettingRow now)
    {
        var row = (LengthSettingRow)now;
        if (row._value != _value)
        {
            _value = row._value;
            Text = row.Text;
        }
    }

    partial void OnTextChanged(string value)
    {
        if (LengthText.TryParse(value, Wording.Culture, LengthUnit.Millimetre, out var length) && length != _value)
        {
            Set(new LengthSetting(length));
        }
    }
}

internal sealed partial class ColourSettingRow(NodeEditorViewModel owner, LookNode node, string name, Colour colour) : NodeSettingRow(owner, node, name)
{
    public IBrush Brush => ColourBrushes.For(colour, Owner.Current);

    public string Description => ColourText.Format(colour, Owner.Current, Wording.Culture);

    public override string Key => $"colour/{Node.Id}/{Name}/{colour}";

    [RelayCommand]
    private async Task PickAsync()
    {
        if (await Owner.PickColourAsync(colour) is { } picked)
        {
            Set(new ColourSetting(picked));
        }
    }
}

internal sealed partial class YesNoSettingRow : NodeSettingRow
{
    private readonly bool _value;

    /// <param name="note">What the choice means for the rest of the project, shown under it; null for nothing.</param>
    public YesNoSettingRow(NodeEditorViewModel owner, LookNode node, string name, bool value, string? note = null)
        : base(owner, node, name)
    {
        Note = note;
        _value = value;
        _isOn = value;
    }

    [ObservableProperty]
    private bool _isOn;

    public string? Note { get; }

    public override string Key => $"yesno/{Node.Id}/{Name}/{_value}/{Note}";

    partial void OnIsOnChanged(bool value)
    {
        if (value != _value)
        {
            Set(new YesNoSetting(value));
        }
    }
}

internal sealed partial class TextSettingRow : NodeSettingRow
{
    private readonly string _value;

    public TextSettingRow(NodeEditorViewModel owner, LookNode node, string name, string value)
        : base(owner, node, name)
    {
        _value = value;
        _text = value;
        Words = ChoiceWords.Of(node, name);
    }

    /// <summary>The words this setting is there for, offered in a list; empty for text that can be anything.</summary>
    public IReadOnlyList<string> Words { get; }

    public bool HasWords => Words.Count > 0;

    [ObservableProperty]
    private string _text;

    public override string Key => $"text/{Node.Id}/{Name}/{_value}";

    partial void OnTextChanged(string value)
    {
        if (value != _value)
        {
            Set(new TextSetting(value));
        }
    }
}

/// <summary>A choice and its shown name, for a choice option's list.</summary>
internal sealed record NodeChoiceItem(string Key, string Label);

internal sealed partial class ChoiceSettingRow : NodeSettingRow
{
    private readonly string? _value;

    public ChoiceSettingRow(NodeEditorViewModel owner, LookNode node, OptionInfo option, string? value)
        : base(owner, node, option.Name)
    {
        _value = value;
        Items = [.. option.Choices.Select(c => new NodeChoiceItem(c, NodeText.Choice(c)))];
        _selected = Items.FirstOrDefault(i => i.Key == value);
    }

    public IReadOnlyList<NodeChoiceItem> Items { get; }

    [ObservableProperty]
    private NodeChoiceItem? _selected;

    public override string Key => $"choice/{Node.Id}/{Name}/{_value}";

    partial void OnSelectedChanged(NodeChoiceItem? value)
    {
        if (value is not null && value.Key != _value)
        {
            Set(new ChoiceSetting(value.Key));
        }
    }
}

/// <summary>A card field and its name, for a field option's list.</summary>
internal sealed record NodeFieldItem(FieldId Id, string Name);

internal sealed partial class FieldSettingRow : NodeSettingRow
{
    private readonly FieldId? _value;

    public FieldSettingRow(NodeEditorViewModel owner, LookNode node, string name, FieldId? value)
        : base(owner, node, name)
    {
        _value = value;
        Items = [.. owner.Current.Schema.Fields.Select(f => new NodeFieldItem(f.Id, f.Name))];
        _selected = Items.FirstOrDefault(i => i.Id == value);
    }

    public IReadOnlyList<NodeFieldItem> Items { get; }

    [ObservableProperty]
    private NodeFieldItem? _selected;

    public override string Key => $"field/{Node.Id}/{Name}/{_value}/{string.Join('|', Items)}";

    partial void OnSelectedChanged(NodeFieldItem? value)
    {
        if (value is not null && value.Id != _value)
        {
            Set(new FieldSetting(value.Id));
        }
    }
}

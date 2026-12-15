using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Hammock.Spikes.DocumentModel;

// Phase 0 document-model spike. Usage: dotnet run -- [--cards 1000] [--edits 10000] [--seed 7]
// Exit code 0 only if every check passes.

var inv = CultureInfo.InvariantCulture;
var cardCount = int.Parse(Arg("--cards") ?? "1000", inv);
var editCount = int.Parse(Arg("--edits") ?? "10000", inv);
var seed = int.Parse(Arg("--seed") ?? "7", inv);
var rng = new Random(seed);
var failures = new List<string>();
void Check(bool ok, string what)
{
    if (!ok)
    {
        failures.Add(what);
        Console.WriteLine("FAIL  " + what);
    }
}

// ---- Build a project: schema, 1,000 cards, one template with a nested layer tree ----
var fName = new FieldId("name");
var fType = new FieldId("type");
var fCost = new FieldId("cost");
var fRules = new FieldId("rules");
string[] types = ["Attack", "Movement", "Special", "Defense"];
var schema = new Schema([
    new FieldDef(fName, "Name", FieldType.Text, []),
    new FieldDef(fType, "Type", FieldType.Choice, [.. types]),
    new FieldDef(fCost, "Cost", FieldType.Number, []),
    new FieldDef(fRules, "Rules text", FieldType.Text, []),
]);
var cards = ImmutableSortedDictionary.CreateBuilder<CardId, Card>();
for (var i = 0; i < cardCount; i++)
{
    var id = CardId.New();
    cards[id] = new Card(id, i % 2 == 0 ? "core" : "expansion", ImmutableDictionary<FieldId, FieldValue>.Empty
        .Add(fName, new TextValue($"Card {i}"))
        .Add(fType, new ChoiceValue(types[i % types.Length]))
        .Add(fCost, new NumberValue(i % 7))
        .Add(fRules, new TextValue(Words(20))));
}

Layer Leaf(string name, LayerKind kind) => new(LayerId.New(), name, kind, rng.Next(0, 150), rng.Next(0, 230), 40, 20, true, []);
Layer Group(string name, params Layer[] children) => new(LayerId.New(), name, LayerKind.Group, 0, 0, 178, 249, true, [.. children]);
var root = Group("Card",
    Group("Frame", Leaf("Border", LayerKind.Shape), Leaf("Name bar", LayerKind.Shape), Leaf("Type bar", LayerKind.Shape)),
    Group("Art", Leaf("Art", LayerKind.Image), Leaf("Art frame", LayerKind.Shape)),
    Group("Text", Leaf("Name", LayerKind.Text), Leaf("Type line", LayerKind.Text), Leaf("Rules", LayerKind.Text), Leaf("Flavor", LayerKind.Text)),
    Group("Finishes", Leaf("Foil border", LayerKind.Shape)));
var initial = new Project("Stress test", schema, cards.ToImmutable(),
    ImmutableSortedDictionary<string, Template>.Empty.Add("creature", new Template("creature", "Creature", root)));

var doc = new Document(initial);
var initialFingerprint = Fingerprint.Of(initial);
var changeSets = 0;
ChangeSet? lastChange = null;
doc.Changed += cs => { changeSets++; lastChange = cs; };

// ---- A background "renderer" reads the document continuously, with no locks ----
using var stopReader = new CancellationTokenSource();
long reads = 0;
Exception? readerError = null;
var reader = Task.Run(() =>
{
    var r = new Random(1);
    try
    {
        while (!stopReader.IsCancellationRequested)
        {
            var snapshot = doc.Current; // a consistent version: nothing can change inside it
            var count = 0;
            foreach (var (_, card) in snapshot.Cards)
            {
                if (card.Values.TryGetValue(fRules, out var v) && v is TextValue t && t.Text.Length >= 0)
                {
                    count++;
                }
            }

            if (count > snapshot.Cards.Count)
            {
                throw new InvalidOperationException("Torn read");
            }

            _ = LayerTree.All(snapshot.Templates.First().Value.Root).Count();
            Interlocked.Increment(ref reads);
            if (r.Next(50) == 0)
            {
                Thread.Yield();
            }
        }
    }
    catch (Exception e)
    {
        readerError = e;
    }
});

// ---- Random edits, interleaved with undo/redo, checked against an independent history ----
var expectedUndo = new Stack<string>(); // fingerprints after each undoable step
var expectedRedo = new Stack<string>();
var editTimes = new List<double>();
var undoTimes = new List<double>();
var gestureUpdateTimes = new List<double>();
var kinds = new Dictionary<string, int>();
var sw = new Stopwatch();
GC.Collect();
var memoryBefore = GC.GetTotalMemory(true);

var steps = 0;
while (steps < editCount)
{
    var roll = rng.NextDouble();
    if (roll < 0.10 && doc.UndoCount > 0)
    {
        sw.Restart();
        doc.Undo();
        undoTimes.Add(sw.Elapsed.TotalMilliseconds);
        expectedRedo.Push(expectedUndo.Pop());
        Check(Fingerprint.Of(doc.Current) == (expectedUndo.Count > 0 ? expectedUndo.Peek() : initialFingerprint), $"undo at step {steps} restores the previous content");
        Count("undo");
        continue;
    }

    if (roll < 0.15 && doc.RedoCount > 0)
    {
        doc.Redo();
        expectedUndo.Push(expectedRedo.Pop());
        Check(Fingerprint.Of(doc.Current) == expectedUndo.Peek(), $"redo at step {steps} restores the undone content");
        Count("redo");
        continue;
    }

    var (label, change, isGesture) = RandomEdit(doc.Current);
    if (isGesture)
    {
        // A drag: 60 live updates (one per frame), committed as one undo step; 1 in 10 is cancelled (Esc).
        var undoBefore = doc.UndoCount;
        var start = doc.Current;
        var layerId = RandomLayer(start).Id;
        using var gesture = doc.BeginGesture(label);
        for (var frame = 0; frame < 60; frame++)
        {
            sw.Restart();
            gesture.Update(p => UpdateTemplate(p, t => t with { Root = LayerTree.Update(t.Root, layerId, l => l with { X = l.X + 0.5f, Y = l.Y + 0.25f }) }));
            gestureUpdateTimes.Add(sw.Elapsed.TotalMilliseconds);
        }

        if (rng.Next(10) == 0)
        {
            gesture.Cancel();
            Check(ReferenceEquals(doc.Current, start) && doc.UndoCount == undoBefore, "cancelled drag leaves no trace");
            Count("drag (cancelled)");
        }
        else
        {
            gesture.Commit();
            Check(doc.UndoCount == undoBefore + 1, "a 60-frame drag is exactly one undo step");
            expectedUndo.Push(Fingerprint.Of(doc.Current));
            expectedRedo.Clear();
            Count("drag");
        }

        steps++;
        continue;
    }

    var countBefore = doc.UndoCount;
    sw.Restart();
    doc.Edit(label, change);
    editTimes.Add(sw.Elapsed.TotalMilliseconds);
    if (doc.UndoCount > countBefore)
    {
        expectedUndo.Push(Fingerprint.Of(doc.Current));
        expectedRedo.Clear();
        if (label == "Edit rules text")
        {
            Check(lastChange is { CardsChanged.Count: 1, CardsAdded.Count: 0, CardsRemoved.Count: 0 }, "a one-card edit reports exactly one changed card");
        }
    }

    Count(label);
    steps++;
}

var finalProject = doc.Current;
var finalFingerprint = Fingerprint.Of(finalProject);
GC.Collect();
var memoryAfter = GC.GetTotalMemory(true);
var historyDepth = doc.UndoCount;

// ---- Undo everything: must land exactly on the starting project ----
sw.Restart();
var undone = 0;
while (doc.Undo())
{
    undone++;
}

var undoAllMs = sw.Elapsed.TotalMilliseconds;
Check(ReferenceEquals(doc.Current, initial), "undo all returns the very same starting version");
Check(Fingerprint.Of(doc.Current) == initialFingerprint, "undo all restores the starting content exactly");

// ---- Redo everything: must land exactly on the final project ----
while (doc.Redo())
{
}

Check(Fingerprint.Of(doc.Current) == finalFingerprint, "redo all restores the final content exactly");

stopReader.Cancel();
await reader;
Check(readerError is null, $"background reader never saw an inconsistent version ({readerError?.Message})");

// ---- Report ----
static double P(List<double> xs, double q) => xs.Count == 0 ? 0 : xs.Order().ElementAt(Math.Min(xs.Count - 1, (int)(q * xs.Count)));
var report = new StringBuilder();
report.AppendLine(inv, $"# Document model spike — {cardCount:N0} cards, {editCount:N0} edits (seed {seed})");
report.AppendLine();
report.AppendLine("| Measure | Median | 99th percentile | Worst |");
report.AppendLine("|---|---|---|---|");
report.AppendLine(inv, $"| Edit (incl. change detection) | {P(editTimes, .5):0.000} ms | {P(editTimes, .99):0.000} ms | {editTimes.Max():0.000} ms |");
report.AppendLine(inv, $"| Drag frame (live update) | {P(gestureUpdateTimes, .5):0.000} ms | {P(gestureUpdateTimes, .99):0.000} ms | {gestureUpdateTimes.Max():0.000} ms |");
report.AppendLine(inv, $"| Undo | {P(undoTimes, .5):0.000} ms | {P(undoTimes, .99):0.000} ms | {(undoTimes.Count > 0 ? undoTimes.Max() : 0):0.000} ms |");
report.AppendLine();
report.AppendLine(inv, $"- Undo history at the end: {historyDepth:N0} steps; undo all took {undoAllMs:0.0} ms ({undone:N0} steps)");
report.AppendLine(inv, $"- Memory for the project plus its full history: {(memoryAfter - memoryBefore) / 1024.0 / 1024.0:0.0} MB extra over the starting project ({(historyDepth > 0 ? (memoryAfter - memoryBefore) / historyDepth / 1024.0 : 0):0.0} KB per step)");
report.AppendLine(inv, $"- Background reader: {reads:N0} lock-free reads during the run, no errors: {readerError is null}");
report.AppendLine(inv, $"- Change notifications: {changeSets:N0}");
report.AppendLine(inv, $"- Edit mix: {string.Join(", ", kinds.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}"))}");
report.AppendLine();
report.AppendLine(failures.Count == 0 ? "**All checks passed.**" : $"**{failures.Count} checks failed:**\n" + string.Join('\n', failures.Distinct().Select(f => "- " + f)));
Console.WriteLine(report);
var outDir = Path.Combine(FindRepoRoot(), "spikes", "out", "document-model");
Directory.CreateDirectory(outDir);
File.WriteAllText(Path.Combine(outDir, $"report-{cardCount}.md"), report.ToString());
return failures.Count == 0 ? 0 : 1;

// ---- Random edits ----
(string Label, Func<Project, Project> Change, bool Gesture) RandomEdit(Project p)
{
    var pick = rng.Next(100);
    var card = RandomCard(p);
    return pick switch
    {
        < 30 => ("Edit rules text", q => SetValue(q, card.Id, fRules, new TextValue(Words(rng.Next(5, 40)))), false),
        < 40 => ("Rename card", q => SetValue(q, card.Id, fName, new TextValue("Renamed " + rng.Next(100000))), false),
        < 48 => ("Change cost", q => SetValue(q, card.Id, fCost, new NumberValue(rng.Next(0, 10))), false),
        < 54 => ("Change type", q => SetValue(q, card.Id, fType, new ChoiceValue(types[rng.Next(types.Length)])), false),
        < 58 => ("Bulk edit 50 cards", q => BulkSet(q, 50), false),
        < 62 => ("Add card", q => AddCard(q, null), false),
        < 65 => ("Duplicate card", q => AddCard(q, card), false),
        < 68 => ("Delete card", q => q.Cards.Count > 1 ? q with { Cards = q.Cards.Remove(card.Id) } : q, false),
        < 70 => ("Add field", q => q with { Schema = q.Schema with { Fields = q.Schema.Fields.Add(new FieldDef(new FieldId("f" + rng.Next(1_000_000)), "Extra", FieldType.Text, [])) } }, false),
        < 72 => ("Reorder fields", q => ReorderFields(q), false),
        < 80 => ("Nudge layer", q => UpdateTemplate(q, t => t with { Root = LayerTree.Update(t.Root, RandomLayer(q).Id, l => l with { X = l.X + rng.Next(-5, 6) }) }), false),
        < 84 => ("Toggle layer visibility", q => UpdateTemplate(q, t => t with { Root = LayerTree.Update(t.Root, RandomLayer(q).Id, l => l with { Visible = !l.Visible }) }), false),
        < 88 => ("Move layer to another group", q => MoveLayer(q), false),
        < 89 => ("No-op (same value)", q => q, false),
        _ => ("Drag layer", q => q, true),
    };
}

Project SetValue(Project p, CardId id, FieldId field, FieldValue value) =>
    p.Cards.TryGetValue(id, out var c) ? p with { Cards = p.Cards.SetItem(id, c with { Values = c.Values.SetItem(field, value) }) } : p;

Project BulkSet(Project p, int n)
{
    var builder = p.Cards.ToBuilder();
    var choice = new ChoiceValue(types[rng.Next(types.Length)]);
    foreach (var c in p.Cards.Values.OrderBy(_ => rng.Next()).Take(n))
    {
        builder[c.Id] = c with { Values = c.Values.SetItem(fType, choice) };
    }

    return p with { Cards = builder.ToImmutable() };
}

Project AddCard(Project p, Card? source)
{
    var id = CardId.New();
    var card = source is null
        ? new Card(id, "core", ImmutableDictionary<FieldId, FieldValue>.Empty.Add(fName, new TextValue("New card")).Add(fRules, new TextValue(Words(10))))
        : source with { Id = id };
    return p with { Cards = p.Cards.Add(id, card) };
}

Project ReorderFields(Project p)
{
    var fields = p.Schema.Fields;
    var i = rng.Next(fields.Count);
    var f = fields[i];
    return p with { Schema = p.Schema with { Fields = fields.RemoveAt(i).Insert(rng.Next(fields.Count), f) } };
}

Project MoveLayer(Project p)
{
    var template = p.Templates.First().Value;
    var groups = LayerTree.All(template.Root).Where(l => l.Kind == LayerKind.Group && l.Id != template.Root.Id).ToList();
    var leaves = LayerTree.All(template.Root).Where(l => l.Kind != LayerKind.Group).ToList();
    var leaf = leaves[rng.Next(leaves.Count)];
    var target = groups[rng.Next(groups.Count)];
    var (without, removed) = LayerTree.Remove(template.Root, leaf.Id);
    if (removed is null)
    {
        return p;
    }

    var moved = LayerTree.InsertInto(without, target.Id, removed, rng.Next(0, 5));
    return UpdateTemplate(p, t => t with { Root = moved });
}

Project UpdateTemplate(Project p, Func<Template, Template> change)
{
    var (key, template) = p.Templates.First();
    var updated = change(template);
    return ReferenceEquals(updated, template) ? p : p with { Templates = p.Templates.SetItem(key, updated) };
}

Card RandomCard(Project p) => p.Cards.Values.ElementAt(rng.Next(p.Cards.Count));

Layer RandomLayer(Project p)
{
    var all = LayerTree.All(p.Templates.First().Value.Root).Skip(1).ToList();
    return all[rng.Next(all.Count)];
}

string Words(int n)
{
    string[] vocab = ["gain", "attack", "movement", "target", "hunter", "encounter", "range", "turn", "draw", "discard", "shield", "REP", "ATK", "each", "until", "the", "of", "a"];
    return string.Join(' ', Enumerable.Range(0, n).Select(_ => vocab[rng.Next(vocab.Length)]));
}

void Count(string kind) => kinds[kind] = kinds.GetValueOrDefault(kind) + 1;

string? Arg(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

static string FindRepoRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "global.json")))
    {
        dir = dir.Parent;
    }

    return dir?.FullName ?? throw new InvalidOperationException("Run from inside the Hammock repository.");
}

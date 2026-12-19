using System.Collections.Immutable;
using Hammock.Model.Editing;
using Hammock.Model.Projects;
using Hammock.Model.Tests.Support;
using Hammock.Model.Units;

namespace Hammock.Model.Tests.Editing;

/// <summary>
/// Property tests, ported from the Phase 0 document-model spike: thousands of random edits (every kind
/// of change, several changes per edit, edits that fail half way, live gestures, cancelled gestures)
/// with undo and redo mixed in. After every step the content must match an independent record of what it
/// should be, and the reported changes must match a slow comparison of everything. At the end, undoing
/// everything must give back the very first version, and redoing everything the very last.
/// Each seed is a different, repeatable run: a failure names its seed and step.
/// </summary>
public sealed class RandomEditTests
{
    public static TheoryData<int> Seeds => [.. Enumerable.Range(1, 8)];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_edits_undo_and_redo_exactly(int seed)
    {
        var run = new Run(seed, cards: 300);
        run.Steps(1_500);

        run.UndoAllAndRedoAll();

        Assert.Empty(run.Failures);
    }

    private sealed class Run
    {
        private static readonly string[] Words = ["gain", "attack", "movement", "target", "hunter", "range", "turn", "draw", "discard", "shield", "REP", "ATK", "each", "until"];

        private readonly int _seed;
        private readonly Random _rng;
        private readonly Project _initial;
        private readonly Document _doc;
        private readonly Stack<string> _expectedUndo = new(); // content after each undoable step
        private readonly Stack<string> _expectedRedo = new();
        private int _step;

        public Run(int seed, int cards)
        {
            _seed = seed;
            _rng = new Random(seed);
            _initial = new Sample(cards).Project;
            _doc = new Document(_initial);
            _doc.Changed += (_, e) =>
            {
                var expected = Changes.ComparingEverything(e.Before, e.After);
                var reported = Changes.Describe(e.Changes);
                Check(expected == reported, $"{e.Kind} \"{e.Label}\" reported\n{reported}\nbut the change was\n{expected}");
            };
        }

        public List<string> Failures { get; } = [];

        private string Expected => _expectedUndo.Count > 0 ? _expectedUndo.Peek() : ProjectText.Of(_initial);

        public void Steps(int count)
        {
            for (_step = 0; _step < count; _step++)
            {
                var roll = _rng.NextDouble();
                if (roll < 0.10 && _doc.CanUndo)
                {
                    _doc.Undo();
                    _expectedRedo.Push(_expectedUndo.Pop());
                    Check(ProjectText.Of(_doc.Current) == Expected, "undo restores the previous content");
                }
                else if (roll < 0.15 && _doc.CanRedo)
                {
                    _doc.Redo();
                    _expectedUndo.Push(_expectedRedo.Pop());
                    Check(ProjectText.Of(_doc.Current) == Expected, "redo restores the undone content");
                }
                else if (roll < 0.22)
                {
                    Gesture();
                }
                else if (roll < 0.25)
                {
                    EditThatFails();
                }
                else
                {
                    Edit();
                }

                if (Failures.Count > 20)
                {
                    return; // enough to diagnose
                }
            }
        }

        public void UndoAllAndRedoAll()
        {
            // The run may have ended on an undo: go to the newest version first.
            while (_doc.Redo())
            {
                _expectedUndo.Push(_expectedRedo.Pop());
            }

            Check(ProjectText.Of(_doc.Current) == Expected, "redo reaches the newest content");
            var final = _doc.Current;
            var finalText = ProjectText.Of(final);
            while (_doc.Undo())
            {
            }

            Check(ReferenceEquals(_doc.Current, _initial), "undo all returns the very first version");
            Check(ProjectText.Of(_doc.Current) == ProjectText.Of(_initial), "undo all restores the first content exactly");

            while (_doc.Redo())
            {
            }

            Check(ReferenceEquals(_doc.Current, final), "redo all returns the very last version");
            Check(ProjectText.Of(_doc.Current) == finalText, "redo all restores the last content exactly");
        }

        private void Edit()
        {
            var (label, change) = RandomEdit();
            var before = _doc.Current;
            var undoBefore = _doc.UndoCount;
            var changed = _doc.Edit(label, change);
            if (changed)
            {
                _expectedUndo.Push(ProjectText.Of(_doc.Current));
                _expectedRedo.Clear();
                Check(_doc.UndoCount == undoBefore + 1 && _doc.UndoLabel == label, $"\"{label}\" is one undo step with its label");
            }
            else
            {
                Check(ReferenceEquals(before, _doc.Current) && _doc.UndoCount == undoBefore, $"\"{label}\" changed nothing and left no trace");
            }
        }

        private void EditThatFails()
        {
            var before = _doc.Current;
            var undoBefore = _doc.UndoCount;
            var (label, change) = RandomEdit();
            var breakRule = _rng.Next(2) == 0;
            try
            {
                _doc.Edit(label, tx =>
                {
                    change(tx);
                    if (breakRule && tx.Project.Cards.Count > 0 && tx.Project.Fields.FirstOrDefault(f => f.Type == FieldType.Number) is { } number)
                    {
                        tx.SetValue(RandomCard(tx.Project), number.Id, new TextValue("not a number")); // refused when the edit ends
                    }
                    else
                    {
                        throw new InvalidOperationException("Failed half way.");
                    }
                });
                Check(false, $"\"{label}\" should have failed");
            }
            catch (InvalidOperationException)
            {
            }

            Check(ReferenceEquals(before, _doc.Current) && _doc.UndoCount == undoBefore, $"a failed \"{label}\" changed nothing");
        }

        private void Gesture()
        {
            var start = _doc.Current;
            var undoBefore = _doc.UndoCount;
            using var gesture = _doc.BeginGesture("Drag");
            var frames = _rng.Next(1, 30);
            for (var frame = 0; frame < frames; frame++)
            {
                var (_, change) = RandomEdit();
                gesture.Update(change);
            }

            if (_rng.Next(5) == 0)
            {
                gesture.Cancel();
                Check(ReferenceEquals(start, _doc.Current) && _doc.UndoCount == undoBefore, "a cancelled gesture leaves no trace");
                return;
            }

            if (gesture.Commit())
            {
                Check(_doc.UndoCount == undoBefore + 1, "a committed gesture is exactly one undo step");
                _expectedUndo.Push(ProjectText.Of(_doc.Current));
                _expectedRedo.Clear();
            }
            else
            {
                Check(ReferenceEquals(start, _doc.Current) && _doc.UndoCount == undoBefore, "a gesture that changed nothing leaves no trace");
            }
        }

        private (string Label, Action<Transaction> Change) RandomEdit()
        {
            var pick = _rng.Next(100);
            return pick switch
            {
                < 25 => ("Edit a value", tx => SetRandomValue(tx, RandomCard(tx.Project))),
                < 30 => ("Clear a value", tx => tx.SetValue(RandomCard(tx.Project), RandomField(tx.Project), null)),
                < 35 => ("Bulk edit", tx =>
                {
                    var field = RandomFieldDef(tx.Project);
                    var value = RandomValue(field);
                    foreach (var id in tx.Project.Cards.Keys.OrderBy(_ => _rng.Next()).Take(20))
                    {
                        tx.SetValue(id, field.Id, value);
                    }
                }),
                < 42 => ("Add card", tx =>
                {
                    var card = Card.Create(RandomSet(tx.Project));
                    tx.AddCard(card);
                    SetRandomValue(tx, card.Id);
                }),
                < 46 => ("Duplicate card", tx =>
                {
                    var source = tx.Project.Cards[RandomCard(tx.Project)];
                    tx.AddCard(source with { Id = CardId.New() });
                }),
                < 52 => ("Delete card", tx =>
                {
                    if (tx.Project.Cards.Count > 1)
                    {
                        tx.RemoveCard(RandomCard(tx.Project));
                    }
                }),
                < 56 => ("Move card to another set", tx => tx.UpdateCard(RandomCard(tx.Project), c => c with { SetId = RandomSet(tx.Project) })),
                < 59 => ("Add field", tx => tx.AddField(FieldDef.Create("Extra " + _rng.Next(1000), (FieldType)_rng.Next(3)) with { Choices = ["A", "B"] }, _rng.Next(tx.Project.Fields.Count + 1))),
                < 62 => ("Rename field", tx => tx.UpdateField(RandomField(tx.Project), f => f with { Name = "Field " + _rng.Next(1000) })),
                < 64 => ("Delete field", tx =>
                {
                    if (tx.Project.Fields.Count > 2)
                    {
                        tx.RemoveField(RandomField(tx.Project));
                    }
                }),
                < 67 => ("Reorder fields", tx => tx.MoveField(RandomField(tx.Project), _rng.Next(tx.Project.Fields.Count))),
                < 69 => ("Turn text into choice", tx => TextToChoice(tx)),
                < 72 => ("Add set", tx => tx.AddSet(CardSet.Create("Set " + _rng.Next(1000), PhysicalSize.Cards.Bridge), _rng.Next(tx.Project.Sets.Count + 1))),
                < 75 => ("Rename set", tx => tx.UpdateSet(RandomSet(tx.Project), s => s with { Name = "Set " + _rng.Next(1000) })),
                < 77 => ("Change card size", tx => tx.UpdateSet(RandomSet(tx.Project), s => s with { CardSize = s.CardSize.Rotated })),
                < 79 => ("Reorder sets", tx => tx.MoveSet(RandomSet(tx.Project), _rng.Next(tx.Project.Sets.Count))),
                < 82 => ("Delete set", tx => DeleteSet(tx)),
                < 86 => ("Rename project", tx => tx.RenameProject("Game " + _rng.Next(5))),
                < 88 => ("No change", tx => { }),
                _ => ("Several changes", tx =>
                {
                    for (var i = _rng.Next(2, 6); i > 0; i--)
                    {
                        SetRandomValue(tx, RandomCard(tx.Project));
                    }

                    tx.RenameProject("Game " + _rng.Next(5));
                }),
            };
        }

        private void SetRandomValue(Transaction tx, CardId card)
        {
            var field = RandomFieldDef(tx.Project);
            tx.SetValue(card, field.Id, RandomValue(field));
        }

        private FieldValue RandomValue(FieldDef field) => field.Type switch
        {
            FieldType.Number => new NumberValue(_rng.Next(0, 10)),
            FieldType.Choice => new ChoiceValue(field.Choices.Count > 0 ? field.Choices[_rng.Next(field.Choices.Count)] : "A"),
            _ => new TextValue(string.Join(' ', Enumerable.Range(0, _rng.Next(1, 8)).Select(_ => Words[_rng.Next(Words.Length)]))),
        };

        private static void TextToChoice(Transaction tx)
        {
            var field = tx.Project.Fields.FirstOrDefault(f => f.Type == FieldType.Text);
            if (field is null)
            {
                return;
            }

            var choices = tx.Project.Cards.Values.Select(c => c.ValueOf(field.Id)).OfType<TextValue>().Select(t => t.Text).Distinct().Order(StringComparer.Ordinal);
            tx.UpdateField(field.Id, f => f with { Type = FieldType.Choice, Choices = [.. choices] });
            foreach (var card in tx.Project.Cards.Values.ToList())
            {
                if (card.ValueOf(field.Id) is TextValue text)
                {
                    tx.SetValue(card.Id, field.Id, new ChoiceValue(text.Text));
                }
            }
        }

        private void DeleteSet(Transaction tx)
        {
            if (tx.Project.Sets.Count < 2)
            {
                return;
            }

            var doomed = RandomSet(tx.Project);
            var heir = tx.Project.Sets.First(s => s.Id != doomed).Id;
            foreach (var card in tx.Project.Cards.Values.Where(c => c.SetId == doomed).ToList())
            {
                tx.UpdateCard(card.Id, c => c with { SetId = heir });
            }

            tx.RemoveSet(doomed);
        }

        private CardId RandomCard(Project p) => p.Cards.Keys.ElementAt(_rng.Next(p.Cards.Count));

        private FieldId RandomField(Project p) => RandomFieldDef(p).Id;

        private FieldDef RandomFieldDef(Project p) => p.Fields[_rng.Next(p.Fields.Count)];

        private SetId RandomSet(Project p) => p.Sets[_rng.Next(p.Sets.Count)].Id;

        private void Check(bool ok, string what)
        {
            if (!ok)
            {
                Failures.Add($"Seed {_seed}, step {_step}: {what}");
            }
        }
    }
}

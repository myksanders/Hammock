using Hammock.Model.Editing;

namespace Hammock.Model.Tests.Editing;

/// <summary>
/// Thousands of random edits, then everything undone and redone. Ported from the Phase 0 undo spike, now
/// against the real model and with every change set checked against what really changed.
/// </summary>
public sealed class UndoPropertyTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Undoing_every_edit_returns_each_earlier_version_exactly_and_redo_replays_them(int seed)
    {
        var s = new Sample(cards: 300);
        var doc = s.Document;
        var random = new Random(seed);
        var fingerprints = new List<string> { Sample.Fingerprint(doc.Current) };
        doc.Changed += (_, c) => AssertChangeSetIsExact(c);

        for (var i = 0; i < 1500; i++)
        {
            if (doc.Edit($"Edit {i}", t => RandomEdit(s, t, random)))
            {
                fingerprints.Add(Sample.Fingerprint(doc.Current));
            }
        }

        Assert.True(fingerprints.Count > 1000, $"Only {fingerprints.Count - 1} edits changed something.");
        Assert.Equal(fingerprints.Count - 1, doc.UndoCount);

        for (var i = fingerprints.Count - 2; i >= 0; i--)
        {
            doc.Undo();
            Assert.Equal(fingerprints[i], Sample.Fingerprint(doc.Current));
        }

        for (var i = 1; i < fingerprints.Count; i++)
        {
            doc.Redo();
            Assert.Equal(fingerprints[i], Sample.Fingerprint(doc.Current));
        }
    }

    [Fact]
    public void A_reader_on_another_thread_only_ever_sees_complete_versions()
    {
        // Every edit moves one point of cost from one card to another, so the total stays the same in every
        // complete version. A reader that saw half an edit would see a different total.
        var s = new Sample(cards: 50);
        var doc = s.Document;
        var total = Total(doc.Current, s);
        var stop = false;
        var reads = 0;
        Exception? failure = null;
        var reader = new Thread(() =>
        {
            failure = Record.Exception(() =>
            {
                while (!Volatile.Read(ref stop))
                {
                    Assert.Equal(total, Total(doc.Current, s));
                    reads++;
                }
            });
        });
        reader.Start();

        var random = new Random(7);
        for (var i = 0; i < 3000; i++)
        {
            var from = s.CardIds[random.Next(s.CardIds.Length)];
            var to = s.CardIds[random.Next(s.CardIds.Length)];
            doc.Edit("Move a point", t =>
            {
                t.SetValue(from, s.Cost.Id, new NumberValue(Cost(t.GetCard(from), s) - 1));
                t.SetValue(to, s.Cost.Id, new NumberValue(Cost(t.GetCard(to), s) + 1));
            });
        }

        Volatile.Write(ref stop, true);
        reader.Join();
        Assert.Null(failure);
        Assert.True(reads > 0);
        Assert.Equal(total, Total(doc.Current, s));
    }

    private static decimal Total(Project project, Sample s) => project.Cards.Values.Sum(c => Cost(c, s));

    private static decimal Cost(Card card, Sample s) => card.Get(s.Cost.Id) is NumberValue n ? n.Number : 0;

    private static void RandomEdit(Sample s, Transaction t, Random random)
    {
        var p = t.Project;
        var cards = p.Cards.Keys.ToList();
        var card = cards.Count > 0 ? cards[random.Next(cards.Count)] : (CardId?)null;
        switch (random.Next(10))
        {
            case 0:
                t.AddCard(Card.Create(p.Sets[random.Next(p.Sets.Count)].Id).With(s.Name.Id, new TextValue($"New {random.Next()}")));
                break;
            case 1 when card is { } id:
                t.RemoveCard(id);
                break;
            case 2:
                // Several cards in one edit, like a paste or a find-and-replace.
                foreach (var id in cards.OrderBy(_ => random.Next()).Take(random.Next(1, 20)))
                {
                    t.SetValue(id, s.Rare.Id, new YesNoValue(random.Next(2) == 0));
                }

                break;
            case 3 when card is { } id:
                t.SetValue(id, s.Keywords.Id, new MultiChoiceValue([.. s.Keywords.Choices.Where(_ => random.Next(2) == 0)]));
                break;
            case 4 when card is { } id:
                t.SetValue(id, s.Cost.Id, random.Next(5) == 0 ? new PlaceholderValue("(x)") : new NumberValue(random.Next(10)));
                break;
            case 5:
                t.MoveField(p.Schema.Fields[random.Next(p.Schema.Fields.Count)].Id, random.Next(p.Schema.Fields.Count));
                break;
            case 6:
                var field = p.Schema.Fields[random.Next(p.Schema.Fields.Count)];
                t.UpdateField(field with { Name = $"{field.Name.Split(' ')[0]} {random.Next(1000)}" });
                break;
            case 7:
                if (p.Sets.Count < 4)
                {
                    t.AddSet(CardSet.Create($"Set {random.Next()}"));
                }
                else if (card is { } moved)
                {
                    t.UpdateCard(moved, c => c with { Set = p.Sets[random.Next(p.Sets.Count)].Id });
                }

                break;
            case 8 when card is { } id:
                t.SetValue(id, s.Rules.Id, random.Next(3) == 0 ? null : new TextValue($"Rules\n{random.Next()}"));
                break;
            default:
                t.SetProjectName($"Game {random.Next(100)}");
                break;
        }
    }

    // Every card, field and set that differs between Before and After is listed, under the right heading, and
    // nothing that didn't change is listed.
    private static void AssertChangeSetIsExact(ChangeSet c)
    {
        var allCards = c.Before.Cards.Keys.Union(c.After.Cards.Keys);
        foreach (var id in allCards)
        {
            var (b, a) = (c.Before.Cards.GetValueOrDefault(id), c.After.Cards.GetValueOrDefault(id));
            Assert.Equal(b is null && a is not null, c.Cards.Added.Contains(id));
            Assert.Equal(b is not null && a is null, c.Cards.Removed.Contains(id));
            Assert.Equal(b is not null && a is not null && !b.Equals(a), c.Cards.Changed.Contains(id));
        }

        foreach (var id in c.Before.Schema.Fields.Concat(c.After.Schema.Fields).Select(f => f.Id).Distinct())
        {
            var (b, a) = (c.Before.Schema.Find(id), c.After.Schema.Find(id));
            Assert.Equal(b is not null && a is not null && !b.Equals(a), c.Fields.Changed.Contains(id));
        }

        Assert.Equal(c.Before.Name != c.After.Name, c.ProjectChanged);
        Assert.Equal(
            c.Before.Schema.Fields.Select(f => f.Id).SequenceEqual(c.After.Schema.Fields.Select(f => f.Id)),
            !c.FieldOrderChanged);
    }
}

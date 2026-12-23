namespace Hammock.Model;

// Stable identities. A card, field or set keeps its ID for life, through renames, moves and edits, so
// references, history and re-imports always find the same thing. IDs are UUID v7: they start with a timestamp,
// and within one run of Hammock each new ID is greater than the last (see Uuid7), so sorting by ID gives creation
// order: cards imported from a spreadsheet keep the sheet's row order. They are never shown to the user.

/// <summary>Time-ordered UUID v7 values, strictly increasing within the process.</summary>
internal static class Uuid7
{
    private static readonly Lock Gate = new();
    private static Guid _last;

    public static Guid Next()
    {
        var next = Guid.CreateVersion7();
        lock (Gate)
        {
            // Within one millisecond .NET's v7 IDs are random after the timestamp; step past the last one
            // instead, by adding one to the random tail (the version and variant bits are untouched).
            if (next.CompareTo(_last) <= 0)
            {
                Span<byte> bytes = stackalloc byte[16];
                _last.TryWriteBytes(bytes, bigEndian: true, out _);
                for (var i = 15; i >= 9 && ++bytes[i] == 0; i--)
                {
                }

                next = new Guid(bytes, bigEndian: true);
            }

            _last = next;
            return next;
        }
    }
}

/// <summary>The identity of a card.</summary>
public readonly record struct CardId(Guid Value) : IComparable<CardId>
{
    public static CardId New() => new(Uuid7.Next());

    public static CardId Parse(string text) => new(Guid.ParseExact(text, "N"));

    public int CompareTo(CardId other) => Value.CompareTo(other.Value);

    public static bool operator <(CardId left, CardId right) => left.CompareTo(right) < 0;

    public static bool operator >(CardId left, CardId right) => left.CompareTo(right) > 0;

    public static bool operator <=(CardId left, CardId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(CardId left, CardId right) => left.CompareTo(right) >= 0;

    /// <summary>32 lowercase hex digits, no dashes: safe as a file name.</summary>
    public override string ToString() => Value.ToString("N");
}

/// <summary>The identity of a field in the schema. Renaming a field keeps its ID, so card data stays attached.</summary>
public readonly record struct FieldId(Guid Value) : IComparable<FieldId>
{
    public static FieldId New() => new(Uuid7.Next());

    public static FieldId Parse(string text) => new(Guid.ParseExact(text, "N"));

    public int CompareTo(FieldId other) => Value.CompareTo(other.Value);

    public static bool operator <(FieldId left, FieldId right) => left.CompareTo(right) < 0;

    public static bool operator >(FieldId left, FieldId right) => left.CompareTo(right) > 0;

    public static bool operator <=(FieldId left, FieldId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(FieldId left, FieldId right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString("N");
}

/// <summary>The identity of a set (a release, expansion or deck of the game).</summary>
public readonly record struct SetId(Guid Value) : IComparable<SetId>
{
    public static SetId New() => new(Uuid7.Next());

    public static SetId Parse(string text) => new(Guid.ParseExact(text, "N"));

    public int CompareTo(SetId other) => Value.CompareTo(other.Value);

    public static bool operator <(SetId left, SetId right) => left.CompareTo(right) < 0;

    public static bool operator >(SetId left, SetId right) => left.CompareTo(right) > 0;

    public static bool operator <=(SetId left, SetId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(SetId left, SetId right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString("N");
}

/// <summary>The identity of a template: a card layout.</summary>
public readonly record struct TemplateId(Guid Value) : IComparable<TemplateId>
{
    public static TemplateId New() => new(Uuid7.Next());

    public static TemplateId Parse(string text) => new(Guid.ParseExact(text, "N"));

    public int CompareTo(TemplateId other) => Value.CompareTo(other.Value);

    public static bool operator <(TemplateId left, TemplateId right) => left.CompareTo(right) < 0;

    public static bool operator >(TemplateId left, TemplateId right) => left.CompareTo(right) > 0;

    public static bool operator <=(TemplateId left, TemplateId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(TemplateId left, TemplateId right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString("N");
}

/// <summary>The identity of a swatch: a named colour the project's templates share.</summary>
public readonly record struct SwatchId(Guid Value) : IComparable<SwatchId>
{
    public static SwatchId New() => new(Uuid7.Next());

    public static SwatchId Parse(string text) => new(Guid.ParseExact(text, "N"));

    public int CompareTo(SwatchId other) => Value.CompareTo(other.Value);

    public static bool operator <(SwatchId left, SwatchId right) => left.CompareTo(right) < 0;

    public static bool operator >(SwatchId left, SwatchId right) => left.CompareTo(right) > 0;

    public static bool operator <=(SwatchId left, SwatchId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(SwatchId left, SwatchId right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString("N");
}

/// <summary>The identity of a paragraph style: a named paragraph look the project's templates share.</summary>
public readonly record struct ParagraphStyleId(Guid Value) : IComparable<ParagraphStyleId>
{
    public static ParagraphStyleId New() => new(Uuid7.Next());

    public static ParagraphStyleId Parse(string text) => new(Guid.ParseExact(text, "N"));

    public int CompareTo(ParagraphStyleId other) => Value.CompareTo(other.Value);

    public static bool operator <(ParagraphStyleId left, ParagraphStyleId right) => left.CompareTo(right) < 0;

    public static bool operator >(ParagraphStyleId left, ParagraphStyleId right) => left.CompareTo(right) > 0;

    public static bool operator <=(ParagraphStyleId left, ParagraphStyleId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(ParagraphStyleId left, ParagraphStyleId right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString("N");
}

/// <summary>The identity of a symbol: a named picture or drawing card text shows for <c>{Name}</c>.</summary>
public readonly record struct SymbolId(Guid Value) : IComparable<SymbolId>
{
    public static SymbolId New() => new(Uuid7.Next());

    public static SymbolId Parse(string text) => new(Guid.ParseExact(text, "N"));

    public int CompareTo(SymbolId other) => Value.CompareTo(other.Value);

    public static bool operator <(SymbolId left, SymbolId right) => left.CompareTo(right) < 0;

    public static bool operator >(SymbolId left, SymbolId right) => left.CompareTo(right) > 0;

    public static bool operator <=(SymbolId left, SymbolId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(SymbolId left, SymbolId right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString("N");
}

/// <summary>The identity of a keyword in the project's glossary (ADR 0031).</summary>
public readonly record struct KeywordId(Guid Value) : IComparable<KeywordId>
{
    public static KeywordId New() => new(Uuid7.Next());

    public static KeywordId Parse(string text) => new(Guid.ParseExact(text, "N"));

    public int CompareTo(KeywordId other) => Value.CompareTo(other.Value);

    public static bool operator <(KeywordId left, KeywordId right) => left.CompareTo(right) < 0;

    public static bool operator >(KeywordId left, KeywordId right) => left.CompareTo(right) > 0;

    public static bool operator <=(KeywordId left, KeywordId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(KeywordId left, KeywordId right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString("N");
}

/// <summary>The identity of one of the project's text rules (ADR 0032).</summary>
public readonly record struct TextRuleId(Guid Value) : IComparable<TextRuleId>
{
    public static TextRuleId New() => new(Uuid7.Next());

    public static TextRuleId Parse(string text) => new(Guid.ParseExact(text, "N"));

    public int CompareTo(TextRuleId other) => Value.CompareTo(other.Value);

    public static bool operator <(TextRuleId left, TextRuleId right) => left.CompareTo(right) < 0;

    public static bool operator >(TextRuleId left, TextRuleId right) => left.CompareTo(right) > 0;

    public static bool operator <=(TextRuleId left, TextRuleId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(TextRuleId left, TextRuleId right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString("N");
}

/// <summary>The identity of a layer in a template. Variant rules refer to layers by it, so renaming a layer breaks nothing.</summary>
public readonly record struct LayerId(Guid Value) : IComparable<LayerId>
{
    public static LayerId New() => new(Uuid7.Next());

    public static LayerId Parse(string text) => new(Guid.ParseExact(text, "N"));

    public int CompareTo(LayerId other) => Value.CompareTo(other.Value);

    public static bool operator <(LayerId left, LayerId right) => left.CompareTo(right) < 0;

    public static bool operator >(LayerId left, LayerId right) => left.CompareTo(right) > 0;

    public static bool operator <=(LayerId left, LayerId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(LayerId left, LayerId right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString("N");
}

/// <summary>
/// The identity of a node in a look graph (Phase 5). Unique within its graph only: a graph copied with its layer, or
/// a group's inner graph, keeps its nodes' IDs.
/// </summary>
public readonly record struct NodeId(Guid Value) : IComparable<NodeId>
{
    public static NodeId New() => new(Uuid7.Next());

    public static NodeId Parse(string text) => new(Guid.ParseExact(text, "N"));

    public int CompareTo(NodeId other) => Value.CompareTo(other.Value);

    public static bool operator <(NodeId left, NodeId right) => left.CompareTo(right) < 0;

    public static bool operator >(NodeId left, NodeId right) => left.CompareTo(right) > 0;

    public static bool operator <=(NodeId left, NodeId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(NodeId left, NodeId right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString("N");
}

/// <summary>The identity of a print setup (Phase 4, decision U).</summary>
public readonly record struct PrintSetupId(Guid Value) : IComparable<PrintSetupId>
{
    public static PrintSetupId New() => new(Uuid7.Next());

    public static PrintSetupId Parse(string text) => new(Guid.ParseExact(text, "N"));

    public int CompareTo(PrintSetupId other) => Value.CompareTo(other.Value);

    public static bool operator <(PrintSetupId left, PrintSetupId right) => left.CompareTo(right) < 0;

    public static bool operator >(PrintSetupId left, PrintSetupId right) => left.CompareTo(right) > 0;

    public static bool operator <=(PrintSetupId left, PrintSetupId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(PrintSetupId left, PrintSetupId right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString("N");
}

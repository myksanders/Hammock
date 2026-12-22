using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests.Design;

/// <summary>Type → Create Outlines (canvas batch, step 9).</summary>
public sealed class CreateOutlinesTests
{
    private const double Reach = 2;

    private readonly Sample _s = new();
    private readonly TemplateCommands _c;
    private readonly DesignSession _d;

    public CreateOutlinesTests()
    {
        _c = new TemplateCommands(_s.Document);
        var id = _c.NewTemplate(_s.Set, "Frame");
        _d = new DesignSession(_c, id, new LayerNames("Rectangle", "Ellipse", "Art", "Group", "Path", "Clip group", "Text"));
    }

    private Template T => _d.Template;

    private LayerId Frame()
    {
        _d.Tool = DesignTool.Text;
        _d.Press(new PointD(20, 40), DragKeys.None, Reach);
        _d.DragTo(new PointD(120, 70), DragKeys.None, Reach);
        _d.Release();
        return _d.Selection.Single();
    }

    private static PathGeometry Square(double x) => new([new PathFigure(Pt(x, 0), [new LineSegment(Pt(x + 5, 0)), new LineSegment(Pt(x + 5, 5))], true)]);

    private static LengthPoint Pt(double x, double y) => new(Length.From(x, LengthUnit.Point), Length.From(y, LengthUnit.Point));

    [Fact]
    public void A_frame_becomes_a_group_of_paths_one_per_colour_keeping_its_id_name_and_place()
    {
        var id = Frame();
        var frame = (TextLayer)T.FindLayer(id)!;
        var (black, red) = (new CmykColour(0, 0, 0, 100), new CmykColour(0, 100, 100, 0));

        _d.CreateOutlines(new Dictionary<LayerId, IReadOnlyList<InkedOutline>>
        {
            [id] = [new InkedOutline(Square(0), black), new InkedOutline(Square(10), red), new InkedOutline(Square(20), black)],
        });

        var group = Assert.IsType<GroupLayer>(T.FindLayer(id));
        Assert.Equal((frame.Name, frame.Transform, false), (group.Name, group.Transform, group.IsFolder));
        Assert.Equal(2, group.Layers.Count);
        var blackPath = group.Layers.OfType<PathLayer>().Single(p => p.Fill == new SolidPaint(black));
        Assert.Equal(2, blackPath.Path.Figures.Count);
        Assert.Null(blackPath.Stroke);
        Assert.Equal("CreateOutlines", _s.Document.UndoLabel);

        _s.Document.Undo();
        Assert.IsType<TextLayer>(T.FindLayer(id));
    }

    [Fact]
    public void A_frame_whose_words_or_colour_come_from_card_data_cannot_be_outlined()
    {
        var id = Frame();
        Assert.Null(DesignSession.CannotOutline(T, id));

        _c.Bind(_d.TemplateId, id, BoundProperty.TextColour, _s.Name.Id);
        Assert.Equal(OutlineRefusal.ColourFromData, DesignSession.CannotOutline(T, id));

        _c.Bind(_d.TemplateId, id, BoundProperty.TextColour, null);
        _d.SetTextContent([new LiteralText("Cost: "), new FieldText(_s.Cost.Id)]);
        Assert.Equal(OutlineRefusal.ShowsData, DesignSession.CannotOutline(T, id));
    }
}

using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Persistence.Tests;

public sealed class PathTextTests
{
    [Theory]
    [InlineData("M0 0 L10 0 L10 10 Z")]
    [InlineData("M0 0 C1 2 3 4 5 6")]
    [InlineData("M0 0 L10 0 C12.5 0 14 2.25 14 4 Z M-1 3 L2 3")]
    [InlineData("")]
    public void Paths_read_back_as_written(string text) => Assert.Equal(text, PathText.Format(PathText.Parse(text)!));

    [Fact]
    public void A_parsed_path_has_its_figures_segments_and_closings()
    {
        var path = PathText.Parse("M0 0 L10 0 Z M1 1 C2 2 3 3 4 4")!;

        Assert.Equal(2, path.Figures.Count);
        Assert.True(path.Figures[0].Closed);
        Assert.False(path.Figures[1].Closed);
        Assert.Equal(new LineSegment(LengthPoint.Mm(10, 0)), path.Figures[0].Segments[0]);
        Assert.Equal(new CubicSegment(LengthPoint.Mm(2, 2), LengthPoint.Mm(3, 3), LengthPoint.Mm(4, 4)), path.Figures[1].Segments[0]);
        Assert.Equal(Length.Millimetre(1), path.Figures[1].Start.X);
    }

    [Theory]
    [InlineData("L10 0")]
    [InlineData("M0")]
    [InlineData("M0 0 L10")]
    [InlineData("M0 0 Q1 1 2 2")]
    [InlineData("M0 0 Lx 0")]
    [InlineData("M0 0 C1 1 2 2")]
    [InlineData("M0 0 Z Z")]
    [InlineData("M0 0 Z L1 1")]
    public void Malformed_paths_are_refused(string text) => Assert.Null(PathText.Parse(text));
}

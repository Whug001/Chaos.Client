using Chaos.Client.Rendering;
using FluentAssertions;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Tests;

public class ZoneBoundaryTests
{
    [Test]
    public void EdgesExactlyMatchBruteForceOnClippedAndOffCentreMaps()
    {
        foreach (var (width, height, cx, cy) in new[] { (64, 64, 32, 32), (64, 64, 3, 57), (17, 31, 8, 15), (7, 5, -3, 2), (9, 13, 15, -2), (1, 9, 0, 4) })
        for (var radius = 0; radius <= 45; radius++)
        {
            var boundary = ZoneBoundary.Build(cx, cy, radius, width, height);
            var expected = new HashSet<(Point, Point)>();
            var unsafeTiles = new HashSet<Point>();
            bool Safe(int x, int y) => ((long)x - cx) * (x - (long)cx) + ((long)y - cy) * (y - (long)cy) <= (long)radius * radius;
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                if (!Safe(x, y)) unsafeTiles.Add(new Point(x, y));
                if (x + 1 < width && Safe(x, y) != Safe(x + 1, y)) expected.Add((new Point(x, y), new Point(x + 1, y)));
                if (y + 1 < height && Safe(x, y) != Safe(x, y + 1)) expected.Add((new Point(x, y), new Point(x, y + 1)));
            }

            var actual = new HashSet<(Point, Point)>();
            foreach (var edge in boundary.Edges)
            {
                Safe(edge.SafeTile.X, edge.SafeTile.Y).Should().BeTrue();
                Safe(edge.UnsafeTile.X, edge.UnsafeTile.Y).Should().BeFalse();
                var a = edge.SafeTile;
                var b = edge.UnsafeTile;
                if (a.X > b.X || a.Y > b.Y) (a, b) = (b, a);
                actual.Add((a, b)).Should().BeTrue("no edge may occur twice");
                var safeCenter = Camera.TileToWorld(edge.SafeTile.X, edge.SafeTile.Y, height) + new Vector2(28, 14);
                var unsafeCenter = Camera.TileToWorld(edge.UnsafeTile.X, edge.UnsafeTile.Y, height) + new Vector2(28, 14);
                ((edge.Start + edge.End) / 2).Should().Be((safeCenter + unsafeCenter) / 2);
                Vector2.Distance(edge.Start, edge.End).Should().BeApproximately(MathF.Sqrt(28 * 28 + 14 * 14), 0.001f);
            }
            actual.SetEquals(expected).Should().BeTrue($"radius {radius}, map {width}x{height}, centre {cx},{cy}");
            boundary.UnsafeTiles.ToArray().ToHashSet().SetEquals(unsafeTiles).Should().BeTrue();
        }
    }

    [Test]
    public void ZeroRadiusIsOneDiamondOrderedAlongTheFloorCorners()
    {
        var boundary = ZoneBoundary.Build(3, 4, 0, 12, 11);
        boundary.Edges.Length.Should().Be(4);
        var origin = Camera.TileToWorld(3, 4, 11);
        boundary.Edges.ToArray().Select(e => e.Start).Should().BeEquivalentTo(new[] { origin + new Vector2(28, 0), origin + new Vector2(56, 14), origin + new Vector2(28, 28), origin + new Vector2(0, 14) });
        for (var i = 0; i < boundary.Edges.Length; i++)
            boundary.Edges[i].End.Should().Be(boundary.Edges[(i + 1) % boundary.Edges.Length].Start);
    }

    [Test]
    public void FullCoverageAndMapBorderHaveNoEdges()
    {
        ZoneBoundary.Build(5, 5, 45, 10, 10).Edges.Length.Should().Be(0);
        ZoneBoundary.Build(0, 0, 0, 1, 1).Edges.Length.Should().Be(0);
        ZoneBoundary.Build(0, 0, 0, 8, 8).Edges.Length.Should().Be(2);
    }

    [Test]
    public void InvalidDimensionsAndRadiusAreRejected()
    {
        Action radius = () => ZoneBoundary.Build(0, 0, -1, 10, 10);
        Action width = () => ZoneBoundary.Build(0, 0, 1, 0, 10);
        radius.Should().Throw<ArgumentOutOfRangeException>();
        width.Should().Throw<ArgumentOutOfRangeException>();
    }
}

using Chaos.Client.Rendering;
using FluentAssertions;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Tests;

public class ZoneRenderingGeometryTests
{
    [Test]
    public void HazeDiamondsExactlyPartitionTheFloorGridWithoutGapsOrOverlap()
    {
        const int width = 7, height = 9;
        var counts = new int[(width + height) * 28, (width + height) * 14];
        for (var ty = 0; ty < height; ty++)
        for (var tx = 0; tx < width; tx++)
        {
            var origin = Camera.TileToWorld(tx, ty, height);
            var pixels = 0;
            for (var y = 0; y < 28; y++)
            for (var x = 0; x < 56; x++)
            {
                if (!ZoneRenderer.HazePixel(x, y)) continue;
                counts[(int)origin.X + x, (int)origin.Y + y]++;
                Camera.WorldToTile(origin.X + x + 0.5f, origin.Y + y + 0.5f, height).Should().Be(new Point(tx, ty));
                pixels++;
            }
            pixels.Should().Be(28 * 28);
        }
        for (var y = 0; y < counts.GetLength(1); y++)
        for (var x = 0; x < counts.GetLength(0); x++)
        {
            var tile = Camera.WorldToTile(x + 0.5f, y + 0.5f, height);
            var expected = tile.X >= 0 && tile.X < width && tile.Y >= 0 && tile.Y < height ? 1 : 0;
            counts[x, y].Should().Be(expected);
        }
    }

    [Test]
    public void ZoneUsesTheDrawTimeFloorProjectionInBothLayoutsAndSurfaceScales()
    {
        var point = Camera.TileToWorld(8, 5, 64) + new Vector2(28, 0);
        foreach (var viewport in new[] { new Rectangle(0, 0, 640, 310), new Rectangle(0, 0, 640, 402), new Rectangle(8, 7, 620, 300) })
        foreach (var scale in new[] { 1f, 1.25f, 2f, 3f })
        {
            var camera = new Camera(viewport.Width, viewport.Height) { Position = new Vector2(123.5f, 61.75f), Offset = new Vector2(0, -40), ShakeOffset = new Vector2(0.25f, -0.5f) };
            var actual = Vector2.Transform(ZoneRenderer.Project(camera, viewport, point), Matrix.CreateScale(scale));
            var floor = Vector2.Transform(camera.WorldToScreen(point), Matrix.CreateTranslation(viewport.X, viewport.Y, 0) * Matrix.CreateScale(scale));
            actual.Should().Be(floor);
            camera.Position += new Vector2(0.25f, 0.5f);
            ZoneRenderer.Project(camera, viewport, point).Should().Be(camera.WorldToScreen(point) + viewport.Location.ToVector2());
        }
    }

    [Test]
    public void SweepsStartAndEndOnTheExactOldAndNewContoursIncludingClippedMaps()
    {
        foreach (var (cx, cy, oldRadius, newRadius) in new[] { (32, 32, 32, 20), (32, 32, 20, 0), (3, 5, 32, 10), (32, 32, 100, 10), (-3, 5, 15, 4), (3, 3, 1, 0) })
        {
            var from = ZoneBoundary.Build(cx, cy, oldRadius, 64, 64);
            var to = ZoneBoundary.Build(cx, cy, newRadius, 64, 64);
            var sweep = ZoneSweep.Build(from, to);
            foreach (var at in new[] { 0f, 1f })
            {
                var boundary = at == 0 ? from : to;
                var clipped = new List<(Vector2, Vector2)>();
                foreach (var segment in sweep.Segments)
                {
                    var a = Vector2.Lerp(segment.OldStart, segment.NewStart, at);
                    var b = Vector2.Lerp(segment.OldEnd, segment.NewEnd, at);
                    if (!ZoneSweep.ClipToMap(ref a, ref b, 64, 64)) continue;
                    clipped.Add((a, b));
                    var midpoint = (a + b) / 2;
                    boundary.Edges.ToArray().Min(e => DistanceToSegment(midpoint, e.Start, e.End)).Should().BeLessThan(0.02f,
                        $"sweep endpoint {at}, centre {cx},{cy}, radii {oldRadius}->{newRadius}");
                }
                foreach (var edge in boundary.Edges)
                    clipped.Min(e => DistanceToSegment((edge.Start + edge.End) / 2, e.Item1, e.Item2)).Should().BeLessThan(0.02f);
            }
        }
    }

    [Test]
    public void MapClippingRejectsExteriorAndBorderLinesAndKeepsOnlyInterior()
    {
        var a = ZoneSweep.GridToWorld(-2, 3, 10);
        var b = ZoneSweep.GridToWorld(12, 3, 10);
        ZoneSweep.ClipToMap(ref a, ref b, 10, 10).Should().BeTrue();
        ZoneSweep.WorldToGrid(a, 10).Should().Be(new Vector2(0, 3));
        ZoneSweep.WorldToGrid(b, 10).Should().Be(new Vector2(10, 3));
        a = ZoneSweep.GridToWorld(0, 0, 10);
        b = ZoneSweep.GridToWorld(10, 0, 10);
        ZoneSweep.ClipToMap(ref a, ref b, 10, 10).Should().BeFalse();
        a = ZoneSweep.GridToWorld(-3, 0, 10);
        b = ZoneSweep.GridToWorld(-1, 10, 10);
        ZoneSweep.ClipToMap(ref a, ref b, 10, 10).Should().BeFalse();

        // A ray intersection on x=0 rounds a few millionths of a tile into the map after projection.
        a = new Vector2(1568, 112);
        b = new Vector2(1561.3334f, 115.333336f);
        ZoneSweep.ClipToMap(ref a, ref b, 64, 64).Should().BeFalse();
    }

    [Test]
    public void HazeBoundsCoverEveryTileWhoseDiamondMeetsTheViewport_AndCropTheRest()
    {
        var boundary = ZoneBoundary.Build(32, 32, 8, 64, 64);
        var viewport = new Rectangle(0, 0, 96, 64);

        foreach (var (centreX, centreY, zoom) in new[] { (32, 32, 1f), (4, 6, 1f), (60, 58, 1f), (32, 32, 2f), (12, 40, 0.5f) })
        {
            var camera = new Camera(viewport.Width, viewport.Height)
            {
                Position = Camera.TileToWorld(centreX, centreY, 64) + new Vector2(28, 14),
                Zoom = zoom
            };
            var (minX, minY, maxX, maxY) = ZoneRenderer.VisibleHazeBounds(camera, boundary);
            minX.Should().BeGreaterThanOrEqualTo(0);
            minY.Should().BeGreaterThanOrEqualTo(0);
            maxX.Should().BeLessThan(64);
            maxY.Should().BeLessThan(64);
            var boundsArea = (maxX - minX + 1) * (maxY - minY + 1);
            boundsArea.Should().BeLessThan(64 * 64, "the haze loop must not walk the whole map");

            for (var y = 0; y < 64; y++)
            for (var x = 0; x < 64; x++)
            {
                var origin = ZoneRenderer.Project(camera, viewport, Camera.TileToWorld(x, y, 64));
                var far = origin + new Vector2(56, 28) * zoom;
                var meetsViewport = Math.Min(origin.X, far.X) < viewport.Right && Math.Max(origin.X, far.X) > viewport.Left
                                     && Math.Min(origin.Y, far.Y) < viewport.Bottom && Math.Max(origin.Y, far.Y) > viewport.Top;
                if (meetsViewport)
                    (x >= minX && x <= maxX && y >= minY && y <= maxY).Should().BeTrue(
                        $"tile {x},{y} meets the viewport at zoom {zoom} from {centreX},{centreY}");
            }
        }
    }

    [Test]
    public void UnsafeHazeCoversTheViewportWhenThePerimeterIsEntirelyOffscreen()
    {
        var zone = ZoneBoundary.Build(0, 0, 0, 64, 64);
        var camera = new Camera(64, 64) { Position = Camera.TileToWorld(32, 32, 64) + new Vector2(28, 14) };
        var unsafeTiles = zone.UnsafeTiles.ToArray().ToHashSet();
        foreach (var edge in zone.Edges)
            camera.WorldToScreen(edge.Start).Y.Should().BeLessThan(0);
        for (var y = 0; y < 64; y++)
        for (var x = 0; x < 64; x++)
        {
            var world = camera.ScreenToWorld(new Vector2(x + 0.5f, y + 0.5f));
            var tile = Camera.WorldToTile(world.X, world.Y, 64);
            unsafeTiles.Contains(tile).Should().BeTrue();
            var origin = Camera.TileToWorld(tile.X, tile.Y, 64);
            ZoneRenderer.HazePixel((int)(world.X - origin.X), (int)(world.Y - origin.Y)).Should().BeTrue();
        }
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var delta = b - a;
        var t = Math.Clamp(Vector2.Dot(p - a, delta) / delta.LengthSquared(), 0, 1);
        return Vector2.Distance(p, a + delta * t);
    }
}

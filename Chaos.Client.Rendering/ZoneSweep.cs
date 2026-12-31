using Microsoft.Xna.Framework;

namespace Chaos.Client.Rendering;

internal readonly record struct ZoneSweepSegment(Vector2 OldStart, Vector2 OldEnd, Vector2 NewStart, Vector2 NewEnd);

/// <summary>
/// Builds angular correspondence once, on announcement. Merging both contours' corner rays preserves their steps;
/// map-corner rays split exterior arcs so clipped chains cannot sweep a chord across a safe map corner.
/// </summary>
internal sealed class ZoneSweep(ZoneSweepSegment[] segments)
{
    private const float GRID_EPSILON = 0.00001f;
    public ReadOnlySpan<ZoneSweepSegment> Segments => segments;

    public static ZoneSweep Build(ZoneBoundary from, ZoneBoundary to)
    {
        var center = Camera.TileToWorld(to.CenterX, to.CenterY, to.Height) + new Vector2(28, 14);
        var angles = new SortedSet<double> { 0, Math.PI / 2, Math.PI, Math.PI * 1.5 };
        AddContour(from);
        AddContour(to);
        AddPoint(GridToWorld(0, 0, to.Height));
        AddPoint(GridToWorld(to.Width, 0, to.Height));
        AddPoint(GridToWorld(0, to.Height, to.Height));
        AddPoint(GridToWorld(to.Width, to.Height, to.Height));
        var rays = angles.ToArray();
        var result = new ZoneSweepSegment[rays.Length];
        for (var i = 0; i < rays.Length; i++)
        {
            var next = (i + 1) % rays.Length;
            result[i] = new ZoneSweepSegment(AtRadius(rays[i], from.Radius), AtRadius(rays[next], from.Radius),
                AtRadius(rays[i], to.Radius), AtRadius(rays[next], to.Radius));
        }
        return new ZoneSweep(result);

        void AddContour(ZoneBoundary boundary)
        {
            foreach (var edge in boundary.Edges)
            {
                AddPoint(edge.Start);
                AddPoint(edge.End);
            }
        }

        void AddPoint(Vector2 point)
        {
            var delta = point - center;
            var u = (delta.X / 28.0 + delta.Y / 14.0) / 2;
            var v = (delta.Y / 14.0 - delta.X / 28.0) / 2;
            var angle = Math.Atan2(v, u);
            angles.Add(angle < 0 ? angle + Math.Tau : angle);
        }

        Vector2 AtRadius(double angle, int radius)
        {
            var dx = Math.Cos(angle);
            var dy = Math.Sin(angle);
            double low = 0, high = (radius + 1.0) / Math.Max(Math.Abs(dx), Math.Abs(dy));
            // Membership along a ray from the safe centre is monotonic. This is independent of map clipping,
            // so even an old radius covering the entire map can visibly sweep into it.
            for (var i = 0; i < 52; i++)
            {
                var mid = (low + high) / 2;
                var x = Math.Abs((long)Math.Floor(0.5 + dx * mid));
                var y = Math.Abs((long)Math.Floor(0.5 + dy * mid));
                if (x <= radius && y <= radius && x * x <= (long)radius * radius - y * y) low = mid;
                else high = mid;
            }
            return center + new Vector2((float)((dx - dy) * low * 28), (float)((dx + dy) * low * 14));
        }
    }

    internal static Vector2 GridToWorld(float x, float y, int height) => new((height + x - y) * 28, (x + y) * 14);

    internal static Vector2 WorldToGrid(Vector2 world, int height)
    {
        var x = world.X / 28 - height;
        var y = world.Y / 14;
        return new Vector2((x + y) / 2, (y - x) / 2);
    }

    internal static bool ClipToMap(ref Vector2 a, ref Vector2 b, int width, int height)
    {
        var start = WorldToGrid(a, height);
        var end = WorldToGrid(b, height);
        var delta = end - start;
        float low = 0, high = 1;
        if (!ClipAxis(start.X, delta.X, width, ref low, ref high) || !ClipAxis(start.Y, delta.Y, height, ref low, ref high)) return false;
        var midpoint = start + delta * ((low + high) / 2);
        // Projected ray endpoints can land a few float ULPs inside a border. They are still map-border edges,
        // not a damage perimeter; tolerate less than 0.001 world pixel rather than drawing a phantom wall.
        if (midpoint.X <= GRID_EPSILON || midpoint.X >= width - GRID_EPSILON
            || midpoint.Y <= GRID_EPSILON || midpoint.Y >= height - GRID_EPSILON) return false;
        var original = a;
        a = Vector2.Lerp(original, b, low);
        b = Vector2.Lerp(original, b, high);
        return Vector2.DistanceSquared(a, b) > 0.0001f;
    }

    private static bool ClipAxis(float start, float delta, int limit, ref float low, ref float high)
    {
        if (MathF.Abs(delta) < 0.000001f) return start >= 0 && start <= limit;
        var first = -start / delta;
        var last = (limit - start) / delta;
        if (first > last) (first, last) = (last, first);
        low = Math.Max(low, first);
        high = Math.Min(high, last);
        return high > low;
    }
}

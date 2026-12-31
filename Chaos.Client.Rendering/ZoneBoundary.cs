using Microsoft.Xna.Framework;

namespace Chaos.Client.Rendering;

/// <summary>A directed ground edge, clockwise around safe tiles. Map-border edges are never included.</summary>
public readonly record struct ZoneEdge(Vector2 Start, Vector2 End, Point SafeTile, Point UnsafeTile);

/// <summary>Immutable CPU geometry for one whole-tile disk, using the floor's 28 by 14 lattice.</summary>
public sealed class ZoneBoundary
{
    private readonly ZoneEdge[] EdgeData;
    private readonly Point[] UnsafeData;
    public int CenterX { get; }
    public int CenterY { get; }
    public int Radius { get; }
    public int Width { get; }
    public int Height { get; }
    public ReadOnlySpan<ZoneEdge> Edges => EdgeData;
    public ReadOnlySpan<Point> UnsafeTiles => UnsafeData;

    private ZoneBoundary(int cx, int cy, int radius, int width, int height, ZoneEdge[] edges, Point[] unsafeTiles)
    {
        CenterX = cx;
        CenterY = cy;
        Radius = radius;
        Width = width;
        Height = height;
        EdgeData = edges;
        UnsafeData = unsafeTiles;
    }

    public static bool Contains(int x, int y, int cx, int cy, int radius)
    {
        var dx = Math.Abs((long)x - cx);
        var dy = Math.Abs((long)y - cy);
        // Check each axis first, then subtract, so even int extrema cannot overflow the squared sum.
        return radius >= 0 && dx <= radius && dy <= radius && dx * dx <= (long)radius * radius - dy * dy;
    }

    /// <summary>Tiles without ground, as <paramref name="hasGround" /> tells them, count as lying beyond the map's border.</summary>
    public static ZoneBoundary Build(int cx, int cy, int radius, int width, int height, Func<int, int, bool>? hasGround = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var edges = new List<ZoneEdge>();
        var unsafeTiles = new List<Point>();

        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            if (hasGround is not null && !hasGround(x, y))
                continue;

            if (!Contains(x, y, cx, cy, radius))
            {
                unsafeTiles.Add(new Point(x, y));
                continue;
            }

            var origin = Camera.TileToWorld(x, y, height);
            var top = origin + new Vector2(28, 0);
            var right = origin + new Vector2(56, 14);
            var bottom = origin + new Vector2(28, 28);
            var left = origin + new Vector2(0, 14);
            Add(x, y - 1, top, right);
            Add(x + 1, y, right, bottom);
            Add(x, y + 1, bottom, left);
            Add(x - 1, y, left, top);

            void Add(int nx, int ny, Vector2 a, Vector2 b)
            {
                if (nx >= 0 && nx < width && ny >= 0 && ny < height && !Contains(nx, ny, cx, cy, radius)
                    && (hasGround is null || hasGround(nx, ny)))
                    edges.Add(new ZoneEdge(a, b, new Point(x, y), new Point(nx, ny)));
            }
        }

        // Follow open chains from their map-border endpoint first, then any closed contour.
        // A clipped circle may have several chains; their order is deterministic.
        var starts = new Dictionary<Vector2, int>();
        var ends = new HashSet<Vector2>();
        for (var i = 0; i < edges.Count; i++)
        {
            starts.Add(edges[i].Start, i);
            ends.Add(edges[i].End);
        }
        var ordered = new List<ZoneEdge>(edges.Count);
        var visited = new bool[edges.Count];
        for (var i = 0; i < edges.Count; i++)
            if (!ends.Contains(edges[i].Start)) Follow(i);
        for (var i = 0; i < edges.Count; i++) Follow(i);

        void Follow(int i)
        {
            while (!visited[i])
            {
                visited[i] = true;
                var edge = edges[i];
                ordered.Add(edge);
                if (!starts.TryGetValue(edge.End, out i)) break;
            }
        }

        return new ZoneBoundary(cx, cy, radius, width, height, ordered.ToArray(), unsafeTiles.ToArray());
    }
}

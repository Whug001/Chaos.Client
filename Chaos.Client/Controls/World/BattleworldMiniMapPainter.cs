#region
using Microsoft.Xna.Framework;
#endregion

namespace Chaos.Client.Controls.World;

/// <summary>The safe zone as the mini-map shows it, in tiles.</summary>
public readonly record struct MiniMapZone(int CenterX, int CenterY, int Radius, int? NextRadius);

/// <summary>
///     Where the mini-map belongs: the open ground it shows, and for someone in a room off it, how the room's tiles relate
///     to that ground.
/// </summary>
public sealed record MiniMapPlace(int Width, int Height, bool Inside, Point Door, Point Exit)
{
    /// <summary>The room is too dark to see far.</summary>
    public bool Dark { get; init; }

    /// <summary>The player's own mark: in a room it stays at the house's door.</summary>
    public Point Player(Point tile) => Inside ? Door : tile;

    /// <summary>The zone as it lies on the open ground; a room is shown it shifted by the way through its door.</summary>
    public MiniMapZone Zone(MiniMapZone zone)
        => Inside ? zone with { CenterX = zone.CenterX - Exit.X + Door.X, CenterY = zone.CenterY - Exit.Y + Door.Y } : zone;

    /// <summary>The part of a map's tile colours that is open ground.</summary>
    public Color[] Crop(IReadOnlyList<Color> tiles, int mapWidth)
    {
        var cropped = new Color[Width * Height];

        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
                cropped[y * Width + x] = tiles[y * mapWidth + x];

        return cropped;
    }
}

/// <summary>
///     The whole match map shrunk into a diamond, turned the way the world is drawn so that up on the map is up on the
///     screen. Pure pixels: the ground is painted once per map, the safe zone over it whenever a border moves.
/// </summary>
public sealed class BattleworldMiniMapPainter
{
    public const int WIDTH = 180;
    public const int HEIGHT = 92;
    private const int PADDING = 2;
    private const int SAMPLES = 3;

    public static readonly Color FrameColor = new(190, 150, 70);
    public static readonly Color BorderColor = new(120, 190, 255);
    public static readonly Color NextBorderColor = Color.White;
    private static readonly Color UnsafeColor = new(40, 70, 190);

    private readonly int MapWidth;
    private readonly int MapHeight;
    private readonly float Scale;
    private readonly Vector2 Origin;
    private readonly Color[] Ground = new Color[WIDTH * HEIGHT];

    public BattleworldMiniMapPainter(int mapWidth, int mapHeight, IReadOnlyList<Color> tiles)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(mapWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(mapHeight);
        ArgumentOutOfRangeException.ThrowIfNotEqual(tiles.Count, mapWidth * mapHeight);
        MapWidth = mapWidth;
        MapHeight = mapHeight;
        //tile (x, y) sits at (x - y, (x + y) / 2): a map is width + height wide and half that high
        float span = mapWidth + mapHeight;
        Scale = Math.Min((WIDTH - PADDING * 2) / span, (HEIGHT - PADDING * 2) / (span / 2));
        Origin = new Vector2((WIDTH - span * Scale) / 2 + mapHeight * Scale, (HEIGHT - span / 2 * Scale) / 2);

        for (var y = 0; y < HEIGHT; y++)
            for (var x = 0; x < WIDTH; x++)
                if (IsInside(x, y))
                    Ground[y * WIDTH + x] = IsInside(x - 1, y) && IsInside(x + 1, y) && IsInside(x, y - 1) && IsInside(x, y + 1)
                        ? Sample(tiles, x, y)
                        : FrameColor;
    }

    /// <summary>Where the middle of a tile lands, in pixels from the map's top left.</summary>
    public Vector2 Project(int tileX, int tileY)
        => Origin + new Vector2(tileX - tileY, (tileX + tileY + 1) / 2f) * Scale;

    /// <summary>The ground with the safe zone over it: everything outside is blue, the borders are one-pixel lines.</summary>
    public Color[] Paint(MiniMapZone? zone)
    {
        var pixels = (Color[])Ground.Clone();

        if (zone is not { } shown)
            return pixels;

        for (var y = 0; y < HEIGHT; y++)
            for (var x = 0; x < WIDTH; x++)
            {
                var index = y * WIDTH + x;

                if (pixels[index].A == 0 || pixels[index] == FrameColor)
                    continue;

                if (!IsWithin(x, y, shown, shown.Radius))
                    pixels[index] = Color.Lerp(pixels[index], UnsafeColor, 0.6f);
                else if (IsEdge(x, y, shown, shown.Radius))
                    pixels[index] = BorderColor;
                else if (shown.NextRadius is { } next && IsWithin(x, y, shown, next) && IsEdge(x, y, shown, next))
                    pixels[index] = NextBorderColor;
            }

        return pixels;
    }

    private bool IsEdge(int x, int y, MiniMapZone zone, int radius)
        => !IsWithin(x - 1, y, zone, radius) || !IsWithin(x + 1, y, zone, radius)
            || !IsWithin(x, y - 1, zone, radius) || !IsWithin(x, y + 1, zone, radius);

    private bool IsWithin(int x, int y, MiniMapZone zone, int radius)
    {
        var tile = Unproject(x + 0.5f, y + 0.5f);
        var dx = tile.X - 0.5f - zone.CenterX;
        var dy = tile.Y - 0.5f - zone.CenterY;

        return dx * dx + dy * dy <= (radius + 0.5f) * (radius + 0.5f);
    }

    private bool IsInside(int x, int y)
    {
        var tile = Unproject(x + 0.5f, y + 0.5f);

        return tile.X >= 0 && tile.Y >= 0 && tile.X < MapWidth && tile.Y < MapHeight;
    }

    private Vector2 Unproject(float x, float y)
    {
        var isoX = (x - Origin.X) / Scale;
        var isoY = (y - Origin.Y) / Scale;

        return new Vector2(isoY + isoX / 2, isoY - isoX / 2);
    }

    //a pixel covers about two tiles: averaging a few points keeps thin walls from dropping out
    private Color Sample(IReadOnlyList<Color> tiles, int x, int y)
    {
        var sum = Vector3.Zero;
        var count = 0;

        for (var row = 0; row < SAMPLES; row++)
            for (var column = 0; column < SAMPLES; column++)
            {
                var tile = Unproject(x + (column + 0.5f) / SAMPLES, y + (row + 0.5f) / SAMPLES);
                var tileX = (int)MathF.Floor(tile.X);
                var tileY = (int)MathF.Floor(tile.Y);

                if (tileX < 0 || tileY < 0 || tileX >= MapWidth || tileY >= MapHeight)
                    continue;

                sum += tiles[tileY * MapWidth + tileX].ToVector3();
                count++;
            }

        return count == 0 ? Color.Black : new Color(sum / count);
    }
}

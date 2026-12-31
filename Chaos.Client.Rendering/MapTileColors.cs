using Chaos.Client.Data;
using DALib.Data;
using DALib.Definitions;
using DALib.Drawing;
using DALib.Extensions;
using Microsoft.Xna.Framework;
using SkiaSharp;

namespace Chaos.Client.Rendering;

/// <summary>
///     One colour per map tile, averaged from the tile's own art: what the map looks like from very far away. Tiles that
///     block the way are lightened, because wall art averages out nearly as dark as grass.
/// </summary>
public static class MapTileColors
{
    //leaves and tufts of grass do not hide all of the ground around them
    private const float FOREGROUND_SHARE = 0.75f;
    private const float WALL_LIGHT = 1.9f;

    /// <summary>Row-major colours of the whole map; a tile without a floor is transparent.</summary>
    public static Color[] Build(MapFile map)
    {
        var floors = new Dictionary<int, Color?>();
        var objects = new Dictionary<int, Color?>();
        var colors = new Color[map.Width * map.Height];

        for (var y = 0; y < map.Height; y++)
            for (var x = 0; x < map.Width; x++)
            {
                var tile = map.Tiles[x, y];
                var floor = Lookup(floors, tile.Background, Floor);
                var left = tile.LeftForeground.IsRenderedTileIndex() ? Lookup(objects, tile.LeftForeground, Object) : null;
                var right = tile.RightForeground.IsRenderedTileIndex() ? Lookup(objects, tile.RightForeground, Object) : null;
                var standing = left is { } a && right is { } b ? Color.Lerp(a, b, 0.5f) : left ?? right;

                colors[y * map.Width + x] = standing is { } top
                    ? IsWall(tile.LeftForeground) || IsWall(tile.RightForeground) ? Lighten(top)
                    : floor is { } under ? Color.Lerp(under, top, FOREGROUND_SHARE) : top
                    : floor ?? Color.Transparent;
            }

        return colors;
    }

    private static bool IsWall(int id)
        => id > 0 && id <= DataContext.Tiles.SotpData.Length && (DataContext.Tiles.SotpData[id - 1] & TileFlags.Wall) != 0;

    private static Color Lighten(Color color)
        => new((int)Math.Min(255, color.R * WALL_LIGHT), (int)Math.Min(255, color.G * WALL_LIGHT), (int)Math.Min(255, color.B * WALL_LIGHT));

    private static Color? Lookup(Dictionary<int, Color?> cache, int id, Func<int, Color?> average)
    {
        if (!cache.TryGetValue(id, out var color))
            cache.Add(id, color = average(id));

        return color;
    }

    private static Color? Floor(int id)
    {
        if (DataContext.Tiles.GetBackgroundTile(id) is not { } tile)
            return null;

        using var image = Graphics.RenderTile(tile.Entity, tile.Palette);

        return Average(image);
    }

    private static Color? Object(int id)
    {
        if (DataContext.Tiles.GetForegroundTile(id) is not { } tile)
            return null;

        using var image = Graphics.RenderImage(tile.Entity.Decompress(), tile.Palette);

        return Average(image);
    }

    private static Color? Average(SKImage image)
    {
        using var bitmap = SKBitmap.FromImage(image);
        long red = 0, green = 0, blue = 0, count = 0;

        foreach (var pixel in bitmap.Pixels)
        {
            if (pixel.Alpha < 128)
                continue;

            red += pixel.Red;
            green += pixel.Green;
            blue += pixel.Blue;
            count++;
        }

        return count == 0 ? null : new Color((int)(red / count), (int)(green / count), (int)(blue / count));
    }
}

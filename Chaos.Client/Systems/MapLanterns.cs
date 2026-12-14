#region
using DALib.Data;
using Microsoft.Xna.Framework;
#endregion

namespace Chaos.Client.Systems;

/// <summary>One lantern found on a map: the tile its light is centred on, and how many tiles that light reaches.</summary>
public readonly record struct MapLantern(Vector2 At, int RadiusTiles);

/// <summary>
///     Wall lanterns drawn into the map itself. Each lantern is two foreground pieces, on one tile or on neighbouring tiles; where a
///     map has both halves together, the lantern lights the floor around it on a dark map the way a player's lantern
///     does, only wider.
/// </summary>
public static class MapLanterns
{
    /// <summary>How far a Veltain wall lantern's light reaches, in tiles. A player's large lantern reaches 5.</summary>
    public const int VELTAIN_RADIUS = 9;

    /// <summary>How far the Desert Pyramid torch's light reaches, in tiles. It stands on one tile and lights from there.</summary>
    public const int PYRAMID_TORCH_RADIUS = 6;

    /// <summary>
    ///     The foreground pairs that make one lantern, by tile id, with the radius each one lights. Either half can sit to the east, south, west or north
    ///     of the other: a lantern on a north wall is two pieces side by side, one on a west wall is two pieces stacked. A standing lantern has both on one tile, first in the left slot.
    /// </summary>
    private static readonly (short First, short Second, int Radius)[] Pairs =
    [
        (17149, 17150, VELTAIN_RADIUS),
        (17157, 17158, VELTAIN_RADIUS),
        (17163, 17164, VELTAIN_RADIUS),
        (17171, 17172, VELTAIN_RADIUS),
        (2071, 2072, VELTAIN_RADIUS),
        (2074, 2075, VELTAIN_RADIUS),
        (2077, 2078, VELTAIN_RADIUS),
        (2080, 2081, VELTAIN_RADIUS),
        (2083, 2084, VELTAIN_RADIUS),
        (2086, 2087, VELTAIN_RADIUS),
        (2089, 2090, VELTAIN_RADIUS),
        (2092, 2093, VELTAIN_RADIUS),
        (2095, 2096, VELTAIN_RADIUS),
        (2098, 2099, VELTAIN_RADIUS),
        (2101, 2102, VELTAIN_RADIUS),
        (2104, 2105, VELTAIN_RADIUS),
        (2107, 2108, VELTAIN_RADIUS),
        (2110, 2111, VELTAIN_RADIUS),
        (2113, 2114, VELTAIN_RADIUS),
        (2116, 2117, VELTAIN_RADIUS),
        (15059, 15060, PYRAMID_TORCH_RADIUS)
    ];

    private static readonly (int Dx, int Dy)[] Neighbours = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    /// <summary>
    ///     Every lantern on the map, as the tile its light is centred on (halfway between its two pieces, half a tile
    ///     out from the wall into the room for a wall lantern) and the radius that light reaches.
    /// </summary>
    public static MapLantern[] Find(MapFile mapFile)
    {
        var found = new List<MapLantern>();

        for (var y = 0; y < mapFile.Height; y++)
            for (var x = 0; x < mapFile.Width; x++)
            {
                var tile = mapFile.Tiles[x, y];

                //a standing lantern has both halves on one tile, first on the left and second on the right, and lights
                //from where it stands
                if (FindStanding(tile.LeftForeground, tile.RightForeground) is { } standing)
                {
                    found.Add(new MapLantern(new Vector2(x, y), standing));

                    continue;
                }

                //the left slot holds north-wall pieces (the room is to the south), the right slot west-wall pieces
                //(the room is to the east). Both halves of a lantern are always in the same slot
                if (FindPair(mapFile, x, y, tile.LeftForeground, left: true) is { } north)
                    found.Add(north with { At = north.At + new Vector2(0f, 0.5f) });

                if (FindPair(mapFile, x, y, tile.RightForeground, left: false) is { } west)
                    found.Add(west with { At = west.At + new Vector2(0.5f, 0f) });
            }

        return found.ToArray();
    }

    /// <summary>The radius of a standing lantern whose two halves are both on this tile, or null when they are not a pair.</summary>
    private static int? FindStanding(short left, short right)
    {
        foreach ((var first, var second, var radius) in Pairs)
            if ((left == first) && (right == second))
                return radius;

        return null;
    }

    /// <summary>
    ///     The lantern whose first half is at (x, y) in the given slot, midpoint between the halves and at its radius, or null when the piece there is not a first half
    ///     or its second half is missing. Only first halves are matched, so a lantern is never counted twice.
    /// </summary>
    private static MapLantern? FindPair(MapFile mapFile, int x, int y, short id, bool left)
    {
        foreach ((var first, var second, var radius) in Pairs)
        {
            if (id != first)
                continue;

            foreach ((var dx, var dy) in Neighbours)
            {
                var nx = x + dx;
                var ny = y + dy;

                if ((nx < 0) || (ny < 0) || (nx >= mapFile.Width) || (ny >= mapFile.Height))
                    continue;

                var neighbour = mapFile.Tiles[nx, ny];

                if ((left ? neighbour.LeftForeground : neighbour.RightForeground) == second)
                    return new MapLantern(new Vector2(x + (dx / 2f), y + (dy / 2f)), radius);
            }
        }

        return null;
    }
}

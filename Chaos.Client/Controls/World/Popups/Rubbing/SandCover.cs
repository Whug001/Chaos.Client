using Microsoft.Xna.Framework;

namespace Chaos.Client.Controls.World.Popups.Rubbing;

/// <summary>
///     The sand over a rubbing slab: a per-pixel mask that starts fully covered and is cleared by disc-shaped brush
///     strokes, plus a seeded grain value per pixel so the same seed always lays the same sand. Pure, no graphics.
/// </summary>
public sealed class SandCover
{
    private readonly bool[] Cleared;
    private readonly int Seed;
    private int ClearedCount;

    public int Width { get; }
    public int Height { get; }

    /// <summary>The cleared share of the slab, 0 (whole) to 1 (bare).</summary>
    public float ClearedFraction => (Width * Height) == 0 ? 0f : ClearedCount / (float)(Width * Height);

    /// <summary>Bumped whenever a brush clears new pixels, so a drawn copy knows to refresh.</summary>
    public int Version { get; private set; }

    public SandCover(int width, int height, int seed)
    {
        Width = Math.Max(0, width);
        Height = Math.Max(0, height);
        Seed = seed;
        Cleared = new bool[Width * Height];
    }

    /// <summary>Clears every pixel within <paramref name="radius" /> of <paramref name="at" />, clipped to the slab.</summary>
    public void Brush(Point at, int radius)
    {
        var changed = false;
        var r2 = radius * radius;

        for (var y = Math.Max(0, at.Y - radius); y <= Math.Min(Height - 1, at.Y + radius); y++)
        {
            for (var x = Math.Max(0, at.X - radius); x <= Math.Min(Width - 1, at.X + radius); x++)
            {
                var dx = x - at.X;
                var dy = y - at.Y;

                if (((dx * dx) + (dy * dy)) > r2)
                    continue;

                var i = (y * Width) + x;

                if (Cleared[i])
                    continue;

                Cleared[i] = true;
                ClearedCount++;
                changed = true;
            }
        }

        if (changed)
            Version++;
    }

    /// <summary>True when the pixel has been brushed bare. Outside the slab is never cleared.</summary>
    public bool IsCleared(int x, int y) => (x >= 0) && (y >= 0) && (x < Width) && (y < Height) && Cleared[(y * Width) + x];

    /// <summary>A repeatable 0-255 grain value for the pixel, from the seed alone.</summary>
    public byte Grain(int x, int y)
    {
        unchecked
        {
            var h = (uint)Seed;
            h ^= (uint)x * 0x9E3779B1u;
            h = (h << 13) | (h >> 19);
            h ^= (uint)y * 0x85EBCA77u;
            h *= 0xC2B2AE3Du;
            h ^= h >> 15;
            h *= 0x27D4EB2Fu;
            h ^= h >> 13;

            return (byte)(h & 0xFF);
        }
    }
}

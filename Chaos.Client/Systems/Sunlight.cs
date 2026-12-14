#region
using Chaos.Geometry.Abstractions.Definitions;
#endregion

namespace Chaos.Client.Systems;

/// <summary>
///     Finds the reflected-sunlight light sources on a Desert Pyramid puzzle floor: beam tiles, lit mirrors, the lit sun disc,
///     the sun shaft and the safe-step trail. Pure: callers pass in the active tile effects and the creatures on the map.
/// </summary>
public static class Sunlight
{
    /// <summary>The effect ids of the two beam tile effects.</summary>
    public const int BEAM_EFFECT_A = 515;

    public const int BEAM_EFFECT_B = 516;

    /// <summary>The effect id of the sun shaft.</summary>
    public const int SHAFT_EFFECT = 517;

    /// <summary>The effect id of a safe step.</summary>
    public const int SAFE_STEP_EFFECT = 520;

    /// <summary>
    ///     The mirror merchant's sprite. <c>WorldEntity.SpriteId</c> holds the raw sprite: the networking converter subtracts the
    ///     creature offset (16384) before the client sees it, so it is 1532, not 1532 + 16384.
    /// </summary>
    public const ushort MIRROR_SPRITE = 1532;

    /// <summary>The sun disc's sprite, with the same offset handling as <see cref="MIRROR_SPRITE" />.</summary>
    public const ushort DISC_SPRITE = 1534;

    /// <summary>How far a beam, lit mirror, lit disc or sun shaft lights, in tiles.</summary>
    public const int BRIGHT_RADIUS = 3;

    /// <summary>How far a safe step lights, in tiles.</summary>
    public const int SAFE_STEP_RADIUS = 1;

    /// <summary>The light sources the given effects and creatures produce, as tile and radius.</summary>
    public static List<(int X, int Y, int Radius)> Find(
        IEnumerable<(int EffectId, int X, int Y)> effects,
        IEnumerable<(ushort Sprite, Direction Facing, int X, int Y)> creatures)
    {
        var found = new List<(int X, int Y, int Radius)>();
        var beams = new HashSet<(int X, int Y)>();
        var seen = new HashSet<(int X, int Y, int Radius)>();

        foreach (var (effectId, x, y) in effects)
            switch (effectId)
            {
                case BEAM_EFFECT_A or BEAM_EFFECT_B:
                    beams.Add((x, y));
                    AddOnce(found, seen, x, y, BRIGHT_RADIUS);

                    break;
                case SHAFT_EFFECT:
                    AddOnce(found, seen, x, y, BRIGHT_RADIUS);

                    break;
                case SAFE_STEP_EFFECT:
                    AddOnce(found, seen, x, y, SAFE_STEP_RADIUS);

                    break;
            }

        foreach (var (sprite, facing, x, y) in creatures)
        {
            if (sprite == MIRROR_SPRITE)
            {
                if (beams.Contains((x + 1, y)) || beams.Contains((x - 1, y)) || beams.Contains((x, y + 1)) || beams.Contains((x, y - 1)))
                    AddOnce(found, seen, x, y, BRIGHT_RADIUS);
            } else if ((sprite == DISC_SPRITE) && (facing == Direction.Right))
                AddOnce(found, seen, x, y, BRIGHT_RADIUS);
        }

        return found;
    }

    //one source per tile and radius: two beam effects on a tile, or a mirror touching two beams, must not stack
    private static void AddOnce(List<(int X, int Y, int Radius)> found, HashSet<(int X, int Y, int Radius)> seen, int x, int y, int radius)
    {
        if (seen.Add((x, y, radius)))
            found.Add((x, y, radius));
    }
}

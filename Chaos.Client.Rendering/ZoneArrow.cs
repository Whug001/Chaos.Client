using Microsoft.Xna.Framework;

namespace Chaos.Client.Rendering;

/// <summary>How dangerous the viewer's own tile is, by the zone's own whole-tile disk rule.</summary>
public enum ZoneArrowDanger
{
    /// <summary>Inside the announced next border too (or no next border is announced).</summary>
    Safe,

    /// <summary>Inside the current border, but outside the announced next one.</summary>
    NextBorder,

    /// <summary>Outside the current border.</summary>
    Outside
}

/// <summary>
///     Graphics-free state for the arrow at the top centre of the world view, pointing from the viewer's own
///     character to the centre of the safe zone. The angle is a screen angle (0 = right, growing clockwise, since
///     screen y grows downward) derived from the tile offset through the camera's own isometric tile math, so it
///     points exactly where the centre lies on screen. Callers feed the player's smooth (walking) tile position for
///     the angle and mark distance, and the player's whole tile for the danger colour. Nothing here allocates.
/// </summary>
public sealed class ZoneArrow
{
    /// <summary>Within this many tiles of the centre the mark replaces the arrow.</summary>
    public const float MARK_ENTER_DISTANCE = 1.5f;

    /// <summary>Once shown, the mark stays until the centre is farther than this, so the edge cannot flicker.</summary>
    public const float MARK_EXIT_DISTANCE = 2.5f;

    /// <summary>
    ///     Exponential turn time constant in seconds: a turn is about 95% done after 0.15 s (three constants) and
    ///     never overshoots, however long the frame was.
    /// </summary>
    public const float TURN_TIME_CONSTANT_SECONDS = 0.05f;

    /// <summary>Drawn arrow size in pixels; pre-drawn frames are this square, whatever the angle.</summary>
    public const int SIZE_PIXELS = 30;

    /// <summary>Pixels between the world view's top edge and the arrow's top edge.</summary>
    public const int TOP_MARGIN_PIXELS = 4;

    /// <summary>Pre-drawn arrow frames around the circle.</summary>
    public const int DIRECTION_COUNT = 32;

    public bool HasAngle { get; private set; }

    /// <summary>Screen angle, wrapped to (-pi, pi]. Meaningful only when <see cref="HasAngle" />.</summary>
    public float AngleRadians { get; private set; }

    /// <summary>True while the round centre mark shows instead of the arrow.</summary>
    public bool AtCentre { get; private set; }

    public ZoneArrowDanger Danger { get; private set; }

    /// <summary>The pre-drawn frame nearest <see cref="AngleRadians" />: 0 points right, counts clockwise.</summary>
    public int DirectionIndex
    {
        get
        {
            var index = (int)MathF.Round(AngleRadians / MathF.Tau * DIRECTION_COUNT) % DIRECTION_COUNT;
            return index < 0 ? index + DIRECTION_COUNT : index;
        }
    }

    /// <summary>The screen vector of a tile offset, through the camera's half-tile size: (dx - dy, dx + dy) scaled.</summary>
    public static (float X, float Y) ScreenDirection(float dxTiles, float dyTiles)
        => ((dxTiles - dyTiles) * Camera.HalfTileWidth, (dxTiles + dyTiles) * Camera.HalfTileHeight);

    /// <summary>The exact screen angle of a tile offset.</summary>
    public static float ScreenAngle(float dxTiles, float dyTiles)
    {
        var (x, y) = ScreenDirection(dxTiles, dyTiles);
        return MathF.Atan2(y, x);
    }

    /// <summary>
    ///     The danger colour for a whole tile, by the zone's own rule (dx*dx + dy*dy &lt;= r*r, border tiles safe):
    ///     gold inside the next border, orange inside the current border only, red outside the current border.
    /// </summary>
    public static ZoneArrowDanger Classify(int tileX, int tileY, int centreX, int centreY, int radius, int? nextRadius)
    {
        if (!ZoneBoundary.Contains(tileX, tileY, centreX, centreY, radius))
            return ZoneArrowDanger.Outside;

        return nextRadius is { } next && !ZoneBoundary.Contains(tileX, tileY, centreX, centreY, next)
            ? ZoneArrowDanger.NextBorder
            : ZoneArrowDanger.Safe;
    }

    /// <summary>
    ///     The square the arrow occupies at the top centre of a world view: horizontally centred in the view,
    ///     its top edge a few pixels below the view's top edge, at any view size and either HUD's view.
    /// </summary>
    public static Rectangle BoundsFor(Rectangle viewport)
    {
        var centreX = viewport.X + (viewport.Width / 2);
        return new Rectangle(centreX - (SIZE_PIXELS / 2), viewport.Y + TOP_MARGIN_PIXELS, SIZE_PIXELS, SIZE_PIXELS);
    }

    /// <summary>
    ///     Advances the arrow one frame. The first sighting of the centre (and every frame spent inside the mark's
    ///     hysteresis band) takes the exact angle at once; afterwards the angle turns the shorter way round,
    ///     exponentially, so a long frame lands on the target instead of overshooting it.
    /// </summary>
    public void Update(float smoothTileX, float smoothTileY, int tileX, int tileY, int centreX, int centreY, int radius, int? nextRadius, float deltaSeconds)
    {
        if (!float.IsFinite(smoothTileX) || !float.IsFinite(smoothTileY))
            return;

        Danger = Classify(tileX, tileY, centreX, centreY, radius, nextRadius);

        var dx = centreX - smoothTileX;
        var dy = centreY - smoothTileY;
        var distanceSq = (dx * dx) + (dy * dy);
        var hasDirection = distanceSq > 1e-10f;

        if (AtCentre)
        {
            //the mark hides the angle, so keep it exact underneath: leaving the centre shows the right way at once
            if (hasDirection)
            {
                AngleRadians = ScreenAngle(dx, dy);
                HasAngle = true;
            }

            if (distanceSq <= MARK_EXIT_DISTANCE * MARK_EXIT_DISTANCE)
                return;

            AtCentre = false;
            return;
        }

        if (distanceSq <= MARK_ENTER_DISTANCE * MARK_ENTER_DISTANCE)
        {
            AtCentre = true;
            if (hasDirection)
            {
                AngleRadians = ScreenAngle(dx, dy);
                HasAngle = true;
            }

            return;
        }

        if (!hasDirection)
            return;

        var target = ScreenAngle(dx, dy);
        if (!HasAngle)
        {
            AngleRadians = target;
            HasAngle = true;
            return;
        }

        if (!float.IsFinite(deltaSeconds) || deltaSeconds <= 0)
            return;

        var turn = ShortestTurn(AngleRadians, target);
        var amount = 1f - MathF.Exp(-deltaSeconds / TURN_TIME_CONSTANT_SECONDS);
        AngleRadians = WrapAngle(AngleRadians + (turn * amount));
    }

    /// <summary>Forgets the angle, the mark and the colour: the next zone starts at the right angle without spinning in.</summary>
    public void Reset()
    {
        HasAngle = false;
        AngleRadians = 0;
        AtCentre = false;
        Danger = ZoneArrowDanger.Safe;
    }

    internal static float WrapAngle(float angle)
    {
        var wrapped = angle % MathF.Tau;
        if (wrapped <= -MathF.PI)
            wrapped += MathF.Tau;
        else if (wrapped > MathF.PI)
            wrapped -= MathF.Tau;

        return wrapped;
    }

    internal static float ShortestTurn(float fromRadians, float toRadians) => WrapAngle(toRadians - fromRadians);
}

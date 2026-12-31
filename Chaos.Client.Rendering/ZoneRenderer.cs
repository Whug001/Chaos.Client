using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Chaos.Client.Rendering;

/// <summary>Mandatory game information, drawn with ambient effects but never controlled by their flags or fades.</summary>
public sealed class ZoneRenderer : IDisposable
{
    public static readonly Color VIOLET = new(140, 60, 255);
    public static readonly Color ELECTRIC_BLUE = new(78, 196, 255);
    public const float HAZE_ALPHA = 0.17f;
    public const float LINE_ALPHA = 0.90f;
    public const float LINE_PULSE_DEPTH = 0.10f;
    public const float LINE_PULSE_HZ = 0.45f;
    public const float LINE_WIDTH = 1.75f;
    public const float GLOW_WIDTH = 12f;
    public const float GLOW_ALPHA = 0.55f;
    public const float CURTAIN_HEIGHT = 78f;
    public const float CURTAIN_HEIGHT_WAVE = 14f;
    public const float CURTAIN_FOOT_ALPHA = 0.62f;
    public const float CURTAIN_TOP_ALPHA = 0.02f;
    public const float CURTAIN_STRIP_WIDTH = 2f;
    public const float CURTAIN_DRIFT_SPEED = 0.8f;
    public const float SHIMMER_SPEED = 2.2f;
    public const float SHIMMER_SPATIAL_FREQUENCY = 0.16f;
    public const float SHIMMER_DEPTH = 0.32f;
    public const float SPARK_RISE_SPEED = 34f;
    public const float SPARK_LIFE_SECONDS = 1.8f;
    public const float SPARK_ALPHA = 0.9f;
    public const float SPARK_SIZE = 6f;
    public const int SPARK_EDGE_INTERVAL = 3;
    public const int MAX_SPARKS = 60;
    public static readonly Color PREVIEW_COLOR = new(232, 214, 255);
    public const float PREVIEW_WIDTH = 2f;
    public const float PREVIEW_ALPHA = 0.8f;
    public const float PREVIEW_DASH_LENGTH = 8f;
    public const float PREVIEW_DASH_GAP = 6f;
    public const float PREVIEW_BLINK_HZ = 0.6f;
    public const float PREVIEW_URGENT_BLINK_HZ = 2.5f;
    public const double PREVIEW_URGENT_MILLISECONDS = 5000;
    public const float VIGNETTE_WIDTH = 44f;
    public const float VIGNETTE_ALPHA = 0.3f;
    public const float VIGNETTE_PULSE_HZ = 0.5f;
    public static readonly Color ARROW_SAFE = new(240, 190, 72);
    public static readonly Color ARROW_NEXT_BORDER = new(240, 122, 32);
    public static readonly Color ARROW_OUTSIDE = new(224, 48, 40);
    public static readonly Color ARROW_OUTLINE = new(43, 26, 12);
    public const float ARROW_PULSE_HZ = 0.7f;
    public const float ARROW_PULSE_DEPTH = 0.25f;

    //indexed by ZoneArrowDanger: Safe, NextBorder, Outside
    private static readonly Color[] ArrowFills = [ARROW_SAFE, ARROW_NEXT_BORDER, ARROW_OUTSIDE];

    private Texture2D? Pixel, Diamond, Glow, Curtain, Dot, EdgeFade;
    private Texture2D?[,] ArrowFrames, MarkFrames;
    private double Clock;
    private float ArrowSmoothX, ArrowSmoothY;
    private int ArrowTileX, ArrowTileY;
    private bool HasArrowPlayer;
    public ZoneState State { get; } = new();
    public ZoneArrow Arrow { get; } = new();
    public bool ReducedEffects { get; set; }
    public bool PlayerUnsafe { get; set; }
    public bool IsActive => State.Current is not null;
    public bool DrawCurtain => IsActive && !ReducedEffects;
    public bool HasAllocatedTextures => Pixel is not null;

    public void Update(GameTime time)
    {
        var seconds = (float)time.ElapsedGameTime.TotalSeconds;
        State.Update(seconds);
        if (IsActive && float.IsFinite(seconds) && seconds > 0) Clock += seconds;
        UpdateArrow(seconds);
    }

    /// <summary>
    ///     The viewer's own position for the arrow: the whole tile colours it, and the tile plus the walk slide
    ///     (converted from world pixels through the camera's half-tile size) aims it while walking.
    /// </summary>
    public void SetPlayerPosition(int tileX, int tileY, Vector2 visualOffset)
    {
        var a = visualOffset.X / Camera.HalfTileWidth;
        var b = visualOffset.Y / Camera.HalfTileHeight;
        ArrowSmoothX = tileX + ((a + b) / 2);
        ArrowSmoothY = tileY + ((b - a) / 2);
        ArrowTileX = tileX;
        ArrowTileY = tileY;
        HasArrowPlayer = true;
    }

    public void ClearPlayerPosition() => HasArrowPlayer = false;

    //the arrow is mandatory game information like the state itself: it follows State.Current and the player,
    //never the reduced-effects setting, and it resets whenever either is gone so the next zone snaps into place
    private void UpdateArrow(float seconds)
    {
        if (!IsActive || !HasArrowPlayer || State.Current is not { } current)
        {
            if (Arrow.HasAngle || Arrow.AtCentre || Arrow.Danger != ZoneArrowDanger.Safe)
                Arrow.Reset();

            return;
        }

        Arrow.Update(ArrowSmoothX, ArrowSmoothY, ArrowTileX, ArrowTileY, current.CenterX, current.CenterY, current.Radius, State.Preview?.Radius, seconds);
    }

    // Pixel-centre sampling uses exactly the same half-open tile cells as the floor lattice and picking.
    internal static bool HazePixel(int x, int y)
    {
        var u = ((x + 0.5f - 28) / 28 + (y + 0.5f) / 14) / 2;
        var v = ((y + 0.5f) / 14 - (x + 0.5f - 28) / 28) / 2;
        return u >= 0 && u < 1 && v >= 0 && v < 1;
    }

    /// <summary>
    ///     Tile range the haze pass may touch: the camera's visible bounds (with its margin), clamped to this map.
    ///     Walking every unsafe tile on a large map just to cull it here cost a projection per offscreen tile.
    /// </summary>
    internal static (int MinX, int MinY, int MaxX, int MaxY) VisibleHazeBounds(Camera camera, ZoneBoundary boundary)
        => camera.GetVisibleTileBounds(boundary.Width, boundary.Height);

    internal static Vector2 Project(Camera camera, Rectangle viewport, Vector2 world)
        => camera.WorldToScreen(world) + viewport.Location.ToVector2();

    /// <summary>Caller supplies a NonPremultiplied batch with the world's scissor and surface matrix.</summary>
    public void Draw(SpriteBatch batch, Rectangle viewport, Camera camera)
    {
        if (State.Current is not { } current || viewport.Width <= 0 || viewport.Height <= 0) return;
        var device = batch.GraphicsDevice;
        Pixel ??= AmbientTextures.Pixel(device);
        Diamond ??= AmbientTextures.Create(device, 56, 28, static (x, y) => HazePixel(x, y) ? Color.White : Color.Transparent);
        Glow ??= AmbientTextures.VerticalAlpha(device, 1, 32, (0, 0), (0.5f, 1), (1, 0));

        var (minX, minY, maxX, maxY) = VisibleHazeBounds(camera, current);
        for (var y = minY; y <= maxY; y++)
        for (var x = minX; x <= maxX; x++)
        {
            if (ZoneBoundary.Contains(x, y, current.CenterX, current.CenterY, current.Radius)) continue;
            var position = Project(camera, viewport, Camera.TileToWorld(x, y, current.Height));
            if (!Visible(viewport, position, position + new Vector2(56, 28) * camera.Zoom, 0)) continue;
            batch.Draw(Diamond, position, null, Tint(VIOLET, HAZE_ALPHA), 0, Vector2.Zero, camera.Zoom, SpriteEffects.None, 0);
        }

        if (State.Preview is { } preview)
            DrawPreview(batch, viewport, camera, preview);

        if (DrawCurtain)
        {
            Curtain ??= AmbientTextures.Create(device, 1, 64, static (_, y) =>
            {
                var height = y / 63f;
                return Tint(Color.Lerp(VIOLET, ELECTRIC_BLUE, height), MathHelper.Lerp(CURTAIN_TOP_ALPHA, CURTAIN_FOOT_ALPHA, MathF.Pow(height, 1.6f)));
            });
            Dot ??= AmbientTextures.SoftDot(device, 16);
            var index = 0;
            if (State.Sweep is { } sweep)
            {
                foreach (var segment in sweep.Segments)
                {
                    var a = Vector2.Lerp(segment.OldStart, segment.NewStart, State.TransitionProgress);
                    var b = Vector2.Lerp(segment.OldEnd, segment.NewEnd, State.TransitionProgress);
                    if (ZoneSweep.ClipToMap(ref a, ref b, current.Width, current.Height))
                        DrawWall(batch, viewport, camera, a, b, index);
                    index++;
                }
            }
            else
                foreach (var edge in current.Edges)
                    DrawWall(batch, viewport, camera, edge.Start, edge.End, index++);
        }

        var pulse = 1 - LINE_PULSE_DEPTH + LINE_PULSE_DEPTH * Wave(LINE_PULSE_HZ);
        if (State is { IsCreeping: true, Sweep: { } creep })
            //the line glides with the wall, also when reduced effects hide the wall
            foreach (var segment in creep.Segments)
            {
                var a = Vector2.Lerp(segment.OldStart, segment.NewStart, State.TransitionProgress);
                var b = Vector2.Lerp(segment.OldEnd, segment.NewEnd, State.TransitionProgress);
                if (ZoneSweep.ClipToMap(ref a, ref b, current.Width, current.Height))
                    DrawBorderLine(batch, viewport, camera, a, b, pulse);
            }
        else
            foreach (var edge in current.Edges)
                DrawBorderLine(batch, viewport, camera, edge.Start, edge.End, pulse);

        if (PlayerUnsafe) DrawVignette(batch, viewport);

        DrawArrow(batch, viewport);
    }

    private void DrawBorderLine(SpriteBatch batch, Rectangle viewport, Camera camera, Vector2 worldA, Vector2 worldB, float pulse)
    {
        var a = Project(camera, viewport, worldA);
        var b = Project(camera, viewport, worldB);
        if (!Visible(viewport, a, b, GLOW_WIDTH * camera.Zoom)) return;
        Line(batch, Glow!, a, b, GLOW_WIDTH * camera.Zoom, Tint(VIOLET, GLOW_ALPHA * pulse));
        Line(batch, Pixel!, a, b, LINE_WIDTH * camera.Zoom, Tint(ELECTRIC_BLUE, LINE_ALPHA * pulse));
    }

    //display only: drawn with the zone, before every HUD control, and never hit-tested (it is not a control)
    private void DrawArrow(SpriteBatch batch, Rectangle viewport)
    {
        if (!HasArrowPlayer || (!Arrow.AtCentre && !Arrow.HasAngle)) return;

        var device = batch.GraphicsDevice;
        ArrowFrames ??= BakeArrowFrames(device);
        MarkFrames ??= BakeMarkFrames(device);

        var danger = (int)Arrow.Danger;
        var texture = Arrow.AtCentre ? MarkFrames[danger, 0]! : ArrowFrames[danger, Arrow.DirectionIndex]!;
        var alpha = Arrow.Danger == ZoneArrowDanger.Outside
            ? 1 - ARROW_PULSE_DEPTH + (ARROW_PULSE_DEPTH * Wave(ARROW_PULSE_HZ))
            : 1f;
        batch.Draw(texture, ZoneArrow.BoundsFor(viewport), null, Tint(Color.White, alpha), 0, Vector2.Zero, SpriteEffects.None, 0);
    }

    private static Texture2D[,] BakeArrowFrames(GraphicsDevice device)
    {
        var frames = new Texture2D[ArrowFills.Length, ZoneArrow.DIRECTION_COUNT];
        for (var danger = 0; danger < ArrowFills.Length; danger++)
        for (var direction = 0; direction < ZoneArrow.DIRECTION_COUNT; direction++)
        {
            var angle = direction * MathF.Tau / ZoneArrow.DIRECTION_COUNT;
            var fill = ArrowFills[danger];
            frames[danger, direction] = AmbientTextures.Create(device, ZoneArrow.SIZE_PIXELS, ZoneArrow.SIZE_PIXELS,
                (x, y) => ArrowPixelAt(x, y, angle) switch
                {
                    ArrowInk.Fill => fill,
                    ArrowInk.Outline => ARROW_OUTLINE,
                    _ => Color.Transparent
                });
        }

        return frames;
    }

    private static Texture2D[,] BakeMarkFrames(GraphicsDevice device)
    {
        var frames = new Texture2D[ArrowFills.Length, 1];
        for (var danger = 0; danger < ArrowFills.Length; danger++)
        {
            var fill = ArrowFills[danger];
            frames[danger, 0] = AmbientTextures.Create(device, ZoneArrow.SIZE_PIXELS, ZoneArrow.SIZE_PIXELS,
                (x, y) => MarkPixelAt(x, y) switch
                {
                    ArrowInk.Fill => fill,
                    ArrowInk.Outline => ARROW_OUTLINE,
                    _ => Color.Transparent
                });
        }

        return frames;
    }

    internal enum ArrowInk { Transparent, Fill, Outline }

    /// <summary>Which part of the arrow a pixel of a pre-drawn frame is: the head and shaft, their dark outline, or nothing.</summary>
    internal static ArrowInk ArrowPixelAt(int x, int y, float angleRadians)
    {
        var px = x + 0.5f - (ZoneArrow.SIZE_PIXELS / 2f);
        var py = y + 0.5f - (ZoneArrow.SIZE_PIXELS / 2f);
        var cos = MathF.Cos(angleRadians);
        var sin = MathF.Sin(angleRadians);
        var u = (px * cos) + (py * sin);
        var v = (-px * sin) + (py * cos);

        if (InsideArrow(u, v, 0)) return ArrowInk.Fill;
        return InsideArrow(u, v, 1) ? ArrowInk.Outline : ArrowInk.Transparent;

        static bool InsideArrow(float u, float v, int expand)
        {
            //short tail shaft behind a wide head: tip 13 px ahead of centre, shaft to 12.5 px behind
            var shaftHalf = 2.5f + expand;
            if (u >= -12.5f - expand && u <= 5 + expand && MathF.Abs(v) <= shaftHalf)
                return true;

            var tip = 13f + (1.5f * expand);
            var baseU = 3f - (1.5f * expand);
            if (u < baseU || u > tip) return false;
            var halfAtU = (8f + (1.5f * expand)) * ((tip - u) / (tip - baseU));
            return MathF.Abs(v) <= halfAtU;
        }
    }

    /// <summary>Which part of the round centre mark a pixel is: the filled ring, its dark outline and centre dot, or nothing.</summary>
    internal static ArrowInk MarkPixelAt(int x, int y)
    {
        var px = x + 0.5f - (ZoneArrow.SIZE_PIXELS / 2f);
        var py = y + 0.5f - (ZoneArrow.SIZE_PIXELS / 2f);
        var distance = MathF.Sqrt((px * px) + (py * py));

        if (distance <= 2.2f || (distance > 8.5f && distance <= 10.5f)) return ArrowInk.Outline;
        return distance <= 8.5f && distance > 5f ? ArrowInk.Fill : ArrowInk.Transparent;
    }

    private void DrawPreview(SpriteBatch batch, Rectangle viewport, Camera camera, ZoneBoundary boundary)
    {
        var tint = Tint(PREVIEW_COLOR, PREVIEW_ALPHA * (0.55f + 0.45f * Wave(State.PreviewBlinkHz)));
        float distance = 0;
        var period = PREVIEW_DASH_LENGTH + PREVIEW_DASH_GAP;
        foreach (var edge in boundary.Edges)
        {
            var a = Project(camera, viewport, edge.Start);
            var b = Project(camera, viewport, edge.End);
            var length = Vector2.Distance(edge.Start, edge.End);
            if (Visible(viewport, a, b, camera.Zoom))
            {
                for (var at = -(distance % period); at < length; at += period)
                {
                    var start = Math.Max(0, at);
                    var end = Math.Min(length, at + PREVIEW_DASH_LENGTH);
                    if (end > start)
                        Line(batch, Pixel!, Vector2.Lerp(a, b, start / length), Vector2.Lerp(a, b, end / length), PREVIEW_WIDTH * camera.Zoom, tint);
                }
            }
            distance += length;
        }
    }

    private void DrawWall(SpriteBatch batch, Rectangle viewport, Camera camera, Vector2 worldA, Vector2 worldB, int index)
    {
        var a = Project(camera, viewport, worldA);
        var b = Project(camera, viewport, worldB);
        if (!Visible(viewport, a - new Vector2(0, (CURTAIN_HEIGHT + CURTAIN_HEIGHT_WAVE) * camera.Zoom), b,
                (CURTAIN_HEIGHT + CURTAIN_HEIGHT_WAVE) * camera.Zoom)) return;
        if (a.X > b.X) { (a, b) = (b, a); (worldA, worldB) = (worldB, worldA); }
        var columns = Math.Max(1, (int)MathF.Ceiling((worldB.X - worldA.X) / CURTAIN_STRIP_WIDTH));
        // Near the ellipse's east/west points a sweep chord runs screen-vertical (world dx ~ 0);
        // keep a minimum strip width so that edge-on stretch still reads as a wall instead of a gap.
        var columnWidth = Math.Max((b.X - a.X) / columns, CURTAIN_STRIP_WIDTH * camera.Zoom);
        for (var i = 0; i < columns; i++)
        {
            var t = (i + 0.5f) / columns;
            var world = Vector2.Lerp(worldA, worldB, t);
            var foot = Vector2.Lerp(a, b, t);
            var phase = world.X * SHIMMER_SPATIAL_FREQUENCY + world.Y * 0.035f;
            var height = (CURTAIN_HEIGHT + CURTAIN_HEIGHT_WAVE * (float)Math.Sin(Clock * CURTAIN_DRIFT_SPEED + phase * 0.25)) * camera.Zoom;
            var shimmer = 1 - SHIMMER_DEPTH + SHIMMER_DEPTH * (float)Math.Sin(phase - Clock * SHIMMER_SPEED);
            batch.Draw(Curtain!, new Vector2(a.X + i * columnWidth, foot.Y - height), null,
                Tint(Color.White, shimmer), 0, Vector2.Zero, new Vector2(columnWidth, height / 64), SpriteEffects.None, 0);
        }

        if (index % SPARK_EDGE_INTERVAL != 0 || index / SPARK_EDGE_INTERVAL >= MAX_SPARKS) return;
        var age = (float)((Clock + index * 0.61803398875) % SPARK_LIFE_SECONDS);
        var life = age / SPARK_LIFE_SECONDS;
        var anchor = Vector2.Lerp(a, b, 0.5f);
        anchor.Y -= age * SPARK_RISE_SPEED * camera.Zoom;
        anchor.X += (float)Math.Sin(age * 2 + worldA.X) * 2 * camera.Zoom;
        var size = SPARK_SIZE * camera.Zoom;
        batch.Draw(Dot!, anchor, null, Tint(ELECTRIC_BLUE, SPARK_ALPHA * MathF.Sin(life * MathF.PI)),
            0, new Vector2(8, 8), size / 16, SpriteEffects.None, 0);
    }

    private void DrawVignette(SpriteBatch batch, Rectangle viewport)
    {
        EdgeFade ??= AmbientTextures.Create(batch.GraphicsDevice, 1, 64, static (_, y) => Tint(Color.White, (1 - y / 63f) * (1 - y / 63f)));
        var tint = Tint(VIOLET, VIGNETTE_ALPHA * (0.4f + 0.6f * Wave(VIGNETTE_PULSE_HZ)));
        var thickness = Math.Min(VIGNETTE_WIDTH, Math.Min(viewport.Width, viewport.Height) / 2f);
        batch.Draw(EdgeFade, new Vector2(viewport.Left, viewport.Top), null, tint, 0, Vector2.Zero,
            new Vector2(viewport.Width, thickness / 64), SpriteEffects.None, 0);
        batch.Draw(EdgeFade, new Vector2(viewport.Left, viewport.Bottom - thickness), null, tint, 0, Vector2.Zero,
            new Vector2(viewport.Width, thickness / 64), SpriteEffects.FlipVertically, 0);
        batch.Draw(EdgeFade, new Vector2(viewport.Left, viewport.Bottom), null, tint, -MathHelper.PiOver2, Vector2.Zero,
            new Vector2(viewport.Height, thickness / 64), SpriteEffects.None, 0);
        batch.Draw(EdgeFade, new Vector2(viewport.Right, viewport.Top), null, tint, MathHelper.PiOver2, Vector2.Zero,
            new Vector2(viewport.Height, thickness / 64), SpriteEffects.None, 0);
    }

    private float Wave(float hz) => 0.5f + 0.5f * (float)Math.Sin(Clock * Math.Tau * hz);
    private static Color Tint(Color color, float alpha) => new(color.R, color.G, color.B, (byte)Math.Clamp((int)(alpha * 255), 0, 255));
    private static bool Visible(Rectangle viewport, Vector2 a, Vector2 b, float margin)
        => Math.Min(a.X, b.X) < viewport.Right + margin && Math.Max(a.X, b.X) > viewport.Left - margin
            && Math.Min(a.Y, b.Y) < viewport.Bottom + margin && Math.Max(a.Y, b.Y) > viewport.Top - margin;

    private static void Line(SpriteBatch batch, Texture2D texture, Vector2 a, Vector2 b, float width, Color color)
    {
        var delta = b - a;
        batch.Draw(texture, a, null, color, MathF.Atan2(delta.Y, delta.X), new Vector2(0, texture.Height / 2f),
            new Vector2(delta.Length() / texture.Width, width / texture.Height), SpriteEffects.None, 0);
    }

    public void ReleaseTextures()
    {
        Pixel?.Dispose(); Diamond?.Dispose(); Glow?.Dispose(); Curtain?.Dispose(); Dot?.Dispose(); EdgeFade?.Dispose();
        Pixel = Diamond = Glow = Curtain = Dot = EdgeFade = null;
        if (ArrowFrames is not null)
            foreach (var frame in ArrowFrames) frame?.Dispose();
        if (MarkFrames is not null)
            foreach (var frame in MarkFrames) frame?.Dispose();
        ArrowFrames = MarkFrames = null;
    }

    public void Clear()
    {
        State.Clear();
        PlayerUnsafe = false;
        Arrow.Reset();
        ClearPlayerPosition();
        Clock = 0;
        ReleaseTextures();
    }

    public void Dispose() => Clear();
}

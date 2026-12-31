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

    private Texture2D? Pixel, Diamond, Glow, Curtain, Dot, EdgeFade;
    private double Clock;
    public ZoneState State { get; } = new();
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
        foreach (var edge in current.Edges)
        {
            var a = Project(camera, viewport, edge.Start);
            var b = Project(camera, viewport, edge.End);
            if (!Visible(viewport, a, b, GLOW_WIDTH * camera.Zoom)) continue;
            Line(batch, Glow, a, b, GLOW_WIDTH * camera.Zoom, Tint(VIOLET, GLOW_ALPHA * pulse));
            Line(batch, Pixel, a, b, LINE_WIDTH * camera.Zoom, Tint(ELECTRIC_BLUE, LINE_ALPHA * pulse));
        }

        if (PlayerUnsafe) DrawVignette(batch, viewport);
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
    }

    public void Clear()
    {
        State.Clear();
        PlayerUnsafe = false;
        Clock = 0;
        ReleaseTextures();
    }

    public void Dispose() => Clear();
}

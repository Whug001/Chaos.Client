using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Chaos.Client.Rendering;

/// <summary>
///     Frosted Edges: frost on the window glass. Crystalline frost with fern-like dendrites creeps in from the screen's
///     edges, thickest in the corners and gone 22% of the way in, so the middle of the screen is never covered. It
///     breathes slowly, 10% weaker and back over 20 seconds. Screen-space by design, and drawn after every other
///     ambient effect, since it is on the glass in front of them.
/// </summary>
public sealed class FrostEdgeRenderer : AmbientOverlayBase
{
    /// <summary>How far in from each edge the frost reaches at full depth, as a fraction of the screen.</summary>
    public const float REACH = 0.22f;

    /// <summary>The frost's alpha in the corners at full depth.</summary>
    public const float PEAK_ALPHA = 0.45f;

    private const int SEED = 4848;
    private static readonly Color FrostColor = new((byte)225, (byte)240, (byte)255);

    private Texture2D? Frost;

    public override BlendState BlendState => BlendState.NonPremultiplied;

    protected override float FadeSeconds => 3f;

    public bool HasAllocatedTextures => Frost is not null;

    /// <summary>
    ///     The frost's coverage [0..<see cref="PEAK_ALPHA" />] at a point, with u and v from 0 to 1 across the screen.
    ///     Zero wherever the point is more than <see cref="REACH" /> × depth from every edge; strongest in the corners,
    ///     about 60% of that along the middle of an edge.
    /// </summary>
    public static float MaskAlpha(float u, float v, float depth)
    {
        var reach = REACH * depth;

        if (reach <= 0f)
            return 0f;

        var sx = Smooth(1f - (MathF.Min(u, 1f - u) / reach));
        var sy = Smooth(1f - (MathF.Min(v, 1f - v) / reach));
        var m = MathF.Max(sx, sy);
        var alpha = PEAK_ALPHA * ((0.6f * m * m) + (0.4f * sx * sy));

        //less than a 255th is invisible; treat it as clear so float rounding at the edge of the reach can't leak in
        return alpha < 0.002f ? 0f : alpha;
    }

    /// <summary>The frost's depth at a time in seconds: 1 at its fullest, easing to 0.9 and back every 20 seconds.</summary>
    public static float Depth(float seconds) => 0.95f + (0.05f * MathF.Cos(MathF.Tau * seconds / 20f));

    public override void Draw(SpriteBatch spriteBatch, Rectangle viewport, Vector2 worldOrigin)
    {
        if ((EffectAlpha <= 0f) || (viewport.Width <= 0) || (viewport.Height <= 0))
            return;

        if ((Frost is null) || (Frost.Width != viewport.Width) || (Frost.Height != viewport.Height))
        {
            ReleaseTextures();
            Frost = Build(spriteBatch.GraphicsDevice, viewport.Width, viewport.Height);
        }

        //the texture is built at full depth; the breath thins it rather than rebuilding it every frame
        spriteBatch.Draw(Frost, viewport, AmbientTextures.White(EffectAlpha * Depth(Clock)));
    }

    public override void ReleaseTextures()
    {
        Frost?.Dispose();
        Frost = null;
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);

        return t * t * (3f - (2f * t));
    }

    //frost texture the size of the viewport: the edge mask times a crystal pattern of fine grain, larger patches and
    //dendrites that branch inward from the border
    private static Texture2D Build(GraphicsDevice device, int width, int height)
    {
        var dendrites = Dendrites(width, height, new Random(SEED));

        return AmbientTextures.Create(device, width, height, (x, y) =>
        {
            var mask = MaskAlpha((x + 0.5f) / width, (y + 0.5f) / height, 1f);

            if (mask <= 0f)
                return Color.Transparent;

            var grain = Hash(x, y);
            var patch = ValueNoise(x / 23f, y / 23f);
            var crystal = Math.Clamp((0.35f * patch) + (0.25f * grain) + (0.75f * dendrites[(y * width) + x]) + 0.2f, 0f, 1f);
            var alpha = mask * crystal;

            return new Color(FrostColor.R, FrostColor.G, FrostColor.B, (byte)Math.Clamp((int)(255f * alpha), 0, 255));
        });
    }

    //random walks from points on the border, heading inward with a wandering angle and splitting off side branches
    private static float[] Dendrites(int width, int height, Random rng)
    {
        var map = new float[width * height];
        var depthPx = REACH * MathF.Min(width, height);
        var seeds = Math.Max(12, (width + height) / 18);

        for (var s = 0; s < seeds; s++)
        {
            //a point on one of the four edges, pointing in
            var side = rng.Next(4);
            var along = (float)rng.NextDouble();

            var (start, angle) = side switch
            {
                0 => (new Vector2(along * width, 0f), MathF.PI / 2f),
                1 => (new Vector2(along * width, height - 1f), -MathF.PI / 2f),
                2 => (new Vector2(0f, along * height), 0f),
                _ => (new Vector2(width - 1f, along * height), MathF.PI)
            };

            Walk(map, width, height, rng, start, angle + (((float)rng.NextDouble() - 0.5f) * 1.2f), depthPx * (0.5f + (0.6f * (float)rng.NextDouble())), 2);
        }

        return map;
    }

    private static void Walk(float[] map, int width, int height, Random rng, Vector2 at, float angle, float length, int branchesLeft)
    {
        for (var step = 0f; step < length; step += 1f)
        {
            var x = (int)at.X;
            var y = (int)at.Y;

            if ((x < 0) || (y < 0) || (x >= width) || (y >= height))
                return;

            //brighter near the root, thinning toward the tip
            map[(y * width) + x] = MathF.Max(map[(y * width) + x], 1f - (0.6f * step / length));

            angle += ((float)rng.NextDouble() - 0.5f) * 0.35f;
            at += new Vector2(MathF.Cos(angle), MathF.Sin(angle));

            if ((branchesLeft > 0) && (rng.NextDouble() < 0.06))
            {
                var turn = (rng.Next(2) == 0 ? -1f : 1f) * (0.6f + (0.4f * (float)rng.NextDouble()));
                Walk(map, width, height, rng, at, angle + turn, (length - step) * 0.45f, branchesLeft - 1);
            }
        }
    }

    private static float Hash(int x, int y)
    {
        var h = (uint)((x * 374761393) + (y * 668265263) + SEED);
        h = (h ^ (h >> 13)) * 1274126177u;

        return (h ^ (h >> 16)) / (float)uint.MaxValue;
    }

    private static float ValueNoise(float x, float y)
    {
        var x0 = (int)MathF.Floor(x);
        var y0 = (int)MathF.Floor(y);
        var fx = Smooth(x - x0);
        var fy = Smooth(y - y0);

        var top = MathHelper.Lerp(Hash(x0, y0), Hash(x0 + 1, y0), fx);
        var bottom = MathHelper.Lerp(Hash(x0, y0 + 1), Hash(x0 + 1, y0 + 1), fx);

        return MathHelper.Lerp(top, bottom, fy);
    }
}

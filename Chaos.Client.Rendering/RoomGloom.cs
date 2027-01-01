using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Chaos.Client.Rendering;

/// <summary>
///     The dark of a single room on an otherwise bright map: a pool of light around the middle of the view, where the
///     player always stands, and near black beyond it. Looks only; the server hides nothing because of it.
/// </summary>
public sealed class RoomGloom : IDisposable
{
    /// <summary>Darkness in the pool of light, and far from it.</summary>
    public const float NEAR_ALPHA = 0.1f;
    public const float FAR_ALPHA = 0.9f;
    /// <summary>Where the light starts to fail and where it is gone, in tiles from the player.</summary>
    public const float LIT_TILES = 1.5f;
    public const float DARK_TILES = 6f;
    private Texture2D? Texture;

    /// <summary>How dark a pixel of the view is, 0 to 1.</summary>
    public static float AlphaAt(int x, int y, int width, int height)
    {
        //world tiles are twice as wide as high, so the pool of light lies flat on the floor
        var dx = (x - width / 2f) / (Camera.HalfTileWidth * 2);
        var dy = (y - height / 2f) / (Camera.HalfTileHeight * 2);
        var distance = MathF.Sqrt(dx * dx + dy * dy);

        return MathHelper.SmoothStep(NEAR_ALPHA, FAR_ALPHA, Math.Clamp((distance - LIT_TILES) / (DARK_TILES - LIT_TILES), 0, 1));
    }

    /// <summary>Caller supplies a NonPremultiplied batch.</summary>
    public void Draw(SpriteBatch batch, Rectangle viewport)
    {
        if (viewport.Width <= 0 || viewport.Height <= 0)
            return;

        if (Texture is null || Texture.Width != viewport.Width || Texture.Height != viewport.Height)
        {
            Texture?.Dispose();
            Texture = AmbientTextures.Create(batch.GraphicsDevice, viewport.Width, viewport.Height,
                (x, y) => new Color((byte)0, (byte)0, (byte)0, (byte)(255 * AlphaAt(x, y, viewport.Width, viewport.Height))));
        }

        batch.Draw(Texture, viewport, Color.White);
    }

    public void Dispose()
    {
        Texture?.Dispose();
        Texture = null;
    }
}

#region
using SkiaSharp;
#endregion

namespace Chaos.Client.Rendering;

/// <summary>Where the mini copy of a held Plush goes inside the Toy Doll's box.</summary>
public static class PlushLayout
{
    /// <summary>The Toy Doll's weapon sprite, the only weapon a held Plush is drawn over.</summary>
    public const int TOY_DOLL_WEAPON_SPRITE = 167;

    /// <summary>
    ///     Whether <paramref name="appearance" /> holds a Plush that is drawn now: only over the Toy Doll, because a
    ///     DisplayAisling update can switch the weapon before the server's null HeldPlushLook clears the stored look.
    /// </summary>
    public static bool ShouldDrawPlush(in AislingAppearance appearance)
        => appearance.HeldPlush is not null && (appearance.WeaponSprite == TOY_DOLL_WEAPON_SPRITE);

    /// <summary>The tight box of pixels with alpha above 0, or null when there are none.</summary>
    public static SKRectI? OpaqueBounds(SKBitmap bitmap)
    {
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;

        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetPixel(x, y).Alpha == 0)
                    continue;

                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
            }

        return right < 0 ? null : new SKRectI(left, top, right + 1, bottom + 1);
    }

    /// <summary>
    ///     How tall the mini copy is drawn, in composite pixels: the Toy Doll's height when facing away. The doll's own box
    ///     changes height from frame to frame (14 px facing forward, 20 facing away, and in between while walking), so
    ///     the mini keeps this one height instead of following it.
    /// </summary>
    public const float MINI_HEIGHT = 20;

    /// <summary>
    ///     Scales <paramref name="content" /> uniformly to <see cref="MINI_HEIGHT" />, centres it horizontally on the box and
    ///     hangs it from the box's top, where the holder's hand grips the doll; then moves it <paramref name="inward" /> px
    ///     toward <paramref name="holderCenterX" />.
    /// </summary>
    public static SKRect Fit(SKRectI content, SKRectI box, float holderCenterX = 0, float inward = 0)
    {
        var scale = MINI_HEIGHT / content.Height;
        var width = content.Width * scale;
        var boxCenter = (box.Left + box.Right) / 2f;
        var left = boxCenter - (width / 2f) + (holderCenterX < boxCenter ? -inward : inward);

        return new SKRect(left, box.Top, left + width, box.Top + MINI_HEIGHT);
    }
}

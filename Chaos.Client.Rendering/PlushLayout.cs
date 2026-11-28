#region
using SkiaSharp;
#endregion

namespace Chaos.Client.Rendering;

/// <summary>Where the mini copy of a held Plush goes, relative to the Toy Doll it replaces.</summary>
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

    //the Toy Doll art is gripped by its head at the top of its box, on the side nearest the holder. The hand is taken
    //to be HAND_INSET px in from that edge and HAND_DROP px below the box's top.
    private const float HAND_INSET = 2;
    private const float HAND_DROP = 3;

    //how far down the mini its own hand is (its shoulder line), and how far its near edge overlaps the holder's hand
    private const float MINI_HAND_HEIGHT = 0.45f;
    private const float MINI_HAND_OVERLAP = 2;

    /// <summary>
    ///     Where the mini copy goes so the holder carries it by the hand: scaled uniformly to the doll box's height, hung
    ///     at the holder's side with its near edge at the holder's hand and the hand at its shoulder height.
    /// </summary>
    /// <param name="content">The mini's visible pixels.</param>
    /// <param name="box">The Toy Doll's visible pixels in the same frame.</param>
    /// <param name="holderCenterX">The holder's body centre, in the same coordinates as <paramref name="box" />.</param>
    public static SKRect HoldByHand(SKRectI content, SKRectI box, float holderCenterX)
    {
        var scale = (float)box.Height / content.Height;
        var width = content.Width * scale;
        var height = box.Height;
        var holderOnLeft = holderCenterX < (box.Left + box.Right) / 2f;

        var handX = holderOnLeft ? box.Left + HAND_INSET : box.Right - HAND_INSET;
        var handY = box.Top + HAND_DROP;
        var left = holderOnLeft ? handX - MINI_HAND_OVERLAP : handX + MINI_HAND_OVERLAP - width;
        var top = handY - (MINI_HAND_HEIGHT * height);

        return new SKRect(left, top, left + width, top + height);
    }

    /// <summary>
    ///     The mini's raised hand: the topmost visible pixel of <paramref name="wave" /> that differs from
    ///     <paramref name="idle" /> (the same look standing still, on the same canvas), averaged across that row. Null when
    ///     the wave adds nothing.
    /// </summary>
    public static SKPoint? RaisedHand(SKBitmap wave, SKBitmap idle)
    {
        var height = Math.Min(wave.Height, idle.Height);
        var width = Math.Min(wave.Width, idle.Width);

        for (var y = 0; y < height; y++)
        {
            float sum = 0;
            var count = 0;

            for (var x = 0; x < width; x++)
            {
                var pixel = wave.GetPixel(x, y);

                if ((pixel.Alpha == 0) || (pixel == idle.GetPixel(x, y)))
                    continue;

                sum += x;
                count++;
            }

            if (count > 0)
                return new SKPoint(sum / count, y);
        }

        return null;
    }

    /// <summary>
    ///     Where the mini copy goes so it holds the holder's hand with its raised one: scaled uniformly to the doll box's
    ///     height, mirrored when its raised hand is on the side away from the holder, and placed so that hand meets the
    ///     holder's hand. The returned rectangle is where the (possibly mirrored) mini is drawn.
    /// </summary>
    /// <param name="content">The mini's visible pixels.</param>
    /// <param name="hand">The mini's raised hand, in the same coordinates as <paramref name="content" />.</param>
    /// <param name="box">The Toy Doll's visible pixels in the same frame.</param>
    /// <param name="holderCenterX">The holder's body centre, in the same coordinates as <paramref name="box" />.</param>
    public static (SKRect Rect, bool Mirrored) HoldByRaisedHand(SKRectI content, SKPoint hand, SKRectI box, float holderCenterX)
    {
        var scale = (float)box.Height / content.Height;
        var width = content.Width * scale;
        var holderOnLeft = holderCenterX < (box.Left + box.Right) / 2f;
        var handOnLeft = hand.X < (content.Left + content.Right) / 2f;
        var mirrored = handOnLeft != holderOnLeft;

        var handX = (mirrored ? content.Right - hand.X : hand.X - content.Left) * scale;
        var handY = (hand.Y - content.Top) * scale;
        var holderHandX = holderOnLeft ? box.Left + HAND_INSET : box.Right - HAND_INSET;
        var holderHandY = box.Top + HAND_DROP;
        var left = holderHandX - handX;
        var top = holderHandY - handY;

        return (new SKRect(left, top, left + width, top + box.Height), mirrored);
    }
}

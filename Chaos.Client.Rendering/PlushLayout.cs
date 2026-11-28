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

    //the mini stands MINI_GAP px out from the hand, its head MINI_HEAD_ABOVE_HAND of its height above the hand, and its
    //near shoulder (MINI_SHOULDER of its height down, 1 px in from its edge) reaches up to the hand with a drawn arm
    private const float MINI_GAP = 2;
    private const float MINI_HEAD_ABOVE_HAND = 0.1f;
    private const float MINI_SHOULDER = 0.3f;

    /// <summary>Where the mini copy is drawn and the arm it holds the holder's hand with.</summary>
    /// <param name="Rect">Where the mini is drawn (never mirrored: it faces the way its holder does).</param>
    /// <param name="Shoulder">The mini's near shoulder, where the drawn arm starts.</param>
    /// <param name="Hand">The holder's hand, where the drawn arm ends.</param>
    /// <param name="NearLeft">Whether the mini's side nearest the holder is its left (the holder stands to its left).</param>
    public readonly record struct PlushHold(SKRect Rect, SKPoint Shoulder, SKPoint Hand, bool NearLeft);

    /// <summary>
    ///     Stands the mini copy beside the holder's hand, scaled uniformly to the doll box's height, with its near shoulder
    ///     joined to the hand by a raised arm.
    /// </summary>
    /// <param name="content">The mini's visible pixels.</param>
    /// <param name="box">The Toy Doll's visible pixels in the same frame.</param>
    /// <param name="holderCenterX">The holder's body centre, in the same coordinates as <paramref name="box" />.</param>
    /// <param name="holderEdgeX">
    ///     The holder's outermost visible pixel on the hand's row, on the mini's side, when known. The doll's box can start
    ///     inside the holder (facing away it overlaps the legs), so the hand is taken from the body's edge instead.
    /// </param>
    public static PlushHold HoldWithArm(SKRectI content, SKRectI box, float holderCenterX, float? holderEdgeX = null)
    {
        var scale = (float)box.Height / content.Height;
        var width = content.Width * scale;
        float height = box.Height;
        var nearLeft = holderCenterX < (box.Left + box.Right) / 2f;

        var hand = new SKPoint(
            holderEdgeX ?? (nearLeft ? box.Left + HAND_INSET : box.Right - HAND_INSET),
            box.Top + HAND_DROP);
        var left = nearLeft ? hand.X + MINI_GAP : hand.X - MINI_GAP - width;
        var top = hand.Y - (MINI_HEAD_ABOVE_HAND * height);
        var rect = new SKRect(left, top, left + width, top + height);
        var shoulder = new SKPoint(nearLeft ? rect.Left + 1 : rect.Right - 1, top + (MINI_SHOULDER * height));

        return new PlushHold(rect, shoulder, hand, nearLeft);
    }

    /// <summary>The hand's row: where the drawn arm meets the holder, <c>HAND_DROP</c> below the doll box's top.</summary>
    public static int HandRow(SKRectI box) => box.Top + (int)HAND_DROP;

    /// <summary>
    ///     The holder's outermost visible pixel on row <paramref name="y" /> (rightmost or leftmost) across its layers, each
    ///     drawn <c>OffsetX</c> px to the right. Null when no layer has a pixel there.
    /// </summary>
    public static int? OuterEdge(IEnumerable<(SKBitmap Bitmap, int OffsetX)> layers, int y, bool rightmost)
    {
        int? edge = null;

        foreach (var (bitmap, offsetX) in layers)
        {
            if ((y < 0) || (y >= bitmap.Height))
                continue;

            for (var i = 0; i < bitmap.Width; i++)
            {
                var x = rightmost ? bitmap.Width - 1 - i : i;

                if (bitmap.GetPixel(x, y).Alpha == 0)
                    continue;

                var at = x + offsetX;
                edge = edge is not { } e ? at : rightmost ? Math.Max(e, at) : Math.Min(e, at);

                break;
            }
        }

        return edge;
    }

    /// <summary>
    ///     The colour to draw the mini's raised arm in: its first visible pixel on the shoulder row, in from the side nearest
    ///     the holder (its sleeve or skin there). Null when that row is empty.
    /// </summary>
    public static SKColor? ArmColor(SKBitmap mini, SKRectI content, bool nearLeft)
    {
        var y = content.Top + (int)(MINI_SHOULDER * content.Height);

        for (var i = 0; i < content.Width; i++)
        {
            var x = nearLeft ? content.Left + i : content.Right - 1 - i;
            var pixel = mini.GetPixel(x, y);

            if (pixel.Alpha != 0)
                return pixel;
        }

        return null;
    }
}

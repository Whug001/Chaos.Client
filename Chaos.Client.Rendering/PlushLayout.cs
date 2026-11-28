#region
using SkiaSharp;
#endregion

namespace Chaos.Client.Rendering;

/// <summary>Where the mini copy of a held Plush goes inside the Toy Doll's box.</summary>
public static class PlushLayout
{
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
    ///     Scales <paramref name="content" /> uniformly so its height equals the box's, centres it horizontally on the box
    ///     and aligns its bottom with the box's bottom.
    /// </summary>
    public static SKRect Fit(SKRectI content, SKRectI box)
    {
        var scale = (float)box.Height / content.Height;
        var width = content.Width * scale;
        var left = ((box.Left + box.Right) / 2f) - (width / 2f);

        return new SKRect(left, box.Top, left + width, box.Bottom);
    }
}

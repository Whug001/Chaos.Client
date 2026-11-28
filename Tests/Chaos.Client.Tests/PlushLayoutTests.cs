using Chaos.Client.Rendering;
using FluentAssertions;
using SkiaSharp;

namespace Chaos.Client.Tests;

/// <summary><see cref="PlushLayout" />: where the mini copy of a held Plush goes inside the Toy Doll's box.</summary>
public class PlushLayoutTests
{
    [Test]
    public void OpaqueBounds_is_the_tight_box_of_visible_pixels()
    {
        using var bitmap = new SKBitmap(10, 10);
        bitmap.Erase(SKColors.Transparent);
        bitmap.SetPixel(2, 3, SKColors.Red);
        bitmap.SetPixel(5, 8, SKColors.Blue);

        PlushLayout.OpaqueBounds(bitmap).Should().Be(new SKRectI(2, 3, 6, 9));
    }

    [Test]
    public void OpaqueBounds_of_an_empty_bitmap_is_null()
    {
        using var bitmap = new SKBitmap(10, 10);
        bitmap.Erase(SKColors.Transparent);

        PlushLayout.OpaqueBounds(bitmap).Should().BeNull();
    }

    [Test]
    public void Fit_scales_to_the_box_height_centres_horizontally_and_aligns_the_bottom()
        => PlushLayout.Fit(new SKRectI(0, 0, 20, 40), new SKRectI(10, 10, 20, 30))
                      .Should()
                      .Be(new SKRect(10, 10, 20, 30));
}

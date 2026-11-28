using Chaos.Client.Rendering;
using Chaos.DarkAges.Definitions;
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
    public void Fit_gives_the_mini_a_fixed_height_centred_on_the_box_and_hung_from_its_top()
        => PlushLayout.Fit(new SKRectI(0, 0, 20, 40), new SKRectI(10, 10, 20, 30))
                      .Should()
                      .Be(new SKRect(10, 10, 20, 30));

    [Test]
    public void Fit_centres_a_narrower_mini_on_the_box()
        => PlushLayout.Fit(new SKRectI(0, 0, 10, 40), new SKRectI(10, 10, 30, 30))
                      .Should()
                      .Be(new SKRect(17.5f, 10, 22.5f, 30));

    //the front-facing doll's box is only 14 tall; the mini stays 20 tall (no shrinking or growing between frames), still
    //hung from the top of the box where the hand grips it
    [Test]
    public void Fit_keeps_the_same_size_when_the_dolls_box_is_shorter()
        => PlushLayout.Fit(new SKRectI(0, 0, 10, 40), new SKRectI(10, 53, 20, 67))
                      .Should()
                      .Be(new SKRect(12.5f, 53, 17.5f, 73));

    //an inward nudge moves the mini toward the holder's centre: right when the holder is to the right, left when not
    [Test]
    public void Fit_nudges_the_mini_toward_the_holder()
    {
        PlushLayout.Fit(new SKRectI(0, 0, 10, 40), new SKRectI(10, 53, 20, 67), holderCenterX: 0, inward: 3)
                   .Should()
                   .Be(new SKRect(9.5f, 53, 14.5f, 73));

        PlushLayout.Fit(new SKRectI(0, 0, 10, 40), new SKRectI(10, 53, 20, 67), holderCenterX: 50, inward: 3)
                   .Should()
                   .Be(new SKRect(15.5f, 53, 20.5f, 73));
    }

    private static readonly HeldPlush Plush = new(new AislingAppearance { Gender = Gender.Female });

    [Test]
    public void The_plush_is_drawn_over_the_Toy_Doll()
        => PlushLayout.ShouldDrawPlush(new AislingAppearance { Gender = Gender.Male, WeaponSprite = 167, HeldPlush = Plush })
                      .Should()
                      .BeTrue();

    [Test]
    public void The_plush_is_not_drawn_over_another_weapon()
        => PlushLayout.ShouldDrawPlush(new AislingAppearance { Gender = Gender.Male, WeaponSprite = 50, HeldPlush = Plush })
                      .Should()
                      .BeFalse();

    [Test]
    public void Nothing_is_drawn_without_a_held_plush()
        => PlushLayout.ShouldDrawPlush(new AislingAppearance { Gender = Gender.Male, WeaponSprite = 167 })
                      .Should()
                      .BeFalse();
}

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

    //the doll's box is 18x20 at (60,58); a 10x40 mini scales by 0.5 to 5x20. The hand is 2 px in from the box's
    //holder-side edge and 3 px below its top; the mini's near edge overlaps it by 2 px and its hand height (45% down) meets it.
    [Test]
    public void HoldByHand_hangs_the_mini_from_the_hand_on_a_holder_to_the_left()
        => PlushLayout.HoldByHand(new SKRectI(0, 0, 10, 40), new SKRectI(60, 58, 78, 78), holderCenterX: 55)
                      .Should()
                      .Be(new SKRect(60, 52, 65, 72));

    [Test]
    public void HoldByHand_mirrors_for_a_holder_to_the_right()
        => PlushLayout.HoldByHand(new SKRectI(0, 0, 10, 40), new SKRectI(60, 58, 78, 78), holderCenterX: 90)
                      .Should()
                      .Be(new SKRect(73, 52, 78, 72));

    private static SKBitmap Pixels(params (int X, int Y)[] points)
    {
        var bitmap = new SKBitmap(20, 20);
        bitmap.Erase(SKColors.Transparent);

        foreach (var (x, y) in points)
            bitmap.SetPixel(x, y, SKColors.Red);

        return bitmap;
    }

    [Test]
    public void RaisedHand_is_the_topmost_pixel_the_wave_adds()
    {
        //the idle body is a column at x 10; the wave adds an arm reaching up to (14,3)
        using var idle = Pixels((10, 2), (10, 3), (10, 4), (10, 5));
        using var wave = Pixels((10, 2), (10, 3), (10, 4), (10, 5), (13, 4), (14, 3));

        PlushLayout.RaisedHand(wave, idle).Should().Be(new SKPoint(14, 3));
    }

    [Test]
    public void RaisedHand_is_null_when_the_wave_changes_nothing()
    {
        using var idle = Pixels((10, 2), (10, 3));
        using var wave = Pixels((10, 2), (10, 3));

        PlushLayout.RaisedHand(wave, idle).Should().BeNull();
    }

    //a 10x40 mini (scale 0.5 into the 20-tall box) with its raised hand at (8,4), on its right side. The holder's hand is
    //at (62,61) when the holder is to the left of the box, (76,61) when to the right.
    [Test]
    public void HoldByRaisedHand_mirrors_the_mini_so_its_raised_hand_faces_a_holder_on_the_left()
    {
        var (rect, mirrored) = PlushLayout.HoldByRaisedHand(
            new SKRectI(0, 0, 10, 40), new SKPoint(8, 4), new SKRectI(60, 58, 78, 78), holderCenterX: 55);

        //mirrored, the hand sits 2 px in from the mini's left edge: left = 62 - 1, top = 61 - 2
        mirrored.Should().BeTrue();
        rect.Should().Be(new SKRect(61, 59, 66, 79));
    }

    [Test]
    public void HoldByRaisedHand_keeps_the_mini_when_its_raised_hand_already_faces_the_holder()
    {
        var (rect, mirrored) = PlushLayout.HoldByRaisedHand(
            new SKRectI(0, 0, 10, 40), new SKPoint(8, 4), new SKRectI(60, 58, 78, 78), holderCenterX: 90);

        mirrored.Should().BeFalse();
        rect.Should().Be(new SKRect(72, 59, 77, 79));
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

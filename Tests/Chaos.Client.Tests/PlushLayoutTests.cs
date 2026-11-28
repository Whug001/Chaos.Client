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

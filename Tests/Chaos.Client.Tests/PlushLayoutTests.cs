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

    //the doll's box is 18x20 at (60,58); a 10x40 mini scales by 0.5 to 5x20. The holder's hand is 2 px in from the box's
    //holder-side edge and 3 px below its top: (62,61), or (76,61) for a holder on the right. The mini stands 2 px out from
    //the hand with its head 10% of its height above it, and its near shoulder (30% down, 1 px in) reaches up to the hand.
    [Test]
    public void HoldWithArm_stands_the_mini_beside_a_holder_on_the_left_with_its_arm_up_to_the_hand()
    {
        var hold = PlushLayout.HoldWithArm(new SKRectI(0, 0, 10, 40), new SKRectI(60, 58, 78, 78), holderCenterX: 55);

        hold.Rect.Should().Be(new SKRect(64, 59, 69, 79));
        hold.Shoulder.Should().Be(new SKPoint(65, 65));
        hold.Hand.Should().Be(new SKPoint(62, 61));
        hold.NearLeft.Should().BeTrue();
    }

    [Test]
    public void HoldWithArm_mirrors_the_placement_for_a_holder_on_the_right()
    {
        var hold = PlushLayout.HoldWithArm(new SKRectI(0, 0, 10, 40), new SKRectI(60, 58, 78, 78), holderCenterX: 90);

        hold.Rect.Should().Be(new SKRect(69, 59, 74, 79));
        hold.Shoulder.Should().Be(new SKPoint(73, 65));
        hold.Hand.Should().Be(new SKPoint(76, 61));
        hold.NearLeft.Should().BeFalse();
    }

    [Test]
    public void ArmColor_is_the_first_visible_pixel_in_from_the_near_side_on_the_shoulder_row()
    {
        //content 4..12 x 0..10; the shoulder row is 3 (30% down). From the left the first pixel is blue at x 5; from the
        //right it is green at x 10.
        using var bitmap = new SKBitmap(20, 20);
        bitmap.Erase(SKColors.Transparent);
        bitmap.SetPixel(5, 3, SKColors.Blue);
        bitmap.SetPixel(8, 3, SKColors.Red);
        bitmap.SetPixel(10, 3, SKColors.Green);
        var content = new SKRectI(4, 0, 12, 10);

        PlushLayout.ArmColor(bitmap, content, nearLeft: true).Should().Be(SKColors.Blue);
        PlushLayout.ArmColor(bitmap, content, nearLeft: false).Should().Be(SKColors.Green);
    }

    [Test]
    public void ArmColor_is_null_on_an_empty_shoulder_row()
    {
        using var bitmap = new SKBitmap(20, 20);
        bitmap.Erase(SKColors.Transparent);

        PlushLayout.ArmColor(bitmap, new SKRectI(4, 0, 12, 10), nearLeft: true).Should().BeNull();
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

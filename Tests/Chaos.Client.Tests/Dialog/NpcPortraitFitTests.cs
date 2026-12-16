using Chaos.Client.Controls.World.Popups.Dialog;
using FluentAssertions;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Tests.Dialog;

/// <summary>
///     A giant creature sprite used as an NPC portrait (the Christmas tree you fall asleep talking to) is drawn at full
///     size around the tile anchor and covers the dialog text and Prev button. Only a sprite that would reach into the
///     dialog text/button area is scaled down, evenly, to fit the portrait tile.
/// </summary>
public sealed class NpcPortraitFitTests
{
    //portrait tile at the left of the bottom bar; the dialog text/button area sits to its right and below
    private static readonly Rectangle PortraitRect = new(10, 10, 100, 100);
    private static readonly Rectangle TextButtonArea = new(120, 60, 300, 90);

    [Test]
    public async Task A_small_sprite_that_stays_clear_of_the_text_is_drawn_exactly_as_before()
    {
        var natural = new Rectangle(40, 40, 40, 40);

        var dest = NpcSessionControl.PortraitDestination(PortraitRect, TextButtonArea, natural);

        dest.Should().Be(natural);

        await Task.CompletedTask;
    }

    [Test]
    public async Task A_huge_sprite_reaching_the_text_is_scaled_to_fit_the_portrait_rect()
    {
        //800x400 centred on the tile: reaches well into the text/button area
        var natural = new Rectangle(-340, -140, 800, 400);

        var dest = NpcSessionControl.PortraitDestination(PortraitRect, TextButtonArea, natural);

        //inside the portrait rect, centred in it, aspect ratio kept
        dest.Left.Should().BeGreaterThanOrEqualTo(PortraitRect.Left);
        dest.Top.Should().BeGreaterThanOrEqualTo(PortraitRect.Top);
        dest.Right.Should().BeLessThanOrEqualTo(PortraitRect.Right);
        dest.Bottom.Should().BeLessThanOrEqualTo(PortraitRect.Bottom);
        dest.Width.Should().Be(100);
        dest.Height.Should().Be(50);
        dest.X.Should().Be(PortraitRect.X);
        dest.Y.Should().Be(PortraitRect.Y + 25);
        (dest.Width / (double)dest.Height).Should().BeApproximately(2.0, 0.01);

        await Task.CompletedTask;
    }

    [Test]
    public async Task A_tall_huge_sprite_is_limited_by_the_portrait_height()
    {
        var natural = new Rectangle(-90, -340, 400, 800);

        var dest = NpcSessionControl.PortraitDestination(PortraitRect, TextButtonArea, natural);

        dest.Width.Should().Be(50);
        dest.Height.Should().Be(100);
        dest.X.Should().Be(PortraitRect.X + 25);
        dest.Y.Should().Be(PortraitRect.Y);

        await Task.CompletedTask;
    }

    [Test]
    public async Task A_big_sprite_that_still_misses_the_text_is_not_scaled()
    {
        //overflows the portrait tile upward, but never reaches the text/button area
        var natural = new Rectangle(30, -200, 60, 300);

        var dest = NpcSessionControl.PortraitDestination(PortraitRect, TextButtonArea, natural);

        dest.Should().Be(natural);

        await Task.CompletedTask;
    }

    [Test]
    public async Task A_small_offset_sprite_overlapping_the_text_keeps_its_size_and_is_centred_in_the_tile()
    {
        //40x40 sprite shifted by its frame offset so it reaches into the text/button area,
        //even though it is small enough to fit the portrait tile at natural size
        var natural = new Rectangle(90, 40, 40, 40);

        var dest = NpcSessionControl.PortraitDestination(PortraitRect, TextButtonArea, natural);

        //never scaled up, and centred inside the portrait rect
        dest.Width.Should().Be(natural.Width);
        dest.Height.Should().Be(natural.Height);
        dest.X.Should().Be(PortraitRect.X + (PortraitRect.Width - natural.Width) / 2);
        dest.Y.Should().Be(PortraitRect.Y + (PortraitRect.Height - natural.Height) / 2);
        dest.Should().NotBe(natural);

        await Task.CompletedTask;
    }
}

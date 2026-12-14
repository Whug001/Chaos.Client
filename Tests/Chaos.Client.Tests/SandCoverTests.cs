using Chaos.Client.Controls.World.Popups.Rubbing;
using FluentAssertions;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Tests;

/// <summary>The rubbing window's sand: starts whole, a brush clears a disc, the same seed lays the same grain.</summary>
public class SandCoverTests
{
    [Test]
    public void Sand_starts_whole_and_a_brush_clears_a_disc()
    {
        var s = new SandCover(100, 40, seed: 3);
        s.ClearedFraction.Should().Be(0);
        s.Brush(new Point(50, 20), radius: 10);
        s.IsCleared(50, 20).Should().BeTrue();
        s.IsCleared(70, 20).Should().BeFalse();
        s.ClearedFraction.Should().BeInRange(0.05f, 0.1f);
    }

    [Test]
    public void The_same_seed_lays_the_same_sand()
        => new SandCover(30, 30, 9).Grain(4, 4).Should().Be(new SandCover(30, 30, 9).Grain(4, 4));

    [Test]
    public void A_brush_at_the_edge_stays_inside_the_slab()
    {
        var s = new SandCover(20, 20, 1);
        s.Brush(new Point(-3, 25), radius: 10);
        s.ClearedFraction.Should().BeGreaterThan(0f);
        s.IsCleared(-1, 0).Should().BeFalse();
    }
}

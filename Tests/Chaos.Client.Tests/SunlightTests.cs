using Chaos.Client.Systems;
using Chaos.Geometry.Abstractions.Definitions;
using FluentAssertions;

namespace Chaos.Client.Tests;

public class SunlightTests
{
    [Test]
    public void Beam_tiles_and_the_mirror_they_touch_light_three_tiles()
        => Sunlight.Find([(515, 4, 5)], [(1532, Direction.Up, 5, 5)]).Should().BeEquivalentTo([(4, 5, 3), (5, 5, 3)]);

    [Test]
    public void A_dark_mirror_and_a_dull_disc_give_no_light()
        => Sunlight.Find([], [(1532, Direction.Up, 5, 5), (1534, Direction.Up, 9, 9)]).Should().BeEmpty();

    [Test]
    public void A_blazing_disc_lights_three_tiles()
        => Sunlight.Find([], [(1534, Direction.Right, 9, 9)]).Should().Equal((9, 9, 3));

    [Test]
    public void A_safe_step_is_a_faint_trail() => Sunlight.Find([(520, 2, 2)], []).Should().Equal((2, 2, 1));

    [Test]
    public void The_sun_shaft_lights_three_tiles() => Sunlight.Find([(517, 1, 1)], []).Should().Equal((1, 1, 3));

    [Test]
    public void A_diagonal_beam_does_not_light_a_mirror()
        => Sunlight.Find([(516, 4, 4)], [(1532, Direction.Up, 5, 5)]).Should().Equal((4, 4, 3));

    [Test]
    public void A_tile_with_two_beam_effects_lights_once()
        => Sunlight.Find([(515, 4, 5), (516, 4, 5), (515, 4, 5)], []).Should().Equal((4, 5, 3));

    [Test]
    public void A_mirror_touching_two_beam_tiles_lights_once()
        => Sunlight.Find([(515, 4, 5), (516, 6, 5)], [(1532, Direction.Up, 5, 5)]).Should().BeEquivalentTo([(4, 5, 3), (6, 5, 3), (5, 5, 3)]);
}

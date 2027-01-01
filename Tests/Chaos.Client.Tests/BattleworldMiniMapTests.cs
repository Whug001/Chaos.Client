using Chaos.Client.Controls.World;
using Chaos.Client.Rendering;
using FluentAssertions;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Tests;

/// <summary>The mini-map's pixels: where tiles land, and what the safe zone does to them.</summary>
public sealed class BattleworldMiniMapTests
{
    private const int Size = 96;
    private static readonly Color Grass = new(40, 90, 30);
    private static readonly Color Wall = new(200, 200, 200);

    private static BattleworldMiniMapPainter Painter(Action<Color[]>? change = null)
    {
        var tiles = Enumerable.Repeat(Grass, Size * Size).ToArray();
        change?.Invoke(tiles);

        return new BattleworldMiniMapPainter(Size, Size, tiles);
    }

    private static Color At(BattleworldMiniMapPainter painter, Color[] pixels, int tileX, int tileY)
    {
        var at = painter.Project(tileX, tileY);

        return pixels[(int)at.Y * BattleworldMiniMapPainter.WIDTH + (int)at.X];
    }

    [Test]
    public void The_map_is_turned_like_the_world_and_fits()
    {
        var painter = Painter();
        var north = painter.Project(0, 0);
        var east = painter.Project(Size - 1, 0);
        var south = painter.Project(Size - 1, Size - 1);
        var west = painter.Project(0, Size - 1);

        north.X.Should().BeApproximately(BattleworldMiniMapPainter.WIDTH / 2f, 0.01f);
        south.X.Should().BeApproximately(north.X, 0.01f);
        north.Y.Should().BeLessThan(east.Y).And.BeGreaterThan(0);
        south.Y.Should().BeGreaterThan(east.Y).And.BeLessThan(BattleworldMiniMapPainter.HEIGHT);
        east.Y.Should().BeApproximately(west.Y, 0.01f);
        west.X.Should().BeGreaterThan(0);
        east.X.Should().BeLessThan(BattleworldMiniMapPainter.WIDTH);
    }

    [Test]
    public void Ground_fills_the_diamond_and_nothing_else()
    {
        var painter = Painter();
        var pixels = painter.Paint(null);

        pixels[0].A.Should().Be(0, "the corners stay clear for the world behind");
        pixels[^1].A.Should().Be(0);
        At(painter, pixels, 48, 48).Should().Be(Grass);
        At(painter, pixels, 0, 0).Should().Be(BattleworldMiniMapPainter.FrameColor);
    }

    [Test]
    public void A_wall_shows_where_it_stands()
    {
        var painter = Painter(tiles =>
        {
            for (var i = 30; i < 40; i++)
                tiles[20 * Size + i] = tiles[21 * Size + i] = Wall;
        });
        var pixels = painter.Paint(null);

        At(painter, pixels, 35, 20).R.Should().BeGreaterThan(100);
        At(painter, pixels, 35, 26).Should().Be(Grass);
    }

    [Test]
    public void The_zone_tints_what_is_outside_and_draws_both_borders()
    {
        var painter = Painter();
        var pixels = painter.Paint(new MiniMapZone(48, 48, 30, 20));

        At(painter, pixels, 48, 48).Should().Be(Grass);
        At(painter, pixels, 48, 23).Should().Be(Grass, "between the borders is still safe");
        At(painter, pixels, 48, 10).B.Should().BeGreaterThan(100);
        pixels.Should().Contain(BattleworldMiniMapPainter.BorderColor).And.Contain(BattleworldMiniMapPainter.NextBorderColor);
        painter.Paint(null).Should().NotContain(BattleworldMiniMapPainter.BorderColor, "painting never spoils the ground");
    }

    [Test]
    public void A_zone_larger_than_the_map_and_one_of_nothing_are_fine()
    {
        var painter = Painter();

        painter.Paint(new MiniMapZone(48, 48, 68, null)).Should().NotContain(BattleworldMiniMapPainter.BorderColor);
        At(painter, painter.Paint(new MiniMapZone(48, 48, 0, null)), 48, 40).B.Should().BeGreaterThan(100);
    }

    [Test]
    public void In_a_house_the_map_still_shows_the_battlefield_with_the_player_at_the_door()
    {
        //door (60, 70) outside is exit (47, 214) inside: the zone around (48, 48) is shown in the room around (35, 192)
        var place = new MiniMapPlace(96, 96, true, new Point(60, 70), new Point(47, 214));

        place.Player(new Point(50, 210)).Should().Be(new Point(60, 70));
        place.Zone(new MiniMapZone(35, 192, 30, 20)).Should().Be(new MiniMapZone(48, 48, 30, 20));

        var outside = place with { Inside = false };
        outside.Player(new Point(50, 40)).Should().Be(new Point(50, 40));
        outside.Zone(new MiniMapZone(48, 48, 30, null)).Should().Be(new MiniMapZone(48, 48, 30, null));
    }

    [Test]
    public void A_dark_room_is_lit_around_the_player_and_nearly_black_far_away()
    {
        RoomGloom.AlphaAt(300, 150, 600, 300).Should().Be(RoomGloom.NEAR_ALPHA);
        RoomGloom.AlphaAt(0, 150, 600, 300).Should().BeInRange(0.6f, RoomGloom.FAR_ALPHA);
        RoomGloom.AlphaAt(0, 0, 600, 300).Should().Be(RoomGloom.FAR_ALPHA);
        RoomGloom.AlphaAt(200, 150, 600, 300).Should().BeApproximately(RoomGloom.AlphaAt(400, 150, 600, 300), 0.001f);
    }

    [Test]
    public void Only_the_open_ground_is_painted()
    {
        var tiles = new Color[3 * 4];
        tiles[1 * 3 + 1] = Wall;
        tiles[3 * 3 + 2] = Grass;

        var cropped = new MiniMapPlace(2, 2, false, Point.Zero, Point.Zero).Crop(tiles, 3);

        cropped.Should().Equal(default, default, default, Wall);
    }
}

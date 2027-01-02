using Chaos.Client.Controls.World.Popups.Tcg;
using Chaos.Client.Rendering.Definitions;
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Tests;

public sealed class TcgCardStatsTests
{
    private static TcgCatalogCardView Card(byte attack = 3, byte health = 12)
        => new(
            "imp",
            "Imp",
            TcgElement.Water,
            TcgRarity.Rare,
            TcgCardType.Creature,
            1,
            0,
            0,
            0,
            0,
            0,
            0,
            attack,
            health,
            TcgKeyword.None,
            string.Empty,
            TcgArtKind.Creature,
            206,
            TcgTargetKind.None,
            7);

    private static List<(string Text, Color Color, Point At)> Pieces(
        int scale,
        TcgFaceArt art,
        byte attack = 3,
        byte health = 12)
    {
        var pieces = new List<(string Text, Color Color, Point At)>();

        TcgCardFace.LayOutStats(Card(attack, health), scale, art, (text, color, at) => pieces.Add((text, color, at)));

        return pieces;
    }

    [Test]
    [Arguments(TcgFaceArt.Sprite, 1)]
    [Arguments(TcgFaceArt.Sprite, 2)]
    [Arguments(TcgFaceArt.Normal, 1)]
    [Arguments(TcgFaceArt.Normal, 2)]
    [Arguments(TcgFaceArt.Extended, 1)]
    [Arguments(TcgFaceArt.Extended, 2)]
    public void Non_full_faces_are_just_the_two_numbers_at_the_usual_places(TcgFaceArt art, int scale)
    {
        var attack = new Point(scale == 1 ? 4 : 8, scale == 1 ? 70 : 150);
        var health = new Point(scale == 1 ? 44 : 100, scale == 1 ? 70 : 150);

        Pieces(scale, art)
            .Should()
            .Equal(
                ("3", LegendColors.Orange, attack),
                ("12", LegendColors.Red, health));
    }

    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public void Full_faces_put_eight_black_pieces_around_each_number_first(int scale)
    {
        var pieces = Pieces(scale, TcgFaceArt.Full);
        var attack = new Point(scale == 1 ? 4 : 8, scale == 1 ? 70 : 150);
        var health = new Point(scale == 1 ? 44 : 100, scale == 1 ? 70 : 150);

        pieces.Should().HaveCount(18);
        OutlinedAround(pieces, 0, "3", LegendColors.Orange, attack);
        OutlinedAround(pieces, 9, "12", LegendColors.Red, health);
    }

    [Test]
    [Arguments((byte)5, (byte)7, 1, 50)]
    [Arguments((byte)5, (byte)7, 2, 106)]
    [Arguments((byte)9, (byte)123, 1, 38)]
    [Arguments((byte)9, (byte)123, 2, 94)]
    public void Given_stats_are_drawn_as_given_and_health_keeps_its_right_edge(
        byte attack,
        byte health,
        int scale,
        int healthX)
    {
        var pieces = Pieces(scale, TcgFaceArt.Normal, attack, health);
        var left = new Point(scale == 1 ? 4 : 8, scale == 1 ? 70 : 150);

        pieces.Should().Equal(
            (attack.ToString(), LegendColors.Orange, left),
            (health.ToString(), LegendColors.Red, new Point(healthX, left.Y)));
        (pieces[1].At.X + (pieces[1].Text.Length * 6)).Should().Be(scale == 1 ? 56 : 112);
    }

    private static void OutlinedAround(
        IReadOnlyList<(string Text, Color Color, Point At)> pieces,
        int start,
        string text,
        Color color,
        Point centre)
    {
        var neighbours = new List<Point>();

        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++)
            if ((dx != 0) || (dy != 0))
                neighbours.Add(new Point(centre.X + dx, centre.Y + dy));

        var outline = pieces.Skip(start).Take(8).ToList();

        outline.Should().HaveCount(8);
        outline.Select(piece => piece.Text).Should().AllBeEquivalentTo(text);
        outline.Select(piece => piece.Color).Should().AllBeEquivalentTo(Color.Black);
        outline.Select(piece => piece.At).Should().BeEquivalentTo(neighbours);
        pieces[start + 8].Should().Be((text, color, centre));
    }
}

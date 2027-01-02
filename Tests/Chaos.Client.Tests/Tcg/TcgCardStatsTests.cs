using Chaos.Client.Controls.World.Popups.Tcg;
using Chaos.Client.Rendering.Definitions;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Tests;

public sealed class TcgCardStatsTests
{
    private static TcgCatalogCardView Card()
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
            3,
            12,
            TcgKeyword.None,
            string.Empty,
            TcgArtKind.Creature,
            206,
            TcgTargetKind.None,
            7);

    private static List<(string Text, Color Color, Point At)> Pieces(int scale, bool outlined)
    {
        var pieces = new List<(string Text, Color Color, Point At)>();

        TcgCardFace.LayOutStats(Card(), scale, outlined, (text, color, at) => pieces.Add((text, color, at)));

        return pieces;
    }

    [Test]
    public void Not_outlined_at_1x_is_just_the_two_numbers_at_the_usual_places()
    {
        Pieces(1, false)
            .Should()
            .Equal(
                ("3", LegendColors.Orange, new Point(4, 70)),
                ("12", LegendColors.Red, new Point(44, 70)));
    }

    [Test]
    public void Not_outlined_at_2x_is_just_the_two_numbers_at_the_usual_places()
    {
        Pieces(2, false)
            .Should()
            .Equal(
                ("3", LegendColors.Orange, new Point(8, 150)),
                ("12", LegendColors.Red, new Point(100, 150)));
    }

    [Test]
    public void Outlined_at_1x_puts_eight_black_pieces_around_each_number_first()
    {
        var pieces = Pieces(1, true);

        pieces.Should().HaveCount(18);
        OutlinedAround(pieces, 0, "3", LegendColors.Orange, new Point(4, 70));
        OutlinedAround(pieces, 9, "12", LegendColors.Red, new Point(44, 70));
    }

    [Test]
    public void Outlined_at_2x_puts_eight_black_pieces_around_each_number_first()
    {
        var pieces = Pieces(2, true);

        pieces.Should().HaveCount(18);
        OutlinedAround(pieces, 0, "3", LegendColors.Orange, new Point(8, 150));
        OutlinedAround(pieces, 9, "12", LegendColors.Red, new Point(100, 150));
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

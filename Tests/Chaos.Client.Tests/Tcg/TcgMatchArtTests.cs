#region
using Chaos.Client.Controls.World.Popups.Tcg.Match;
using Chaos.DarkAges.Definitions;
using FluentAssertions;
#endregion

namespace Chaos.Client.Tests;

public sealed class TcgMatchArtTests
{
    [Test]
    public void Playmat_file_name_is_three_digits()
        => TcgMatchArt.PlaymatFile(4).Should().Be("tcgmat004.spf");

    [Test]
    public void Missing_playmat_draws_the_table_only()
        => TcgMatchArt.PlaymatPresent(4).Should().BeFalse();

    [Test]
    public void Gem_frames_keep_the_old_meaning_and_put_light_and_dark_at_the_end()
    {
        TcgMatchWindow.GemFrame(TcgElement.Neutral, false).Should().Be(0);
        TcgMatchWindow.GemFrame(TcgElement.Neutral, true).Should().Be(5);
        TcgMatchWindow.GemFrame(TcgElement.Fire, false).Should().Be(1);
        TcgMatchWindow.GemFrame(TcgElement.Fire, true).Should().Be(6);
        TcgMatchWindow.GemFrame(TcgElement.Water, false).Should().Be(2);
        TcgMatchWindow.GemFrame(TcgElement.Water, true).Should().Be(7);
        TcgMatchWindow.GemFrame(TcgElement.Wind, false).Should().Be(3);
        TcgMatchWindow.GemFrame(TcgElement.Wind, true).Should().Be(8);
        TcgMatchWindow.GemFrame(TcgElement.Earth, false).Should().Be(4);
        TcgMatchWindow.GemFrame(TcgElement.Earth, true).Should().Be(9);
        TcgMatchWindow.GemFrame(TcgElement.Light, false).Should().Be(10);
        TcgMatchWindow.GemFrame(TcgElement.Light, true).Should().Be(12);
        TcgMatchWindow.GemFrame(TcgElement.Dark, false).Should().Be(11);
        TcgMatchWindow.GemFrame(TcgElement.Dark, true).Should().Be(13);
    }

    [Test]
    public void A_gem_file_with_10_frames_draws_a_square_for_light_and_dark()
    {
        //frames 10-13 do not exist yet in a 10-frame file; the old frames 0-9 all do
        foreach (var element in new[] { TcgElement.Neutral, TcgElement.Fire, TcgElement.Water, TcgElement.Wind, TcgElement.Earth })
        {
            TcgMatchWindow.GemNeedsSquare(element, false, 10).Should().BeFalse(element.ToString());
            TcgMatchWindow.GemNeedsSquare(element, true, 10).Should().BeFalse(element.ToString());
        }

        TcgMatchWindow.GemNeedsSquare(TcgElement.Light, false, 10).Should().BeTrue();
        TcgMatchWindow.GemNeedsSquare(TcgElement.Light, true, 10).Should().BeTrue();
        TcgMatchWindow.GemNeedsSquare(TcgElement.Dark, false, 10).Should().BeTrue();
        TcgMatchWindow.GemNeedsSquare(TcgElement.Dark, true, 10).Should().BeTrue();
    }

    [Test]
    public void A_gem_file_with_11_frames_has_only_lit_light()
    {
        TcgMatchWindow.GemNeedsSquare(TcgElement.Light, false, 11).Should().BeFalse();
        TcgMatchWindow.GemNeedsSquare(TcgElement.Dark, false, 11).Should().BeTrue();
        TcgMatchWindow.GemNeedsSquare(TcgElement.Light, true, 11).Should().BeTrue();
        TcgMatchWindow.GemNeedsSquare(TcgElement.Dark, true, 11).Should().BeTrue();
    }

    [Test]
    public void A_gem_file_with_12_frames_has_lit_light_and_lit_dark()
    {
        TcgMatchWindow.GemNeedsSquare(TcgElement.Light, false, 12).Should().BeFalse();
        TcgMatchWindow.GemNeedsSquare(TcgElement.Dark, false, 12).Should().BeFalse();
        TcgMatchWindow.GemNeedsSquare(TcgElement.Light, true, 12).Should().BeTrue();
        TcgMatchWindow.GemNeedsSquare(TcgElement.Dark, true, 12).Should().BeTrue();
    }

    [Test]
    public void A_gem_file_with_13_frames_has_dimmed_light_but_not_dimmed_dark()
    {
        TcgMatchWindow.GemNeedsSquare(TcgElement.Light, false, 13).Should().BeFalse();
        TcgMatchWindow.GemNeedsSquare(TcgElement.Dark, false, 13).Should().BeFalse();
        TcgMatchWindow.GemNeedsSquare(TcgElement.Light, true, 13).Should().BeFalse();
        TcgMatchWindow.GemNeedsSquare(TcgElement.Dark, true, 13).Should().BeTrue();
    }

    [Test]
    public void A_gem_file_with_14_frames_has_every_gem()
    {
        foreach (var element in Enum.GetValues<TcgElement>())
        {
            TcgMatchWindow.GemNeedsSquare(element, false, 14).Should().BeFalse(element.ToString());
            TcgMatchWindow.GemNeedsSquare(element, true, 14).Should().BeFalse(element.ToString());
        }
    }

    [Test]
    public void Every_gem_frame_is_different()
    {
        var frames = Enum.GetValues<TcgElement>()
                         .SelectMany(element => new[] { TcgMatchWindow.GemFrame(element, false), TcgMatchWindow.GemFrame(element, true) })
                         .ToList();

        frames.Should().HaveCount(14);
        frames.Should().OnlyHaveUniqueItems();
    }
}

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
    public void Every_gem_frame_is_different()
    {
        var frames = Enum.GetValues<TcgElement>()
                         .SelectMany(element => new[] { TcgMatchWindow.GemFrame(element, false), TcgMatchWindow.GemFrame(element, true) })
                         .ToList();

        frames.Should().HaveCount(14);
        frames.Should().OnlyHaveUniqueItems();
    }
}

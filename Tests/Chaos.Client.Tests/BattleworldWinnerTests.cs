using Chaos.Client.Controls.World;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Tests;

/// <summary>The banner at the end of a match: where it stands, how it fits and when it goes.</summary>
public sealed class BattleworldWinnerTests
{
    private static readonly Rectangle View = new(0, 0, 640, 310);
    private DateTime Now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);

    private BattleworldWinnerControl Banner(string title, string detail = "2 eliminations")
    {
        var banner = new BattleworldWinnerControl(View) { Clock = () => Now };
        banner.Show(new BattleworldWinner { Won = true, Title = title, Detail = detail });

        return banner;
    }

    [Test]
    public void It_stands_centred_above_the_player_and_takes_no_clicks()
    {
        var banner = Banner("Dose wins the Royale!");
        banner.Visible.Should().BeTrue();
        banner.TitleScale.Should().Be(2);
        banner.IsHitTestVisible.Should().BeFalse();
        (banner.X + (banner.Width / 2)).Should().BeInRange(319, 321);
        (banner.Y + banner.Height).Should().BeLessThan(View.Height / 2);
    }

    [Test]
    public void Long_text_gets_smaller_and_then_shorter_but_never_leaves_the_view()
    {
        var smaller = Banner(new string('a', 60));
        smaller.TitleScale.Should().Be(1);
        smaller.Title.Should().HaveLength(60);

        var shorter = Banner("Team 1 wins the Royale!", string.Join(", ", Enumerable.Repeat("Somebodylong", 12)));
        shorter.Detail.Should().EndWith("...");
        shorter.X.Should().BeGreaterThanOrEqualTo(0);
        (shorter.X + shorter.Width).Should().BeLessThanOrEqualTo(View.Width);
    }

    [Test]
    public void It_goes_when_cleared_or_when_no_map_follows()
    {
        var banner = Banner("Dose wins the Royale!");
        Now += BattleworldWinnerControl.Lifetime - TimeSpan.FromSeconds(1);
        banner.Update(new GameTime());
        banner.Visible.Should().BeTrue();
        Now += TimeSpan.FromSeconds(1);
        banner.Update(new GameTime());
        banner.Visible.Should().BeFalse();

        banner = Banner("Dose wins the Royale!");
        banner.Clear();
        banner.Visible.Should().BeFalse();
    }
}

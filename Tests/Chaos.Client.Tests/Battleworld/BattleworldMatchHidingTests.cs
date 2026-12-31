using System.Reflection;
using Chaos.Client.ViewModel.Battleworld;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
using Step = Chaos.Client.ViewModel.Battleworld.BattleworldMatchHiding.Step;

namespace Chaos.Client.Tests.Battleworld;

public class BattleworldMatchHidingTests
{
    [Test]
    public void An_open_window_steps_aside_for_the_match_and_comes_back_after_it()
    {
        var hiding = new BattleworldMatchHiding();
        hiding.OnActivity(BattleworldActivityType.Queued, true).Should().Be(Step.None);
        hiding.OnActivity(BattleworldActivityType.Match, true).Should().Be(Step.Hide);
        hiding.OnActivity(BattleworldActivityType.Match, false).Should().Be(Step.None);
        hiding.OnActivity(BattleworldActivityType.None, false).Should().Be(Step.Show);
        hiding.OnActivity(BattleworldActivityType.None, true).Should().Be(Step.None);
    }

    [Test]
    public void A_window_opened_during_the_match_stays_open()
    {
        var hiding = new BattleworldMatchHiding();
        hiding.OnActivity(BattleworldActivityType.Watching, true).Should().Be(Step.Hide);
        hiding.OnActivity(BattleworldActivityType.Watching, true).Should().Be(Step.None);
        hiding.OnActivity(BattleworldActivityType.None, true).Should().Be(Step.None);
    }

    [Test]
    public void A_window_the_player_opens_and_closes_during_the_match_stays_closed_after_it()
    {
        var hiding = new BattleworldMatchHiding();
        hiding.OnActivity(BattleworldActivityType.Match, true).Should().Be(Step.Hide);
        hiding.HiddenByMatch.Should().BeTrue();
        hiding.NoteExternalShow();
        hiding.NoteExternalHide();
        hiding.HiddenByMatch.Should().BeFalse("the player closed it, so the match no longer owns it");
        hiding.OnActivity(BattleworldActivityType.None, false).Should().Be(Step.None, "it must not reopen when the match ends");
    }

    [Test]
    public void A_window_the_server_opens_and_closes_during_the_match_stays_closed_after_it()
    {
        var hiding = new BattleworldMatchHiding();
        hiding.OnActivity(BattleworldActivityType.Watching, true).Should().Be(Step.Hide);
        hiding.NoteExternalShow();
        hiding.NoteExternalHide();
        hiding.OnActivity(BattleworldActivityType.None, false).Should().Be(Step.None);
    }

    [Test]
    public void A_cancelled_match_does_not_reopen_a_window_the_player_closed()
    {
        var hiding = new BattleworldMatchHiding();
        hiding.OnActivity(BattleworldActivityType.Queued, true).Should().Be(Step.None);
        hiding.OnActivity(BattleworldActivityType.Match, true).Should().Be(Step.Hide);
        hiding.NoteExternalShow();
        hiding.NoteExternalHide();
        hiding.OnActivity(BattleworldActivityType.Queued, false).Should().Be(Step.None, "a cancelled match ends like a finished one");
    }

    [Test]
    public void Reconnecting_mid_match_forgets_the_hidden_window()
    {
        var hiding = new BattleworldMatchHiding();
        hiding.OnActivity(BattleworldActivityType.Match, true).Should().Be(Step.Hide);
        hiding.Reset();
        hiding.HiddenByMatch.Should().BeFalse();
        hiding.OnActivity(BattleworldActivityType.Match, false).Should().Be(Step.None);
        hiding.OnActivity(BattleworldActivityType.None, false).Should().Be(Step.None);

        //and a window opened and closed after the reconnect is not the match's to reopen either
        hiding.OnActivity(BattleworldActivityType.Match, false).Should().Be(Step.None);
        hiding.NoteExternalShow();
        hiding.NoteExternalHide();
        hiding.OnActivity(BattleworldActivityType.None, false).Should().Be(Step.None);
    }

    [Test]
    public void A_server_close_packet_clears_hidden_by_match_on_the_screen()
    {
        var screen = new Chaos.Client.Screens.WorldScreen();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var hiding = (BattleworldMatchHiding)typeof(Chaos.Client.Screens.WorldScreen).GetField("BattleworldMatchHiding", flags)!.GetValue(screen)!;

        hiding.OnActivity(BattleworldActivityType.Match, true).Should().Be(Step.Hide);
        hiding.HiddenByMatch.Should().BeTrue();

        typeof(Chaos.Client.Screens.WorldScreen).GetMethod("HandleBattleworldDisplay", flags)!
            .Invoke(screen, [new BattleworldDisplayArgs { Type = BattleworldDisplayType.Close }]);

        hiding.HiddenByMatch.Should().BeFalse("the server closed it, so the match no longer owns it");
        hiding.OnActivity(BattleworldActivityType.None, false).Should().Be(Step.None);
    }

    [Test]
    public void A_window_closed_before_the_match_stays_closed_and_a_new_connection_forgets()
    {
        var hiding = new BattleworldMatchHiding();
        hiding.OnActivity(BattleworldActivityType.Match, false).Should().Be(Step.None);
        hiding.OnActivity(BattleworldActivityType.None, false).Should().Be(Step.None);
        hiding.OnActivity(BattleworldActivityType.Match, true).Should().Be(Step.Hide);
        hiding.Reset();
        hiding.OnActivity(BattleworldActivityType.None, false).Should().Be(Step.None);
    }
}

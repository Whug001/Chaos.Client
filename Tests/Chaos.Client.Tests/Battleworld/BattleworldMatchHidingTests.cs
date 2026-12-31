using Chaos.Client.ViewModel.Battleworld;
using Chaos.DarkAges.Definitions;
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

using Chaos.Client.Controls.World.Popups.Tcg.Match;
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Client;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
using static Chaos.Client.Tests.TcgMatchFixtures;

namespace Chaos.Client.Tests;

public sealed class TcgAutoPassTests
{
    [Test]
    public void Respond_passes_with_no_hand_or_only_non_instants()
    {
        TcgMatchRules.AutoPassAction(Board(TcgDecision.Respond), Lookup)!.Type.Should().Be(TcgActionType.Pass);

        var board = Board(TcgDecision.Respond, mana: [Mana(1, TcgElement.Fire)], theirs: [Creature(9, "bear")]);
        board.Players[0].Hand.Add(new TcgCardView(1, "bear"));
        TcgMatchRules.AutoPassAction(board, Lookup)!.Type.Should().Be(TcgActionType.Pass);

        board.Players[0].Hand.Clear();
        board.Players[0].Hand.Add(new TcgCardView(2, "heal"));
        TcgMatchRules.AutoPassAction(board, Lookup)!.Type.Should().Be(TcgActionType.Pass);
    }

    [Test]
    public void Respond_passes_when_instant_is_unaffordable_and_waits_when_it_can_answer()
    {
        var board = Board(TcgDecision.Respond, theirs: [Creature(9, "bear")]);
        board.Players[0].Hand.Add(new TcgCardView(1, "bolt"));
        TcgMatchRules.AutoPassAction(board, Lookup)!.Type.Should().Be(TcgActionType.Pass);

        board.Players[0].Mana.Add(Mana(1, TcgElement.Fire));
        TcgMatchRules.AutoPassAction(board, Lookup).Should().BeNull();
    }

    [Test]
    public void Spectators_never_auto_pass_or_see_the_passing_line()
    {
        var board = Board(TcgDecision.Respond);
        board.Spectating = true;

        TcgMatchRules.AutoPassAction(board, Lookup).Should().BeNull();
        TcgMatchWindow.PhaseOverride(board, new TcgMatchInput(Lookup), "Bo", false, Lookup).Should().NotBe("No response possible. Passing...");
    }

    [Test]
    public void Block_passes_when_no_creature_can_block()
    {
        var noCreatures = Board(TcgDecision.Block, theirs: [Creature(9, "bear")]);
        noCreatures.Attackers.Add(9);
        var noCreaturesAction = TcgMatchRules.AutoPassAction(noCreatures, Lookup)!;
        noCreaturesAction.Type.Should().Be(TcgActionType.DeclareBlockers);
        noCreaturesAction.Blocks.Should().BeEmpty();

        var tapped = Board(TcgDecision.Block, mine: [Creature(1, "bear", tapped: true)], theirs: [Creature(9, "bear")]);
        tapped.Attackers.Add(9);
        TcgMatchRules.AutoPassAction(tapped, Lookup)!.Blocks.Should().BeEmpty();

        var flyer = Board(TcgDecision.Block, mine: [Creature(1, "bear")], theirs: [Creature(9, "drake")]);
        flyer.Attackers.Add(9);
        TcgMatchRules.AutoPassAction(flyer, Lookup)!.Blocks.Should().BeEmpty();
    }

    [Test]
    public void Block_waits_when_a_creature_can_block()
    {
        var board = Board(TcgDecision.Block, mine: [Creature(1, "bear")], theirs: [Creature(9, "bear")]);
        board.Attackers.Add(9);

        TcgMatchRules.AutoPassAction(board, Lookup).Should().BeNull();
    }

    [Test]
    public void Does_not_auto_act_for_opponent_main_or_rejected_decisions()
    {
        TcgMatchRules.AutoPassAction(Board(TcgDecision.Respond, decider: TcgSeat.B), Lookup).Should().BeNull();
        TcgMatchRules.AutoPassAction(Board(TcgDecision.Main), Lookup).Should().BeNull();

        var rejected = Board(TcgDecision.Respond);
        rejected.Rejected = TcgRejectReason.CannotPay;
        TcgMatchRules.AutoPassAction(rejected, Lookup).Should().BeNull();

        TcgMatchRules.AutoPassAction(Board(phase: TcgPhase.Ended, decision: TcgDecision.Respond), Lookup).Should().BeNull();
        TcgMatchRules.AutoPassAction(Board(TcgDecision.Redraw), Lookup).Should().BeNull();
        TcgMatchRules.AutoPassAction(Board(TcgDecision.DamageOrder), Lookup).Should().BeNull();

        var spectator = Board(TcgDecision.Respond);
        spectator.Players.RemoveAt(1);
        TcgMatchRules.AutoPassAction(spectator, Lookup).Should().BeNull();
    }

    [Test]
    public void Shows_auto_pass_reason_in_the_phase_line()
    {
        var respond = Board(TcgDecision.Respond);
        TcgMatchWindow.PhaseOverride(respond, new TcgMatchInput(Lookup), "Bo", false, Lookup)
                      .Should().Be("No response possible. Passing...");

        var block = Board(TcgDecision.Block, theirs: [Creature(9, "bear")]);
        block.Attackers.Add(9);
        TcgMatchWindow.PhaseOverride(block, new TcgMatchInput(Lookup), "Bo", false, Lookup)
                      .Should().Be("No creature can block. Passing...");
    }
}

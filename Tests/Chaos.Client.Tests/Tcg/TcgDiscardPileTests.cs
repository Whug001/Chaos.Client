#region
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
using static Chaos.Client.Tests.TcgMatchFixtures;
#endregion

namespace Chaos.Client.Tests;

public sealed class TcgDiscardPileTests
{
    [Test]
    public void Newest_first_keeps_every_copy_and_unknown_key()
        => TcgDiscardPile.NewestFirst(["bear", "unknown", "bear", "bolt", "owl"]).Should().Equal("owl", "bolt", "bear", "unknown", "bear");

    [Test]
    public void Top_is_the_newest_creature_or_the_newest_card()
    {
        TcgDiscardPile.TopCard(["bear", "owl", "bolt"], Lookup).Should().Be("owl");
        TcgDiscardPile.TopCard(["bolt", "heal"], Lookup).Should().Be("heal");
        TcgDiscardPile.TopCard([], Lookup).Should().BeNull();
        TcgDiscardPile.TopCard(["unknown"], Lookup).Should().Be("unknown");
    }

    [Test]
    public void Only_the_newest_creature_copy_is_last_fallen()
    {
        TcgDiscardPile.LastFallen(["bolt", "bear", "bear"], Lookup).Should().Be(1);
        TcgDiscardPile.LastFallen(["bolt", "heal"], Lookup).Should().Be(-1);
        TcgDiscardPile.LastFallen(["unknown", "bear"], Lookup).Should().Be(1);
    }

    [Test]
    public void Titles_and_counts_include_watchers_by_name()
    {
        TcgDiscardPile.Title("Ana", true).Should().Be("Your discard pile");
        TcgDiscardPile.Title("Bo", false).Should().Be("Bo's discard pile");
        var watcher = Board() with { Spectating = true };
        TcgDiscardPile.Title("Ana", !watcher.Spectating).Should().Be("Ana's discard pile");
        TcgDiscardPile.CountText(1).Should().Be("1 card");
        TcgDiscardPile.CountText(9).Should().Be("9 cards, newest first");
    }

    [Test]
    public void Opening_respects_modes_phase_and_the_requested_pile()
    {
        var board = Board();
        board.Players[0].Graveyard = ["bear"];
        foreach (var mode in new[] { TcgInputMode.Idle, TcgInputMode.CardMenu, TcgInputMode.Attacking, TcgInputMode.Blocking, TcgInputMode.Ordering })
            TcgDiscardPile.CanOpen(board, mode, TcgSeat.A).Should().BeTrue();
        foreach (var mode in new[] { TcgInputMode.Targeting, TcgInputMode.ConfirmConcede, TcgInputMode.Redraw })
            TcgDiscardPile.CanOpen(board, mode, TcgSeat.A).Should().BeFalse();
        foreach (var phase in new[] { TcgPhase.Redraw, TcgPhase.Ended })
            TcgDiscardPile.CanOpen(board with { Phase = phase }, TcgInputMode.Idle, TcgSeat.A).Should().BeFalse();
        TcgDiscardPile.CanOpen(board, TcgInputMode.Idle, TcgSeat.B).Should().BeFalse();
        TcgDiscardPile.CanOpen(board with { Players = [board.Players[0]] }, TcgInputMode.Idle, TcgSeat.A).Should().BeFalse();
        TcgDiscardPile.CanOpen(board with { Spectating = true }, TcgInputMode.Idle, TcgSeat.A).Should().BeTrue();
    }

    [Test]
    public void New_turn_or_block_prompt_closes_the_list()
    {
        var before = Board(decider: TcgSeat.B);
        var block = Board(decision: TcgDecision.Block, mine: [Creature(1, "bear")], theirs: [Creature(2, "boar")]);
        block.Attackers = [2];
        TcgDiscardPile.AsksYouAnew(before, block, Lookup).Should().BeTrue();
        TcgDiscardPile.AsksYouAnew(before, Board(), Lookup).Should().BeTrue();
        TcgDiscardPile.AsksYouAnew(null, Board(), Lookup).Should().BeTrue();
        TcgDiscardPile.AsksYouAnew(Board(), Board(), Lookup).Should().BeFalse();
        TcgDiscardPile.AsksYouAnew(Board(), before, Lookup).Should().BeFalse();
        TcgDiscardPile.AsksYouAnew(before, block with { Spectating = true }, Lookup).Should().BeFalse();
    }

    [Test]
    public void Same_kind_response_and_block_prompts_can_ask_anew()
    {
        var response = Board(decision: TcgDecision.Respond, mana: [Mana(1, TcgElement.Fire)]);
        response.Players[0].Hand = [new TcgCardView(4, "negate")];
        response.Stack = [new TcgStackView(10, "heal", TcgSeat.B, -2, false)];
        var next = response with { Stack = [new TcgStackView(11, "heal", TcgSeat.B, -2, false)] };
        TcgDiscardPile.AsksYouAnew(response, next, Lookup).Should().BeTrue();
        TcgDiscardPile.AsksYouAnew(response, response with { }, Lookup).Should().BeFalse();
        next.Players = [new TcgPlayerView(), new TcgPlayerView()];
        TcgDiscardPile.AsksYouAnew(response, next, Lookup).Should().BeFalse();

        var block = Board(decision: TcgDecision.Block, mine: [Creature(1, "bear")], theirs: [Creature(2, "boar"), Creature(3, "bear")]);
        block.Attackers = [2];
        TcgDiscardPile.AsksYouAnew(block, block with { Attackers = [3] }, Lookup).Should().BeTrue();
    }
    [Test]
    public void Pile_hover_uses_normal_printing_even_for_a_foil_ante_key()
    {
        var catalog = new TcgCollectionState();
        catalog.Apply(new TcgCollectionDisplayArgs { Kind = TcgCollectionDisplayKind.Snapshot, Cards = [Catalog["bear"]] });
        using var window = new Chaos.Client.Controls.World.Popups.Tcg.Match.TcgMatchWindow(null!, catalog, null!);
        var board = Board();
        board.Players[0].Graveyard = ["bear"];
        board.Ante = [new TcgAnteView(TcgSeat.A, "bear", true)];
        window.ShowMatch(board);
        window.OnMouseMove(new Chaos.Client.Definitions.MouseMoveEvent { ScreenX = 410, ScreenY = 240 });
        window.BigCard.Card.Should().Be(Catalog["bear"]);
        window.BigCard.Foil.Should().BeFalse();
        window.BigCard.Style.Should().Be(TcgCardStyle.Normal);
    }
}

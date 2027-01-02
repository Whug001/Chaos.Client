#region
using Chaos.Client.Controls.World.Popups.Tcg.Match;
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
using Microsoft.Xna.Framework;
#endregion

namespace Chaos.Client.Tests;

public sealed class TcgMatchAnimationTests
{
    [Test]
    public void Only_the_creature_an_animation_draws_is_hidden()
    {
        TcgMatchWindow.AnimatedIdsFor(null).Should().BeEmpty();
        TcgMatchWindow.AnimatedIdsFor(new TcgEventView(TcgEventType.Attacked, TcgSeat.A, 7, -1, 0, "")).Should().Equal(7);
        TcgMatchWindow.AnimatedIdsFor(new TcgEventView(TcgEventType.Blocked, TcgSeat.A, 4, 7, 0, "")).Should().Equal(4);
        TcgMatchWindow.AnimatedIdsFor(new TcgEventView(TcgEventType.CreatureEntered, TcgSeat.A, 6, 0, 0, "")).Should().Equal(6);
        TcgMatchWindow.AnimatedIdsFor(new TcgEventView(TcgEventType.CreatureDestroyed, TcgSeat.A, 0, 5, 0, "")).Should().Equal(5);
        TcgMatchWindow.AnimatedIdsFor(new TcgEventView(TcgEventType.Damaged, TcgSeat.A, 7, 5, 3, "")).Should().BeEmpty();
        TcgMatchWindow.AnimatedIdsFor(new TcgEventView(TcgEventType.PlayerDamaged, TcgSeat.A, 0, 0, 3, "")).Should().BeEmpty();
        TcgMatchWindow.AnimatedIdsFor(new TcgEventView(TcgEventType.LifeGained, TcgSeat.A, 0, 0, 2, "")).Should().BeEmpty();
        TcgMatchWindow.AnimatedIdsFor(new TcgEventView(TcgEventType.CardCast, TcgSeat.A, 0, 0, 0, "bolt")).Should().BeEmpty();
        TcgMatchWindow.AnimatedIdsFor(new TcgEventView(TcgEventType.TrapRevealed, TcgSeat.A, 0, 0, 0, "snare")).Should().BeEmpty();
    }

    [Test]
    public void A_control_change_animates_the_moved_creature()
    {
        //SourceId is the enthraller; the moved creature is the target
        TcgMatchWindow.AnimatedIdsFor(new TcgEventView(TcgEventType.ControlChanged, TcgSeat.A, 4, 9, 0, "bear")).Should().Equal(9);
        TcgMatchWindow.AnimatedIdsFor(new TcgEventView(TcgEventType.ControlChanged, TcgSeat.B, 0, 9, 0, "bear")).Should().Equal(9);
    }

    [Test]
    public void A_moved_creature_starts_on_the_old_side_and_lands_on_the_new_one()
    {
        var input = new TcgMatchInput(TcgMatchFixtures.Lookup);
        var before = TcgMatchFixtures.Board(mine: [TcgMatchFixtures.Creature(4, "countess")], theirs: [TcgMatchFixtures.Creature(9, "bear")]);
        var after = TcgMatchFixtures.Board(
            mine: [TcgMatchFixtures.Creature(4, "countess"), TcgMatchFixtures.Creature(9, "bear", sick: true)]);

        var from = TcgMatchWindow.AnimationStart(before, input, 9)!.Value;
        var to = TcgMatchWindow.AnimationStart(after, input, 9)!.Value;

        from.Yours.Should().BeFalse();
        to.Yours.Should().BeTrue();
        to.Feet.Should().NotBe(from.Feet);
        to.Key.Should().Be(from.Key);
    }

    [Test]
    public void Take_and_return_in_one_update_use_both_sides()
    {
        var input = new TcgMatchInput(TcgMatchFixtures.Lookup);
        var board = TcgMatchFixtures.Board(theirs: [TcgMatchFixtures.Creature(9, "bear")]);

        var ownerFeet = TcgMatchWindow.ControlChangeFeet(board, input, 9, TcgSeat.B);
        var enthrallerFeet = TcgMatchWindow.ControlChangeFeet(board, input, 9, TcgSeat.A);

        ownerFeet.Should().Be(TcgMatchWindow.AnimationStart(board, input, 9)!.Value.Feet);
        enthrallerFeet.Should().NotBe(ownerFeet);
    }

    [Test]
    public void A_thrall_returning_before_its_enthraller_dies_keeps_both_animations_findable()
    {
        var input = new TcgMatchInput(TcgMatchFixtures.Lookup);
        //shown (pre-update) board: she still holds the thrall
        var before = TcgMatchFixtures.Board(theirs: [TcgMatchFixtures.Creature(4, "countess")], mine: [TcgMatchFixtures.Creature(9, "bear")]);
        var after = TcgMatchFixtures.Board(mine: [], theirs: []);
        after.Players[1].Battlefield.Add(TcgMatchFixtures.Creature(9, "bear"));
        var past = new List<TcgEventView> { new(TcgEventType.ControlChanged, TcgSeat.B, 0, 9, 0, "bear") };
        var destroyed = new HashSet<int>();
        var fresh = new HashSet<int>();

        TcgMatchWindow.SettledIds(past, destroyed, fresh);

        //the thrall is drawn from the new board; the dying enthraller is still on the shown board
        fresh.Should().Equal(9);
        destroyed.Should().BeEmpty();
        TcgMatchWindow.AnimatedIdsFor(new TcgEventView(TcgEventType.CreatureDestroyed, TcgSeat.B, 0, 4, 0, "countess")).Should().Equal(4);
        TcgMatchWindow.AnimationStart(before, input, 4).Should().NotBeNull();
        TcgMatchWindow.AnimationStart(before, input, 9)!.Value.Yours.Should().BeTrue();
        TcgMatchWindow.AnimationStart(after, input, 9)!.Value.Yours.Should().BeFalse();
    }

    [Test]
    public void Settled_ids_keep_what_earlier_events_changed()
    {
        var past = new List<TcgEventView>
        {
            new(TcgEventType.Attacked, TcgSeat.A, 7, -1, 0, ""),
            new(TcgEventType.Damaged, TcgSeat.A, 7, 5, 3, ""),
            new(TcgEventType.CreatureDestroyed, TcgSeat.A, 0, 5, 0, ""),
            new(TcgEventType.CreatureEntered, TcgSeat.A, 6, 0, 0, "")
        };
        var destroyed = new HashSet<int>();
        var fresh = new HashSet<int>();

        TcgMatchWindow.SettledIds(past, destroyed, fresh);

        destroyed.Should().Equal(5);
        fresh.Should().BeEquivalentTo([7, 6]);

        TcgMatchWindow.SettledIds([new TcgEventView(TcgEventType.CreatureDestroyed, TcgSeat.A, 6, 0, 0, "")], destroyed, fresh);

        destroyed.Should().BeEquivalentTo([5, 6]);
        fresh.Should().Equal(7);
    }

    [Test]
    public void Attack_run_walks_then_strikes()
    {
        var start = TcgMatchLayout.CreatureSlot(0, 1, true);
        var target = TcgMatchLayout.CreatureSlot(0, 1, false);
        var midline = TcgMatchLayout.MidlineFeet(start, true);

        TcgMatchWindow.AttackedFeet(start, target, true, 0).Should().Be(start);
        TcgMatchWindow.AttackedFeet(start, target, true, 0.2f).Should().Be(new Point(start.X + ((midline.X - start.X) / 2), start.Y + ((midline.Y - start.Y) / 2)));
        TcgMatchWindow.AttackedFeet(start, target, true, 0.4f).Should().Be(midline);
        TcgMatchWindow.AttackedFeet(start, target, true, 0.7f).Should().Be(target);
        TcgMatchWindow.AttackedFeet(start, target, true, 1).Should().Be(target);

        TcgMatchWindow.AttackPose(0.69f).Should().Be(TcgBoardCreature.Pose.Walk);
        TcgMatchWindow.AttackPose(0.7f).Should().Be(TcgBoardCreature.Pose.Attack);
    }

    [Test]
    public void Blocker_steps_toward_the_attacker()
    {
        TcgMatchWindow.BlockedFeet(new Point(235, 220), new Point(235, 176)).Should().Be(new Point(235, 208));
        TcgMatchWindow.BlockedFeet(new Point(235, 220), new Point(235, 220)).Should().Be(new Point(235, 220));
    }

    [Test]
    public void Only_foil_ante_cards_shimmer()
    {
        var board = new TcgDisplayArgs
        {
            Type = TcgDisplayType.Update,
            Ante = [new TcgAnteView(TcgSeat.A, "bear", true), new TcgAnteView(TcgSeat.B, "bolt", false)]
        };

        TcgMatchWindow.IsFoilAnte(board, "bear").Should().BeTrue();
        TcgMatchWindow.IsFoilAnte(board, "bolt").Should().BeFalse();
        TcgMatchWindow.IsFoilAnte(board, "missing").Should().BeFalse();
        TcgMatchWindow.IsFoilAnte(board, null).Should().BeFalse();
    }

    [Test]
    public void Banner_frame_matches_the_outcome()
    {
        TcgMatchWindow.BannerFrame(TcgEndOutcome.Victory).Should().Be(0);
        TcgMatchWindow.BannerFrame(TcgEndOutcome.Defeat).Should().Be(1);
        TcgMatchWindow.BannerFrame(TcgEndOutcome.Draw).Should().Be(2);
    }

    [Test]
    public void Turn_banner_names_whose_turn_it_is()
    {
        var board = new TcgDisplayArgs
        {
            Type = TcgDisplayType.Update,
            YourSeat = TcgSeat.A,
            Players = [new TcgPlayerView { Name = "Ana" }, new TcgPlayerView { Name = "Bo" }]
        };

        TcgMatchWindow.TurnBannerText(board, new TcgEventView(TcgEventType.TurnStarted, TcgSeat.A, 0, 0, 0, "")).Should().Be("Ana's turn!");
        TcgMatchWindow.TurnBannerText(board, new TcgEventView(TcgEventType.TurnStarted, TcgSeat.B, 0, 0, 0, "")).Should().Be("Bo's turn!");
    }

    [Test]
    public void Animated_ids_into_reuses_the_draw_set()
    {
        var into = new HashSet<int> { 99 };

        TcgMatchWindow.AnimatedIdsInto(null, into);
        into.Should().BeEmpty();

        TcgMatchWindow.AnimatedIdsInto(new TcgEventView(TcgEventType.Attacked, TcgSeat.A, 7, -1, 0, ""), into);
        into.Should().Equal(7);

        TcgMatchWindow.AnimatedIdsInto(new TcgEventView(TcgEventType.Damaged, TcgSeat.A, 7, 5, 3, ""), into);
        into.Should().BeEmpty();
    }

    [Test]
    public void A_revived_creature_is_fresh_not_destroyed()
    {
        var past = new List<TcgEventView>
        {
            new(TcgEventType.CreatureDestroyed, TcgSeat.B, 0, 9, 0, "bear"),
            new(TcgEventType.CreatureEntered, TcgSeat.B, 9, 0, 0, "bear")
        };
        var destroyed = new HashSet<int>();
        var fresh = new HashSet<int>();

        TcgMatchWindow.SettledIds(past, destroyed, fresh);

        destroyed.Should().BeEmpty();
        fresh.Should().Equal(9);
    }

    [Test]
    public void A_creature_that_entered_then_died_is_destroyed_not_fresh()
    {
        var past = new List<TcgEventView>
        {
            new(TcgEventType.CreatureEntered, TcgSeat.B, 9, 0, 0, "bear"),
            new(TcgEventType.CreatureDestroyed, TcgSeat.B, 0, 9, 0, "bear")
        };
        var destroyed = new HashSet<int>();
        var fresh = new HashSet<int>();

        TcgMatchWindow.SettledIds(past, destroyed, fresh);

        destroyed.Should().Equal(9);
        fresh.Should().BeEmpty();
    }

    [Test]
    public void A_creature_destroyed_entered_and_destroyed_again_is_destroyed()
    {
        var past = new List<TcgEventView>
        {
            new(TcgEventType.CreatureDestroyed, TcgSeat.B, 0, 9, 0, "bear"),
            new(TcgEventType.CreatureEntered, TcgSeat.B, 9, 0, 0, "bear"),
            new(TcgEventType.CreatureDestroyed, TcgSeat.B, 0, 9, 0, "bear")
        };
        var destroyed = new HashSet<int>();
        var fresh = new HashSet<int>();

        TcgMatchWindow.SettledIds(past, destroyed, fresh);

        destroyed.Should().Equal(9);
        fresh.Should().BeEmpty();
    }

    [Test]
    public void Destroyed_then_attacked_stays_destroyed()
    {
        var past = new List<TcgEventView>
        {
            new(TcgEventType.CreatureDestroyed, TcgSeat.B, 0, 9, 0, "bear"),
            new(TcgEventType.Attacked, TcgSeat.B, 9, -1, 0, "")
        };
        var destroyed = new HashSet<int>();
        var fresh = new HashSet<int>();

        TcgMatchWindow.SettledIds(past, destroyed, fresh);

        destroyed.Should().Equal(9);
        fresh.Should().BeEmpty();
    }

    [Test]
    public void Entered_now_covers_the_current_and_past_enter_events()
    {
        var entered = new TcgEventView(TcgEventType.CreatureEntered, TcgSeat.A, 9, 0, 0, "bear");
        var attacked = new TcgEventView(TcgEventType.Attacked, TcgSeat.A, 9, -1, 0, "");

        TcgMatchWindow.EnteredNow(entered, [], 9).Should().BeTrue();
        TcgMatchWindow.EnteredNow(attacked, [entered], 9).Should().BeTrue();
        TcgMatchWindow.EnteredNow(null, [entered], 9).Should().BeTrue();
        TcgMatchWindow.EnteredNow(attacked, [attacked], 9).Should().BeFalse();
        TcgMatchWindow.EnteredNow(entered, [], 8).Should().BeFalse();
        TcgMatchWindow.EnteredNow(null, [], 9).Should().BeFalse();
    }

    [Test]
    public void A_control_change_before_the_last_enter_does_not_move_a_revived_creature()
    {
        //it changed sides, died there, and its owner revived it: the enter is the newest word on where it stands
        var past = new List<TcgEventView>
        {
            new(TcgEventType.ControlChanged, TcgSeat.A, 4, 9, 0, "bear"),
            new(TcgEventType.CreatureDestroyed, TcgSeat.A, 0, 9, 0, "bear"),
            new(TcgEventType.CreatureEntered, TcgSeat.B, 9, 0, 0, "bear")
        };

        TcgMatchWindow.FreshControlSeat(past, 9).Should().BeNull();

        var afterEnter = new List<TcgEventView>
        {
            new(TcgEventType.CreatureEntered, TcgSeat.B, 9, 0, 0, "bear"),
            new(TcgEventType.ControlChanged, TcgSeat.A, 4, 9, 0, "bear")
        };

        TcgMatchWindow.FreshControlSeat(afterEnter, 9).Should().Be(TcgSeat.A);
        TcgMatchWindow.FreshControlSeat([], 9).Should().BeNull();
    }

    [Test]
    public void A_creature_that_entered_this_update_is_looked_up_on_the_playing_board_first()
    {
        var shown = TcgMatchFixtures.Board(theirs: [TcgMatchFixtures.Creature(9, "bear")]);
        var playing = TcgMatchFixtures.Board(mine: [TcgMatchFixtures.Creature(9, "bear")]);
        var entered = new TcgEventView(TcgEventType.CreatureEntered, TcgSeat.B, 9, 0, 0, "bear");
        var revived = new TcgEventView(TcgEventType.CreatureEntered, TcgSeat.A, 9, 0, 0, "bear");
        var destroyed = new TcgEventView(TcgEventType.CreatureDestroyed, TcgSeat.B, 0, 9, 0, "bear");
        var attacked = new TcgEventView(TcgEventType.Attacked, TcgSeat.A, 9, -1, 0, "");

        //the creature that just came back died on the shown board, possibly on the other side
        TcgMatchWindow.CreatureBoards(entered, [], 9, shown, playing).Should().Equal(playing, shown);
        TcgMatchWindow.CreatureBoards(attacked, [entered], 9, shown, playing).Should().Equal(playing, shown);
        TcgMatchWindow.CreatureBoards(null, [destroyed, revived], 9, shown, playing).Should().Equal(playing, shown);

        TcgMatchWindow.CreatureBoards(attacked, [], 9, shown, playing).Should().Equal(shown, playing);
        TcgMatchWindow.CreatureBoards(attacked, [attacked], 9, shown, playing).Should().Equal(shown, playing);
        TcgMatchWindow.CreatureBoards(entered, [], 8, shown, playing).Should().Equal(shown, playing);
        TcgMatchWindow.CreatureBoards(null, [], 9, shown, playing).Should().Equal(shown, playing);
    }

    [Test]
    public void Draw_fresh_takes_its_side_from_the_seat_after_the_last_enter()
    {
        var changedSides = new List<TcgEventView>
        {
            new(TcgEventType.ControlChanged, TcgSeat.A, 4, 9, 0, "bear"),
            new(TcgEventType.CreatureDestroyed, TcgSeat.A, 0, 9, 0, "bear"),
            new(TcgEventType.CreatureEntered, TcgSeat.B, 9, 0, 0, "bear")
        };

        //revived by its owner on the new board: the earlier control change must not move it
        TcgMatchWindow.FreshSeat(changedSides, 9, TcgSeat.B, TcgSeat.A)
                      .Should().Be((TcgSeat.B, false, false));

        var changedAfterEnter = new List<TcgEventView>
        {
            new(TcgEventType.CreatureEntered, TcgSeat.B, 9, 0, 0, "bear"),
            new(TcgEventType.ControlChanged, TcgSeat.A, 4, 9, 0, "bear")
        };

        TcgMatchWindow.FreshSeat(changedAfterEnter, 9, TcgSeat.B, TcgSeat.A)
                      .Should().Be((TcgSeat.A, true, true));

        TcgMatchWindow.FreshSeat([], 9, TcgSeat.A, TcgSeat.A).Should().Be((TcgSeat.A, true, false));
        TcgMatchWindow.FreshSeat([], 9, TcgSeat.B, TcgSeat.A).Should().Be((TcgSeat.B, false, false));
        TcgMatchWindow.FreshSeat([], 9, TcgSeat.B, TcgSeat.B).Should().Be((TcgSeat.B, true, false));

        var otherCreature = new List<TcgEventView> { new(TcgEventType.ControlChanged, TcgSeat.A, 4, 8, 0, "bear") };

        TcgMatchWindow.FreshSeat(otherCreature, 9, TcgSeat.B, TcgSeat.A)
                      .Should().Be((TcgSeat.B, false, false));
    }

    [Test]
    public void The_new_events_draw_no_battlefield_creature_themselves()
    {
        foreach (var type in new[]
                 {
                     TcgEventType.DeathEffect, TcgEventType.Recalled, TcgEventType.Revived,
                     TcgEventType.LifeLost, TcgEventType.LastingPumped
                 })
            TcgMatchWindow.AnimatedIdsFor(new TcgEventView(type, TcgSeat.A, 9, 9, 2, "bear")).Should().BeEmpty(type.ToString());
    }
}
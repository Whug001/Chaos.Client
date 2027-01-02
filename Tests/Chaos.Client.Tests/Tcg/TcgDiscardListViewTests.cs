#region
using Chaos.Client;
using Chaos.Client.Controls.Components;
using Chaos.Client.Controls.World.Popups.Tcg.Match;
using Chaos.Client.Definitions;
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
using Microsoft.Xna.Framework;
using static Chaos.Client.Tests.TcgMatchFixtures;
#endregion

namespace Chaos.Client.Tests;

public sealed class TcgDiscardListViewTests
{
    private static List<string> Pile(int count) => Enumerable.Range(0, count).Select(i => $"card{i}").ToList();
    private static TcgDiscardListView Open(int count)
    {
        var view = new TcgDiscardListView(null!, Lookup);
        view.Visible.Should().BeFalse();
        view.Open(TcgSeat.B, "Bo's discard pile", Pile(count));
        return view;
    }

    private static string? At(TcgDiscardListView view, int slot)
    {
        var rect = TcgMatchLayout.DiscardSlot(slot);
        return view.KeyAt(view.ScreenX + rect.X, view.ScreenY + rect.Y);
    }

    private static void Wheel(TcgDiscardListView view, int delta)
    {
        var e = new MouseScrollEvent { ScreenX = view.ScreenX + 11, ScreenY = view.ScreenY + 25, Delta = delta };
        view.OnMouseScroll(e);
        e.Handled.Should().BeTrue();
    }

    [Test]
    public void Nine_cards_have_no_scroll_and_only_card_rectangles_hit()
    {
        using var view = Open(9);
        view.Seat.Should().Be(TcgSeat.B);
        At(view, 0).Should().Be("card8");
        At(view, 6).Should().Be("card2");
        At(view, 9).Should().BeNull();
        view.KeyAt(view.ScreenX + 10, view.ScreenY + 6).Should().BeNull();
        view.KeyAt(view.ScreenX + 72, view.ScreenY + 25).Should().BeNull();
        view.KeyAt(view.ScreenX - 1, view.ScreenY + 25).Should().BeNull();
        view.MaxFirstRow.Should().Be(0);
        Wheel(view, -1);
        view.FirstRow.Should().Be(0);
    }

    [Test]
    public void Wheel_moves_one_row_reports_pointer_and_stops_at_both_ends()
    {
        using var view = Open(31);
        view.MaxFirstRow.Should().Be(4);
        var scrolled = new List<Point>();
        view.Scrolled += (x, y) => scrolled.Add(new Point(x, y));
        Wheel(view, -1);
        view.FirstRow.Should().Be(1);
        scrolled.Should().Equal(new Point(view.ScreenX + 11, view.ScreenY + 25));
        At(view, 0).Should().Be("card24");
        for (var i = 0; i < 10; i++) Wheel(view, -1);
        view.FirstRow.Should().Be(4);
        At(view, 6).Should().Be("card0");
        for (var i = 0; i < 10; i++) Wheel(view, 1);
        view.FirstRow.Should().Be(0);
    }

    [Test]
    public void Shrinking_a_scrolled_pile_keeps_the_last_row_visible()
    {
        using var view = Open(31);
        for (var i = 0; i < 4; i++) Wheel(view, -1);
        view.SetPile(Pile(13));
        view.FirstRow.Should().Be(1);
        At(view, 6).Should().Be("card0");
        view.SetPile(Pile(12));
        view.FirstRow.Should().Be(0);
        At(view, 11).Should().Be("card0");
    }

    [Test]
    public void Reopening_starts_at_the_top_and_unknown_keys_stay_visible()
    {
        using var view = Open(31);
        Wheel(view, -1);
        view.Close();
        At(view, 0).Should().BeNull();
        view.Open(TcgSeat.A, "Your discard pile", ["bear", "unknown"]);
        view.FirstRow.Should().Be(0);
        At(view, 0).Should().Be("unknown");
    }

    [Test]
    public void Same_pile_object_is_not_rebuilt_each_frame()
    {
        var lookups = 0;
        using var view = new TcgDiscardListView(null!, key => { lookups++; return Lookup(key); });
        List<string> pile = ["bolt", "bear"];
        view.Open(TcgSeat.A, "Your discard pile", pile);
        var before = lookups;
        view.SetPile(pile);
        lookups.Should().Be(before);
        view.SetPile(["heal"]);
        At(view, 0).Should().Be("heal");
    }

    [Test]
    public void All_list_clicks_are_consumed_and_only_close_hides_it()
    {
        using var view = Open(9);
        foreach (var point in new[] { new Point(10, 24), new Point(10, 6), new Point(72, 25) })
        {
            var e = new ClickEvent { Button = MouseButton.Left, ScreenX = view.ScreenX + point.X, ScreenY = view.ScreenY + point.Y };
            view.OnClick(e);
            e.Handled.Should().BeTrue();
            view.Visible.Should().BeTrue();
        }
        var close = new ClickEvent { Button = MouseButton.Left, ScreenX = view.ScreenX + 390, ScreenY = view.ScreenY + 5 };
        view.OnClick(close);
        close.Handled.Should().BeTrue();
        view.Visible.Should().BeFalse();
    }

    [Test]
    public void Layout_matches_the_panel_slots_close_and_track()
    {
        TcgMatchLayout.DiscardList.Should().Be(new Rectangle(30, 84, 410, 224));
        TcgMatchLayout.DiscardSlot(0).Should().Be(new Rectangle(10, 24, 60, 84));
        TcgMatchLayout.DiscardSlot(11).Should().Be(new Rectangle(340, 114, 60, 84));
        TcgMatchLayout.DiscardClose.Should().Be(new Rectangle(390, 5, 14, 14));
        TcgMatchLayout.DiscardTrack.Should().Be(new Rectangle(403, 24, 4, 174));
    }

    private static TcgMatchWindow Window(TcgDisplayArgs board)
    {
        var catalog = new TcgCollectionState();
        catalog.Apply(new TcgCollectionDisplayArgs { Kind = TcgCollectionDisplayKind.Snapshot, Cards = Catalog.Values.ToList() });
        var window = new TcgMatchWindow(null!, catalog, null!);
        window.ShowMatch(board);
        return window;
    }

    private static void ClickPile(TcgMatchWindow window)
        => window.OnClick(new ClickEvent { Button = MouseButton.Left, ScreenX = 410, ScreenY = 240 });

    private static void Clip(UIElement element)
    {
        typeof(UIElement).GetField("ClipRect", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(element, element.ScreenBounds);
        if (element is UIPanel panel)
            foreach (var child in panel.Children) Clip(child);
    }

    [Test]
    public void Opening_cancels_the_card_menu_and_sends_no_action()
    {
        var board = Board(mana: [Mana(1, TcgElement.Fire), Mana(2, TcgElement.Water)]);
        board.Players[0].Graveyard = ["bear"];
        board.Players[0].Hand = [new TcgCardView(3, "bear")];
        using var window = Window(board);
        var actions = 0;
        window.Action += _ => actions++;
        window.Input.ClickHandCard(board, 3);
        window.Update(new GameTime());
        window.Children.Single(c => c.Name == "TcgPlay").Visible.Should().BeTrue();
        ClickPile(window);
        window.Input.Mode.Should().Be(TcgInputMode.Idle);
        window.Children.Single(c => c.Name == "TcgPlay").Visible.Should().BeFalse();
        window.Children.OfType<TcgDiscardListView>().Single().Visible.Should().BeTrue();
        actions.Should().Be(0);
    }

    [Test]
    public void Open_list_blocks_underlying_clicks_and_drags_and_restores_closed_hit_targets()
    {
        var board = Board(decider: TcgSeat.B);
        board.Players[0].Graveyard = ["bear"];
        board.Players[0].Hand = [new TcgCardView(3, "owl")];
        using var window = Window(board);
        Clip(window);
        var say = InputDispatcher.HitTest(window, 480, 462);
        say!.Name.Should().Be("TcgSay");
        InputDispatcher.HitTest(window, 480, 245).Should().BeSameAs(window);
        InputDispatcher.HitTest(window, 480, 370).Should().BeSameAs(window);
        ClickPile(window);
        Clip(window);
        var view = window.Children.OfType<TcgDiscardListView>().Single();
        InputDispatcher.HitTest(window, 40, 108).Should().BeSameAs(view);
        window.OnMouseMove(new MouseMoveEvent { ScreenX = 40, ScreenY = 108 });
        window.BigCard.Card!.Key.Should().Be("bear");
        foreach (var point in new[] { new Point(40, 108), new Point(10, 400) })
        {
            var target = InputDispatcher.HitTest(window, point.X, point.Y)!;
            target.Should().NotBeSameAs(window);
            var drag = new DragStartEvent { ScreenX = point.X, ScreenY = point.Y, Button = MouseButton.Left, Source = target, Target = target };
            target.OnDragStart(drag);
            drag.Payload.Should().BeNull();
        }
        var outside = InputDispatcher.HitTest(window, 480, 462);
        outside.Should().NotBeSameAs(say);
        var click = new ClickEvent { ScreenX = 480, ScreenY = 462, Button = MouseButton.Left };
        outside!.OnClick(click);
        click.Handled.Should().BeTrue();
        view.Visible.Should().BeFalse();
        window.BigCard.Card.Should().BeNull();
        InputDispatcher.HitTest(window, 480, 462).Should().BeSameAs(say);
        InputDispatcher.HitTest(window, 480, 245).Should().BeSameAs(window);
        InputDispatcher.HitTest(window, 480, 370).Should().BeSameAs(window);
        var hand = InputDispatcher.HitTest(window, 10, 400)!;
        hand.Should().BeSameAs(window);
        var handDrag = new DragStartEvent { ScreenX = 10, ScreenY = 400, Button = MouseButton.Left };
        hand.OnDragStart(handDrag);
        handDrag.Payload.Should().Be(3);
    }

    [Test]
    public void Right_button_and_escape_close_without_board_actions()
    {
        var board = Board(decider: TcgSeat.B);
        board.Players[0].Graveyard = ["bear"];
        using var window = Window(board);
        ClickPile(window);
        var down = new MouseDownEvent { Button = MouseButton.Right };
        window.OnMouseDown(down);
        down.Handled.Should().BeTrue();
        var view = window.Children.OfType<TcgDiscardListView>().Single();
        view.Visible.Should().BeFalse();
        ClickPile(window);
        var escape = new KeyDownEvent { Keycode = Keycode.Escape };
        window.OnKeyDown(escape);
        escape.Handled.Should().BeTrue();
        view.Visible.Should().BeFalse();
    }

    [Test]
    public void List_follows_the_shown_pile_and_closes_when_it_empties()
    {
        var board = Board(decider: TcgSeat.B);
        board.Players[0].Graveyard = ["bear"];
        using var window = Window(board);
        ClickPile(window);
        var view = window.Children.OfType<TcgDiscardListView>().Single();
        var next = Board(decider: TcgSeat.B);
        next.Players[0].Graveyard = ["owl"];
        window.State.Apply(next, DateTime.UtcNow, window.CardName);
        window.Update(new GameTime());
        At(view, 0).Should().Be("bear");
        window.Queue.Clear(next);
        window.Update(new GameTime());
        At(view, 0).Should().Be("owl");
        window.Queue.Clear(Board(decider: TcgSeat.B));
        window.Update(new GameTime());
        view.Visible.Should().BeFalse();
    }

    [Test]
    public void A_new_prompt_closes_but_an_auto_pass_leaves_the_list_open()
    {
        var board = Board(decider: TcgSeat.B);
        board.Players[0].Graveyard = ["bear"];
        using var window = Window(board);
        ClickPile(window);
        var view = window.Children.OfType<TcgDiscardListView>().Single();
        window.ShowMatch(board with { Decision = TcgDecision.Respond, Decider = TcgSeat.A });
        window.Update(new GameTime());
        view.Visible.Should().BeTrue();
        window.ShowMatch(board with { Decider = TcgSeat.A });
        window.Update(new GameTime());
        view.Visible.Should().BeFalse();
    }
    [Test]
    public void A_shown_pile_change_refreshes_the_card_under_a_stationary_pointer()
    {
        var board = Board(decider: TcgSeat.B);
        board.Players[0].Graveyard = ["bear"];
        using var window = Window(board);
        ClickPile(window);
        window.OnMouseMove(new MouseMoveEvent { ScreenX = 40, ScreenY = 108 });
        window.BigCard.Card!.Key.Should().Be("bear");
        var next = Board(decider: TcgSeat.B);
        next.Players[0].Graveyard = ["owl"];
        window.State.Apply(next, DateTime.UtcNow, window.CardName);
        window.Queue.Clear(next);
        window.Update(new GameTime());
        window.BigCard.Card!.Key.Should().Be("owl");
    }

    [Test]
    public void Closed_pile_preview_follows_the_shown_top_without_a_mouse_move()
    {
        foreach (var yours in new[] { true, false })
        {
            var seat = yours ? 0 : 1;
            var board = Board(decider: TcgSeat.B);
            board.Players[seat].Graveyard = ["bear"];
            using var window = Window(board);
            var pile = TcgMatchLayout.DiscardPile(yours);
            window.OnMouseMove(new MouseMoveEvent { ScreenX = pile.X + 1, ScreenY = pile.Y + 1 });
            window.BigCard.Card!.Key.Should().Be("bear");
            var expected = "bear";
            foreach (var (keys, top) in new (List<string>, string)[] { (["bear", "owl", "bolt"], "owl"), (["bear", "bolt"], "bear"), (["bolt"], "bolt") })
            {
                var next = Board(decider: TcgSeat.B);
                next.Players[seat].Graveyard = keys;
                window.State.Apply(next, DateTime.UtcNow, window.CardName);
                window.Update(new GameTime());
                window.BigCard.Card!.Key.Should().Be(expected);
                window.Queue.Clear(next);
                window.Update(new GameTime());
                window.BigCard.Card!.Key.Should().Be(top);
                expected = top;
            }
            window.Children.OfType<TcgDiscardListView>().Single().Visible.Should().BeFalse();
        }
    }

    [Test]
    public void Emptying_a_hovered_closed_pile_clears_the_card_and_hover()
    {
        foreach (var yours in new[] { true, false })
        {
            var seat = yours ? 0 : 1;
            var board = Board(decider: TcgSeat.B);
            board.Players[seat].Graveyard = ["bear"];
            using var window = Window(board);
            var pile = TcgMatchLayout.DiscardPile(yours);
            window.OnMouseMove(new MouseMoveEvent { ScreenX = pile.X + 1, ScreenY = pile.Y + 1 });
            window.BigCard.Card!.Key.Should().Be("bear");
            window.Queue.Clear(Board(decider: TcgSeat.B));
            window.Update(new GameTime());
            window.BigCard.Card.Should().BeNull();
            var next = Board(decider: TcgSeat.B);
            next.Players[seat].Graveyard = ["owl"];
            window.Queue.Clear(next);
            window.Update(new GameTime());
            window.BigCard.Card.Should().BeNull();
        }
    }

    [Test]
    public void Changing_a_closed_pile_preserves_hand_creature_and_stack_hover()
    {
        var feet = TcgMatchLayout.CreatureSlot(0, 1, true);
        foreach (var point in new[] { new Point(10, 400), new Point(feet.X, feet.Y - 24), new Point(310, 80) })
        {
            var board = Board(decider: TcgSeat.B, mine: [Creature(2, "owl")]);
            board.Players[0].Hand = [new TcgCardView(3, "owl")];
            board.Stack = [new TcgStackView(4, "owl", TcgSeat.B, -2, false)];
            board.Players[0].Graveyard = ["bear"];
            using var window = Window(board);
            window.OnMouseMove(new MouseMoveEvent { ScreenX = 410, ScreenY = 240 });
            window.OnMouseMove(new MouseMoveEvent { ScreenX = point.X, ScreenY = point.Y });
            window.BigCard.Card!.Key.Should().Be("owl");
            var next = board with { Players = [board.Players[0] with { Graveyard = ["bolt"] }, board.Players[1]] };
            window.Queue.Clear(next);
            window.Update(new GameTime());
            window.BigCard.Card!.Key.Should().Be("owl");
        }
    }

    [Test]
    public void Emptying_a_hovered_pile_restores_the_response_card()
    {
        var board = Board(decision: TcgDecision.Respond, mana: [Mana(1, TcgElement.Fire)]);
        board.Players[0].Hand = [new TcgCardView(3, "negate")];
        board.Stack = [new TcgStackView(4, "heal", TcgSeat.B, -2, false)];
        board.Players[0].Graveyard = ["bear"];
        using var window = Window(board);
        window.OnMouseMove(new MouseMoveEvent { ScreenX = 410, ScreenY = 240 });
        window.BigCard.Card!.Key.Should().Be("bear");
        var next = board with { Players = [board.Players[0] with { Graveyard = [] }, board.Players[1]] };
        window.State.Apply(next, DateTime.UtcNow, window.CardName);
        window.Queue.Clear(next);
        window.Update(new GameTime());
        window.BigCard.Card!.Key.Should().Be("heal");
    }

    [Test]
    public void A_captured_dismiss_click_stays_consumed_if_a_prompt_closed_the_list_before_release()
    {
        var board = Board(decider: TcgSeat.B);
        board.Players[0].Graveyard = ["bear"];
        using var window = Window(board);
        ClickPile(window);
        Clip(window);
        var captured = InputDispatcher.HitTest(window, 451, 337)!;
        captured.OnMouseDown(new MouseDownEvent { Button = MouseButton.Left, ScreenX = 451, ScreenY = 337 });
        window.ShowMatch(board with { Decider = TcgSeat.A });
        window.Children.OfType<TcgDiscardListView>().Single().Visible.Should().BeFalse();
        var click = new ClickEvent { Button = MouseButton.Left, ScreenX = 451, ScreenY = 337 };
        captured.OnClick(click);
        click.Handled.Should().BeTrue();
        window.Input.Mode.Should().Be(TcgInputMode.Idle);
    }

    [Test]
    public void Wheel_refreshes_the_normal_preview_and_escape_respects_say_focus()
    {
        var board = Board(decider: TcgSeat.B);
        board.Players[0].Graveyard = Enumerable.Repeat("bear", 6).Concat(Enumerable.Repeat("owl", 6)).Concat(Enumerable.Repeat("bolt", 6)).ToList();
        board.Ante = [new TcgAnteView(TcgSeat.A, "owl", true)];
        using var window = Window(board);
        ClickPile(window);
        var view = window.Children.OfType<TcgDiscardListView>().Single();
        window.OnMouseMove(new MouseMoveEvent { ScreenX = 40, ScreenY = 108 });
        window.BigCard.Card!.Key.Should().Be("bolt");
        view.OnMouseScroll(new MouseScrollEvent { Delta = -1, ScreenX = 40, ScreenY = 108 });
        window.BigCard.Card!.Key.Should().Be("owl");
        window.BigCard.Foil.Should().BeFalse();
        window.OnKeyDown(new KeyDownEvent { Keycode = Keycode.Enter });
        window.OnKeyDown(new KeyDownEvent { Keycode = Keycode.Escape });
        view.Visible.Should().BeTrue();
        window.OnKeyDown(new KeyDownEvent { Keycode = Keycode.Escape });
        view.Visible.Should().BeFalse();
    }

    [Test]
    public void Window_titles_identify_both_piles_for_players_and_watchers()
    {
        foreach (var (spectating, yourTitle) in new[] { (false, "Your discard pile"), (true, "Ana's discard pile") })
        {
            var board = Board() with { Spectating = spectating };
            board.Players[0].Graveyard = ["bear"];
            board.Players[1].Graveyard = ["owl"];
            using var window = Window(board);
            ClickPile(window);
            var view = window.Children.OfType<TcgDiscardListView>().Single();
            view.Visible.Should().BeTrue();
            view.Title.Should().Be(yourTitle);
            view.Close();
            window.OnClick(new ClickEvent { Button = MouseButton.Left, ScreenX = 10, ScreenY = 82 });
            view.Visible.Should().BeTrue();
            view.Title.Should().Be("Bo's discard pile");
        }
    }

    [Test]
    public void Watchers_can_open_both_piles_while_an_event_plays()
    {
        var board = Board() with { Spectating = true };
        board.Players[0].Graveyard = ["bear"];
        board.Players[1].Graveyard = ["owl"];
        using var window = Window(board);
        window.Queue.Enqueue(board with { Events = [new TcgEventView(TcgEventType.Damaged, TcgSeat.A, 1, 2, 1, "bear")] });
        window.Queue.Current.Should().NotBeNull();
        ClickPile(window);
        var view = window.Children.OfType<TcgDiscardListView>().Single();
        view.Seat.Should().Be(TcgSeat.A);
        view.Visible.Should().BeTrue();
        view.Close();
        window.OnClick(new ClickEvent { Button = MouseButton.Left, ScreenX = 10, ScreenY = 82 });
        view.Seat.Should().Be(TcgSeat.B);
        view.Visible.Should().BeTrue();
    }
}

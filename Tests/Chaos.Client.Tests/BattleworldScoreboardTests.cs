using Chaos.Client.Rendering;
using System.Reflection;
using Chaos.Client.Controls.Components;
using Chaos.Client.Controls.World;
using Chaos.Client.Controls.World.Hud;
using Chaos.Client.Controls.World.Popups.GroupPanels;
using Chaos.Client.Definitions;
using Chaos.Client.Networking;
using Chaos.Client.Networking.Definitions;
using Chaos.Client.Screens;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Tests;

public sealed class BattleworldScoreboardTests
{
    private static readonly Rectangle SmallViewport = new(0, 0, 640, 310);
    private static readonly Rectangle LargeViewport = new(0, 0, 640, 402);
    private static readonly Rectangle BigViewport = new(0, 0, 1024, 624);

    private static BattleworldScoreRow Row(string name, BattleworldScoreState state = BattleworldScoreState.Place,
        ushort place = 0, string label = "", int? number = null)
        => new() { Name = name, State = state, Place = place, NumberLabel = label, Number = number };

    private static BattleworldScoreboard Board(params BattleworldScoreRow[] rows)
        => new()
        {
            GameName = "Battle Royale",
            Headline = "Zone shrinking",
            SecondsLeft = 125,
            PlayersLeft = 9,
            Rows = new BattleworldList<BattleworldScoreRow> { Items = rows }
        };

    //numbered rows P00..; the own row (index 6 when present) carries Kills 2, the rest Kills 1
    private static (BattleworldScoreboard Board, string OwnName) NumberedBoard(int count, ushort playersLeft)
    {
        var ownIndex = Math.Min(6, count - 1);
        var rows = new BattleworldScoreRow[count];
        for (var i = 0; i < count; i++)
            rows[i] = Row($"P{i:00}", BattleworldScoreState.Alive, label: "Kills", number: i == ownIndex ? 2 : 1);
        var board = Board(rows);
        board.PlayersLeft = playersLeft;
        return (board, $"P{ownIndex:00}");
    }

    private static UILabel Label(BattleworldScoreboardControl control, string name)
        => control.Children.OfType<UILabel>().Single(label => label.Name == name);

    private static List<UILabel> VisibleRowLabels(BattleworldScoreboardControl control)
        => control.Children.OfType<UILabel>().Where(label => label.Name.StartsWith("Row", StringComparison.Ordinal) && label.Visible).ToList();

    //the tile the player stands on: viewport centre, sprite-sized (tile plus sprite overhang)
    private static Rectangle PlayerTile(Rectangle viewport)
        => new(viewport.X + (viewport.Width / 2) - 24, viewport.Y + (viewport.Height / 2) - 24, 48, 48);

    //system-message pane: 48 chars wide, 3 lines, 6px from the viewport's top-left
    private static Rectangle SystemPane(Rectangle viewport)
        => new(viewport.X + 6, viewport.Y, 48 * 6, 3 * 12);

    private static Rectangle QuestTrackerRect(Rectangle viewport)
    {
        var pos = QuestTrackerLayout.Position(viewport, GroupPanelStack.DEFAULT_LEFT_MARGIN);
        return new Rectangle(pos.X, pos.Y, QuestTrackerLayout.WIDTH, 56);
    }

    private static Rectangle EffectsRect(Rectangle viewport)
        => new(viewport.Right - 22, viewport.Y + 2, 22, 230);

    private static BattleworldScoreboardControl ShownControl(Rectangle viewport, BattleworldScoreboard board, string ownName)
    {
        var control = new BattleworldScoreboardControl(viewport);
        control.Show(board, ownName);
        return control;
    }

    private static void AssertClearOfPlayerTileAndChat(BattleworldScoreboardControl control, Rectangle viewport)
    {
        control.Bounds.Intersects(PlayerTile(viewport)).Should().BeFalse("the overlay must never cover the tile the player stands on");
        control.Bounds.Intersects(SystemPane(viewport)).Should().BeFalse("the overlay must never cover the top-left chat/system lines");
        control.Bounds.Bottom.Should().BeLessThanOrEqualTo(viewport.Bottom, "the overlay must stay inside the world view, clear of the HUD below it");
        control.Bounds.Right.Should().BeLessThanOrEqualTo(viewport.Right);
        control.Bounds.X.Should().BeGreaterThanOrEqualTo(viewport.X);
        control.Bounds.Y.Should().BeGreaterThanOrEqualTo(viewport.Y);
    }

    [Test]
    [Arguments(0u, "0:00")]
    [Arguments(45u, "0:45")]
    [Arguments(60u, "1:00")]
    [Arguments(754u, "12:34")]
    public void Clock_IsMinutesColonSeconds(uint seconds, string expected)
        => BattleworldScoreboardControl.ClockText(seconds).Should().Be(expected);

    [Test]
    public void Header_JoinsHeadlineClockAndPlayersLeft()
    {
        var board = Board();
        BattleworldScoreboardControl.HeaderText(board, 125).Should().Be("2:05 - 9 left - Zone shrinking");
        BattleworldScoreboardControl.HeaderText(board, null).Should().Be("9 left - Zone shrinking");

        board.Headline = string.Empty;
        BattleworldScoreboardControl.HeaderText(board, 45).Should().Be("0:45 - 9 left");
    }

    [Test]
    public void CompactLines_AreHeadlineWithClockAndLeftWithOwnNumber()
    {
        var (board, own) = NumberedBoard(8, playersLeft: 5);
        BattleworldScoreboardControl.CompactLine1Text(board, 34).Should().Be("0:34 Zone shrinking");
        BattleworldScoreboardControl.CompactLine1Text(board, null).Should().Be("Zone shrinking");
        BattleworldScoreboardControl.CompactLine2Text(board, own).Should().Be("5 left - Kills 2");
        BattleworldScoreboardControl.CompactLine2Text(board, "Spectator").Should().Be("5 left");
        BattleworldScoreboardControl.CompactLine2Text(board, string.Empty).Should().Be("5 left");
    }

    [Test]
    public void CompactLine2_OwnRowWithoutNumber_ShowsOnlyWhatIsLeft()
    {
        var board = Board(Row("Me", BattleworldScoreState.Alive), Row("You", BattleworldScoreState.Alive));
        BattleworldScoreboardControl.CompactLine2Text(board, "Me").Should().Be("9 left");
    }

    [Test]
    public void RemainingSeconds_CountsDownLocallyByWholeSecondsAndClamps()
    {
        var board = Board();
        var received = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        BattleworldScoreboardControl.RemainingSeconds(board, received, received).Should().Be(125);
        BattleworldScoreboardControl.RemainingSeconds(board, received, received.AddSeconds(61.9)).Should().Be(64);
        BattleworldScoreboardControl.RemainingSeconds(board, received, received.AddSeconds(10_000)).Should().Be(0u);
        BattleworldScoreboardControl.RemainingSeconds(board, received, received.AddSeconds(-30)).Should().Be(125);

        board.SecondsLeft = null;
        BattleworldScoreboardControl.RemainingSeconds(board, received, received.AddMinutes(5)).Should().BeNull();
    }

    [Test]
    public void RowText_ShowsPlaceAliveOrOutAndTheOptionalNumber()
    {
        BattleworldScoreboardControl.RowText(Row("Alice", place: 1)).Should().Be("1. Alice");
        BattleworldScoreboardControl.RowText(Row("Alice")).Should().Be("Alice");
        BattleworldScoreboardControl.RowText(Row("Alice", BattleworldScoreState.Alive)).Should().Be("Alice (alive)");
        BattleworldScoreboardControl.RowText(Row("Alice", BattleworldScoreState.Out)).Should().Be("Alice (out)");
        BattleworldScoreboardControl.RowText(Row("Alice", place: 3, label: "Kills", number: 7)).Should().Be("3. Alice - Kills 7");
        BattleworldScoreboardControl.RowText(Row("Alice", BattleworldScoreState.Alive, number: -2)).Should().Be("Alice (alive) - -2");
        BattleworldScoreboardControl.RowText(Row("Alice", label: "Kills")).Should().Be("Alice");
    }

    [Test]
    public void Sample_EveryRowFollowsThePlaceAliveOutContract()
    {
        var sample = BattleworldScoreboardControl.Sample("Rowan");
        foreach (var row in sample.Rows.Items)
        {
            if (row.State == BattleworldScoreState.Place)
                row.Place.Should().BeGreaterThan(0, $"{row.Name} is a Place row and must carry its one-based rank");
            else
                row.Place.Should().Be(0, $"{row.Name} is {row.State}; Place is ignored and must not pretend a rank");
        }
        BattleworldScoreboardControl.OwnIndex(sample.Rows.Items, "Rowan").Should().BeGreaterThanOrEqualTo(0);
        BattleworldScoreboardControl.CompactLine2Text(sample, "Rowan").Should().EndWith("- Kills 2");
    }

    [Test]
    public void Compact_TwoShortLinesAtTopRight_ClearOfTileChatAndMiddle()
    {
        var (board, own) = NumberedBoard(8, playersLeft: 5);
        board.SecondsLeft = 34;
        var control = ShownControl(SmallViewport, board, own);

        control.IsExpanded.Should().BeFalse();
        control.ShownRowCount.Should().Be(0, "compact shows no standing rows, only the two summary lines");
        Label(control, "CompactLine1").Text.Should().Be("0:34 Zone shrinking");
        Label(control, "CompactLine2").Text.Should().Be("5 left - Kills 2");
        Label(control, "Title").Visible.Should().BeFalse("the game name belongs to the full list");
        VisibleRowLabels(control).Should().BeEmpty();

        control.Width.Should().BeLessThanOrEqualTo(176, "compact is no wider than about 170px");
        control.Bounds.X.Should().BeGreaterThan(SmallViewport.X + (SmallViewport.Width / 2), "compact must not reach the middle of the view");
        control.Height.Should().BeLessThanOrEqualTo(2 * 12 + 16, "compact is exactly two short lines");
        AssertClearOfPlayerTileAndChat(control, SmallViewport);
    }

    [Test]
    public void Compact_AtLargerSize_StaysTopRightAndDoesNotReachTheMiddle()
    {
        var (board, own) = NumberedBoard(8, playersLeft: 5);
        var control = ShownControl(BigViewport, board, own);

        control.Bounds.X.Should().BeGreaterThan(BigViewport.X + (BigViewport.Width / 2));
        control.Width.Should().BeLessThanOrEqualTo(176);
        AssertClearOfPlayerTileAndChat(control, BigViewport);
    }

    [Test]
    public void Compact_WithQuestTracker_MovesBelowIt()
    {
        var (board, own) = NumberedBoard(8, playersLeft: 5);
        var quest = QuestTrackerRect(SmallViewport);
        var control = new BattleworldScoreboardControl(SmallViewport)
        {
            QuestTrackerBoundsProvider = () => quest
        };
        control.Show(board, own);

        control.Bounds.Intersects(quest).Should().BeFalse("compact must stay clear of the quest tracker");
        control.Y.Should().BeGreaterThanOrEqualTo(quest.Bottom);
        AssertClearOfPlayerTileAndChat(control, SmallViewport);
    }

    [Test]
    public void Compact_WithEffects_SitsBesideTheEffectBar()
    {
        var (board, own) = NumberedBoard(8, playersLeft: 5);
        var effects = EffectsRect(SmallViewport);
        var control = new BattleworldScoreboardControl(SmallViewport)
        {
            EffectsBoundsProvider = () => effects
        };
        control.Show(board, own);

        control.Bounds.Intersects(effects).Should().BeFalse("compact must stay clear of the effects strip");
        control.Bounds.Right.Should().BeLessThanOrEqualTo(effects.X);
        AssertClearOfPlayerTileAndChat(control, SmallViewport);
    }

    [Test]
    public void Compact_WithQuestTrackerAndEffects_MovesBelowAndBesideBoth()
    {
        var (board, own) = NumberedBoard(8, playersLeft: 5);
        var quest = QuestTrackerRect(SmallViewport);
        var effects = EffectsRect(SmallViewport);
        var control = new BattleworldScoreboardControl(SmallViewport)
        {
            QuestTrackerBoundsProvider = () => quest,
            EffectsBoundsProvider = () => effects
        };
        control.Show(board, own);

        control.Bounds.Intersects(quest).Should().BeFalse();
        control.Bounds.Intersects(effects).Should().BeFalse();
        control.Y.Should().BeGreaterThanOrEqualTo(quest.Bottom);
        control.Bounds.Right.Should().BeLessThanOrEqualTo(effects.X);
        AssertClearOfPlayerTileAndChat(control, SmallViewport);
    }

    [Test]
    public void Compact_WhenQuestTrackerAppears_MovesOnNextUpdate()
    {
        var (board, own) = NumberedBoard(8, playersLeft: 5);
        Rectangle? quest = null;
        var control = new BattleworldScoreboardControl(SmallViewport)
        {
            QuestTrackerBoundsProvider = () => quest
        };
        control.Show(board, own);
        var topY = control.Y;

        quest = QuestTrackerRect(SmallViewport);
        control.Update(new GameTime());

        control.Y.Should().BeGreaterThan(topY, "a tracker showing mid-match pushes the board below it");
        control.Bounds.Intersects(quest.Value).Should().BeFalse();
    }

    [Test]
    public void Expanded_ShowsGameNameClickAgainClosesAndIsMoreSeeThrough()
    {
        var (board, own) = NumberedBoard(8, playersLeft: 5);
        var control = ShownControl(SmallViewport, board, own);
        var compactAlpha = control.BackgroundColor!.Value.A;

        control.OnClick(new ClickEvent { Button = MouseButton.Left });

        control.IsExpanded.Should().BeTrue();
        control.ShownRowCount.Should().Be(8);
        Label(control, "Title").Visible.Should().BeTrue();
        Label(control, "Title").Text.Should().Be("Battle Royale");
        VisibleRowLabels(control).Should().HaveCount(8);
        control.BackgroundColor!.Value.A.Should().BeLessThan(compactAlpha, "the full list is more see-through than the compact form");
        control.BackgroundColor.Value.A.Should().BeLessThanOrEqualTo(180, "the full list is more see-through than the old opaque fill");

        control.OnClick(new ClickEvent { Button = MouseButton.Left });

        control.IsExpanded.Should().BeFalse("a second click closes the full list again");
        Label(control, "Title").Visible.Should().BeFalse();
        control.ShownRowCount.Should().Be(0);
    }

    [Test]
    public void TheLastLineOfTheFullListOpensTheWindow()
    {
        var (board, own) = NumberedBoard(2, playersLeft: 2);
        var control = ShownControl(LargeViewport, board, own);
        var opened = 0;
        control.MenuRequested += () => opened++;
        var line = Label(control, "MenuLine");
        line.Visible.Should().BeFalse("the compact board has no room for it");
        control.ToggleExpanded();
        line.Visible.Should().BeTrue();
        (line.Y + line.Height).Should().BeLessThanOrEqualTo(control.Height);

        control.OnClick(new ClickEvent { Button = MouseButton.Left, ScreenX = line.ScreenX + 5, ScreenY = line.ScreenY + 3 });
        opened.Should().Be(1);
        control.IsExpanded.Should().BeTrue();
        control.OnClick(new ClickEvent { Button = MouseButton.Left, ScreenX = control.ScreenX + 5, ScreenY = control.ScreenY + 5 });
        opened.Should().Be(1);
        control.IsExpanded.Should().BeFalse();
    }

    [Test]
    public void Expanded_TwoRowsAllFitWithNoMoreFooter()
    {
        var (board, own) = NumberedBoard(2, playersLeft: 2);
        var control = ShownControl(LargeViewport, board, own);
        control.ToggleExpanded();

        control.ShownRowCount.Should().Be(2);
        Label(control, "Footer").Text.Should().NotStartWith("+");
        AssertClearOfPlayerTileAndChat(control, LargeViewport);
    }

    [Test]
    public void Expanded_64RowsAt640_BothHudsStayInViewportClearOfTileAndPinTheMoreFooter()
    {
        foreach (var viewport in new[] { SmallViewport, LargeViewport })
        {
            var (board, own) = NumberedBoard(64, playersLeft: 64);
            var control = ShownControl(viewport, board, own);
            control.ToggleExpanded();

            control.ShownRowCount.Should().BeLessThan(64, "only as many rows as fit are laid out");
            control.TotalRowCount.Should().Be(64);
            AssertClearOfPlayerTileAndChat(control, viewport);

            var footer = Label(control, "Footer");
            footer.Visible.Should().BeTrue();
            footer.Text.Should().StartWith($"+{64 - control.ShownRowCount} more");

            foreach (var row in VisibleRowLabels(control))
            {
                (control.Y + row.Y).Should().BeGreaterThanOrEqualTo(viewport.Y);
                (control.Y + row.Y + row.Height).Should().BeLessThanOrEqualTo(viewport.Bottom,
                    "no laid-out row may start below the viewport, over the centre-bottom HUD");
            }
            (control.Y + footer.Y + footer.Height).Should().BeLessThanOrEqualTo(viewport.Bottom, "the +N more footer stays pinned inside the viewport");
            control.Bounds.Bottom.Should().BeLessThanOrEqualTo(480, "nothing draws over the HUD below the world view at 640x480");
        }
    }

    [Test]
    public void Expanded_WithQuestTrackerAndEffects_StillClearsTileChatAndHud()
    {
        var quest = QuestTrackerRect(SmallViewport);
        var effects = EffectsRect(SmallViewport);
        var (board, own) = NumberedBoard(64, playersLeft: 64);
        var control = new BattleworldScoreboardControl(SmallViewport)
        {
            QuestTrackerBoundsProvider = () => quest,
            EffectsBoundsProvider = () => effects
        };
        control.Show(board, own);
        control.ToggleExpanded();

        control.Y.Should().BeGreaterThanOrEqualTo(quest.Bottom);
        control.Bounds.Right.Should().BeLessThanOrEqualTo(effects.X);
        control.Bounds.Intersects(quest).Should().BeFalse();
        control.Bounds.Intersects(effects).Should().BeFalse();
        AssertClearOfPlayerTileAndChat(control, SmallViewport);
        Label(control, "Footer").Text.Should().StartWith($"+{64 - control.ShownRowCount} more");
    }

    [Test]
    public void Expanded_AtLargerSize_ShowsMoreRowsThanAt640()
    {
        var (smallBoard, smallOwn) = NumberedBoard(64, playersLeft: 64);
        var small = ShownControl(SmallViewport, smallBoard, smallOwn);
        small.ToggleExpanded();

        var (bigBoard, bigOwn) = NumberedBoard(64, playersLeft: 64);
        var big = ShownControl(BigViewport, bigBoard, bigOwn);
        big.ToggleExpanded();

        big.ShownRowCount.Should().BeGreaterThan(small.ShownRowCount, "as many rows as fit: a taller view fits more");
        AssertClearOfPlayerTileAndChat(big, BigViewport);
        AssertClearOfPlayerTileAndChat(small, SmallViewport);
    }

    [Test]
    public void NewMatch_StartsCompact_SameMatchUpdateKeepsExpanded()
    {
        var (board, own) = NumberedBoard(8, playersLeft: 9);
        var control = ShownControl(SmallViewport, board, own);
        control.ToggleExpanded();
        control.IsExpanded.Should().BeTrue();

        var (sameMatch, _) = NumberedBoard(8, playersLeft: 8);
        control.Show(sameMatch, own);
        control.IsExpanded.Should().BeTrue("a routine update inside the match keeps the board open");

        var (newMatch, _) = NumberedBoard(8, playersLeft: 40);
        control.Show(newMatch, own);
        control.IsExpanded.Should().BeFalse("a new match starts compact again");

        control.ToggleExpanded();
        control.Clear();
        control.Show(newMatch, own);
        control.IsExpanded.Should().BeFalse("after a hide/disconnect the next match starts compact");
    }

    [Test]
    public void PositionFor_IsTopRightClearOfTrackerAndEffects()
    {
        var viewport = SmallViewport;
        var quest = QuestTrackerRect(viewport);
        var effects = EffectsRect(viewport);

        var plain = BattleworldScoreboardControl.PositionFor(viewport, 170, null, null);
        plain.X.Should().BeGreaterThan(viewport.Width / 2);
        plain.Y.Should().Be(viewport.Y + 4);

        var belowQuest = BattleworldScoreboardControl.PositionFor(viewport, 170, quest, null);
        belowQuest.Y.Should().BeGreaterThanOrEqualTo(quest.Bottom);

        var besideEffects = BattleworldScoreboardControl.PositionFor(viewport, 170, null, effects);
        (besideEffects.X + 170).Should().BeLessThanOrEqualTo(effects.X);

        var both = BattleworldScoreboardControl.PositionFor(viewport, 260, quest, effects);
        both.Y.Should().BeGreaterThanOrEqualTo(quest.Bottom);
        (both.X + 260).Should().BeLessThanOrEqualTo(effects.X);
    }

    [Test]
    public void Update_WithControlledClock_RefreshesTheCompactClockHeader()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var (board, own) = NumberedBoard(2, playersLeft: 2);
        var control = new BattleworldScoreboardControl(SmallViewport) { Clock = () => now };
        control.Show(board, own);
        Label(control, "CompactLine1").Text.Should().Be("2:05 Zone shrinking");

        control.Update(new GameTime());
        Label(control, "CompactLine1").Text.Should().Be("2:05 Zone shrinking", "no elapsed second, no header rewrite");

        now = now.AddSeconds(61);
        control.Update(new GameTime());
        Label(control, "CompactLine1").Text.Should().Be("1:04 Zone shrinking", "Update must refresh the locally counted-down clock");
    }

    [Test]
    public void Update_WithControlledClock_RefreshesTheExpandedHeader()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var (board, own) = NumberedBoard(2, playersLeft: 2);
        var control = new BattleworldScoreboardControl(SmallViewport) { Clock = () => now };
        control.Show(board, own);
        control.ToggleExpanded();
        Label(control, "Header").Text.Should().Be("2:05 - 2 left - Zone shrinking");

        now = now.AddSeconds(5);
        control.Update(new GameTime());

        Label(control, "Header").Text.Should().Be("2:00 - 2 left - Zone shrinking");
    }

    private sealed class UpdateProbe : UIElement
    {
        public int Updates;
        public override void Update(GameTime gameTime)
        {
            Updates++;
            base.Update(gameTime);
        }
    }

    [Test]
    public void Update_CallsBaseUpdate_SoChildrenTick()
    {
        var control = ShownControl(SmallViewport, Board(Row("A", BattleworldScoreState.Alive)), "A");
        var probe = new UpdateProbe();
        control.AddChild(probe);

        control.Update(new GameTime());

        probe.Updates.Should().Be(1, "base.Update propagates the frame to children");
    }

    [Test]
    public void Lifecycle_ForgetsOnlyOnDisconnectLoginRedirectAndNewMatch()
    {
        BattleworldScoreboardLifecycle.ShouldForgetOnStateChange(ConnectionState.Disconnected).Should().BeTrue();
        BattleworldScoreboardLifecycle.ShouldForgetOnStateChange(ConnectionState.Login).Should().BeTrue();
        BattleworldScoreboardLifecycle.ShouldForgetOnStateChange(ConnectionState.World).Should().BeFalse("an in-match map change reaches the world state and must survive");
        BattleworldScoreboardLifecycle.ShouldForgetOnStateChange(ConnectionState.Connecting).Should().BeFalse();
        BattleworldScoreboardLifecycle.ShouldForgetOnStateChange(ConnectionState.Lobby).Should().BeFalse();
        BattleworldScoreboardLifecycle.ShouldForgetOnRedirect().Should().BeTrue();

        var (first, _) = NumberedBoard(8, playersLeft: 9);
        BattleworldScoreboardLifecycle.IsNewMatch(null, first).Should().BeTrue();
        BattleworldScoreboardLifecycle.IsNewMatch(first, first).Should().BeFalse();
        var (updated, _) = NumberedBoard(8, playersLeft: 8);
        BattleworldScoreboardLifecycle.IsNewMatch(first, updated).Should().BeFalse("players left only falls inside a match");
        var (newMatch, _) = NumberedBoard(8, playersLeft: 40);
        BattleworldScoreboardLifecycle.IsNewMatch(updated, newMatch).Should().BeTrue("players left jumping back up is a new match");
        var (otherGame, _) = NumberedBoard(8, playersLeft: 8);
        otherGame.GameName = "Team Royale";
        BattleworldScoreboardLifecycle.IsNewMatch(updated, otherGame).Should().BeTrue();
    }

    private static WorldScreen ScreenWithShownScoreboard(out BattleworldScoreboardControl control)
    {
        var screen = new WorldScreen();
        typeof(WorldScreen).GetProperty(nameof(WorldScreen.Root))!.SetValue(screen, new UIPanel());
        control = ShownControl(SmallViewport, Board(Row("A", BattleworldScoreState.Alive)), "A");
        typeof(WorldScreen).GetField("BattleworldScoreboard", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(screen, control);
        return screen;
    }

    private static void InvokeHandler(WorldScreen screen, string name, params object[] args)
        => typeof(WorldScreen).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(screen, args);

    [Test]
    public void Compact_lines_fit_their_labels_so_the_clock_is_never_cut()
    {
        foreach (var headline in new[] { "Zone shrinking", "Final zone", "Next shrink" })
        {
            var board = Board(Row("A", BattleworldScoreState.Alive));
            board.Headline = headline;
            board.SecondsLeft = 754;
            var control = ShownControl(SmallViewport, board, "A");

            foreach (var name in new[] { "CompactLine1", "CompactLine2" })
            {
                var label = Label(control, name);
                TextRenderer.MeasureWidth(label.Text).Should().BeLessThanOrEqualTo(label.Width - label.PaddingLeft - label.PaddingRight, label.Text);
            }
        }
    }

    [Test]
    public void ScreenHandlers_ClearOnDisconnectLoginRedirectAndHidden_SurviveInMatch()
    {
        var screen = ScreenWithShownScoreboard(out var control);

        InvokeHandler(screen, "HandleBattleworldStateChanged", ConnectionState.World, ConnectionState.World);
        control.HasCurrent.Should().BeTrue("an in-match map change (world to world) keeps the overlay");

        InvokeHandler(screen, "HandleBattleworldStateChanged", ConnectionState.World, ConnectionState.Disconnected);
        control.HasCurrent.Should().BeFalse("disconnect forgets the overlay");

        control.Show(Board(Row("A", BattleworldScoreState.Alive)), "A");
        InvokeHandler(screen, "HandleBattleworldStateChanged", ConnectionState.World, ConnectionState.Login);
        control.HasCurrent.Should().BeFalse("arriving at login forgets the overlay");

        control.Show(Board(Row("A", BattleworldScoreState.Alive)), "A");
        InvokeHandler(screen, "HandleBattleworldRedirect", default(RedirectInfo));
        control.HasCurrent.Should().BeFalse("a redirect (server change) forgets the overlay");

        control.Show(Board(Row("A", BattleworldScoreState.Alive)), "A");
        var hidden = Board(Row("A", BattleworldScoreState.Alive));
        hidden.Hidden = true;
        InvokeHandler(screen, "HandleBattleworldDisplay",
            new BattleworldDisplayArgs { Type = BattleworldDisplayType.Scoreboard, Scoreboard = hidden });
        control.HasCurrent.Should().BeFalse("a Hidden scoreboard clears the overlay");
        control.Visible.Should().BeFalse();

        control.Show(Board(Row("A", BattleworldScoreState.Alive)), "A");
        InvokeHandler(screen, "HandleBattleworldDisplay",
            new BattleworldDisplayArgs { Type = BattleworldDisplayType.Notice });
        control.HasCurrent.Should().BeTrue("non-scoreboard displays are not this overlay's business");
    }

    [Test]
    public void Show_HiddenForgetsAndRightClickIsAbsorbedWithoutToggling()
    {
        var (board, own) = NumberedBoard(8, playersLeft: 5);
        var control = ShownControl(SmallViewport, board, own);

        control.OnClick(new ClickEvent { Button = MouseButton.Right });
        control.IsExpanded.Should().BeFalse("a right click inside the frame is absorbed without toggling");

        board.Hidden = true;
        control.Show(board, own);
        control.Visible.Should().BeFalse();
        control.HasCurrent.Should().BeFalse();
        control.ShownRowCount.Should().Be(0);
        control.IsExpanded.Should().BeFalse();
    }

    [Test]
    public void IdleUpdates_AllocateNothing()
    {
        var control = new BattleworldScoreboardControl(new Rectangle(0, 0, 640, 310));
        control.Show(Board(Row("A")), "A");

        //MonoGame passes one reused GameTime instance per frame, so the idle loop must too
        var time = new GameTime();
        for (var i = 0; i < 10; i++)
            control.Update(time);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
            control.Update(time);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        allocated.Should().Be(0);
    }

    [Test]
    public void NoTimerBoard_IdleUpdates_AllocateNothing()
    {
        var control = new BattleworldScoreboardControl(new Rectangle(0, 0, 640, 310));
        var board = Board(Row("A"));
        board.SecondsLeft = null;
        control.Show(board, "A");
        var time = new GameTime();
        control.Update(time);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
            control.Update(time);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0);
    }
}

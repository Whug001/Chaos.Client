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
        Label(control, "Clock").Text.Should().Be("0:34");
        Label(control, "CompactHeadline").Text.Should().Be("Zone shrinking");
        Label(control, "CompactLine2").Text.Should().Be("5 left - Kills 2");
        Label(control, "Title").Visible.Should().BeFalse("the game name belongs to the full list");
        VisibleRowLabels(control).Should().BeEmpty();

        control.Width.Should().BeLessThanOrEqualTo(220, "compact is no wider than the slim frame needs");
        control.Bounds.X.Should().BeGreaterThan(SmallViewport.X + (SmallViewport.Width / 2), "compact must not reach the middle of the view");
        control.Height.Should().Be(48, "compact is just the two slim borders");
        AssertClearOfPlayerTileAndChat(control, SmallViewport);
    }

    [Test]
    public void Compact_AtLargerSize_StaysTopRightAndDoesNotReachTheMiddle()
    {
        var (board, own) = NumberedBoard(8, playersLeft: 5);
        var control = ShownControl(BigViewport, board, own);

        control.Bounds.X.Should().BeGreaterThan(BigViewport.X + (BigViewport.Width / 2));
        control.Width.Should().BeLessThanOrEqualTo(220);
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
    public void Expanded_ShowsGameNameClickAgainClosesAndDrawsSolidWood()
    {
        var (board, own) = NumberedBoard(8, playersLeft: 5);
        var control = ShownControl(SmallViewport, board, own);

        control.BackgroundColor.Should().BeNull("the compact board is the solid slim wooden frame, with no translucent fill");
        control.BorderColor.Should().BeNull();

        control.OnClick(new ClickEvent { Button = MouseButton.Left });

        control.IsExpanded.Should().BeTrue();
        control.ShownRowCount.Should().Be(8);
        Label(control, "Title").Visible.Should().BeTrue();
        Label(control, "Title").Text.Should().Be("Battle Royale");
        VisibleRowLabels(control).Should().HaveCount(8);
        control.BackgroundColor.Should().BeNull("the full list is the solid ornate wooden frame, not a see-through fill");
        control.BorderColor.Should().BeNull();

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
        line.Y.Should().BeGreaterThanOrEqualTo(control.Height - OrnateFrame.BORDER_BOTTOM_HEIGHT,
            "the Battleworld-window line rides in the ornate footer, where the poll shows its hint");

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
        Label(control, "Footer").Visible.Should().BeFalse("two rows fit with nothing more to say");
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
            control.ShownRowCount.Should().BeGreaterThanOrEqualTo(1,
                "even with the taller wooden frame, at least one row plus the +N more line fits at 640x480 with each HUD");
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
        control.ShownRowCount.Should().BeGreaterThanOrEqualTo(1, "at least one row plus +N more fits beside both HUDs");
        Label(control, "Footer").Text.Should().StartWith($"+{64 - control.ShownRowCount} more");
    }

    [Test]
    [Arguments(106)]
    [Arguments(94)]
    [Arguments(10)]
    public void Expanded_WhenTheQuestTrackerLeavesNoRoom_CoversItInsteadOfLosingRowsOrFooter(int roomBelowTracker)
    {
        var tracker = QuestTrackerRect(SmallViewport);
        tracker.Height = SmallViewport.Bottom - 8 - roomBelowTracker - tracker.Y;
        var (board, own) = NumberedBoard(64, playersLeft: 64);
        var control = new BattleworldScoreboardControl(SmallViewport) { QuestTrackerBoundsProvider = () => tracker };
        control.Show(board, own);
        control.ToggleExpanded();

        control.ShownRowCount.Should().BeGreaterThan(6, "the list opens at the top of the view, over the tracker");
        AssertExpandedLayout(control, SmallViewport, ownIndex: 6);

        control.ToggleExpanded();
        control.Y.Should().BeGreaterThanOrEqualTo(tracker.Bottom, "the compact board goes back below the tracker");
    }

    [Test]
    public void EveryLabel_IsTallEnoughForItsShadow()
    {
        var (board, own) = NumberedBoard(8, playersLeft: 5);
        var control = ShownControl(LargeViewport, board, own);
        control.ToggleExpanded();

        foreach (var label in control.Children.OfType<UILabel>())
            label.Height.Should().BeGreaterThanOrEqualTo(TextRenderer.CHAR_HEIGHT + 1, $"{label.Name}'s shadow hangs one row below its glyphs");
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
        Label(control, "Clock").Text.Should().Be("2:05");
        Label(control, "CompactHeadline").Text.Should().Be("Zone shrinking");

        control.Update(new GameTime());
        Label(control, "Clock").Text.Should().Be("2:05", "no elapsed second, no header rewrite");

        now = now.AddSeconds(61);
        control.Update(new GameTime());
        Label(control, "Clock").Text.Should().Be("1:04", "Update must refresh the locally counted-down clock");
    }

    [Test]
    public void Update_WithControlledClock_RefreshesTheExpandedHeader()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var (board, own) = NumberedBoard(2, playersLeft: 2);
        var control = new BattleworldScoreboardControl(SmallViewport) { Clock = () => now };
        control.Show(board, own);
        control.ToggleExpanded();
        Label(control, "Clock").Text.Should().Be("2:05");
        Label(control, "Header").Text.Should().Be("2 left - Zone shrinking");

        now = now.AddSeconds(5);
        control.Update(new GameTime());

        Label(control, "Clock").Text.Should().Be("2:00");
        Label(control, "Header").Text.Should().Be("2 left - Zone shrinking");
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

            foreach (var name in new[] { "Clock", "CompactHeadline", "CompactLine2" })
            {
                var label = Label(control, name);
                //the shadow takes a pixel on each side of the glyphs, inside the label's own padding
                (TextRenderer.MeasureWidth(label.Text) + 2).Should().BeLessThanOrEqualTo(label.Width - label.PaddingLeft - label.PaddingRight, label.Text);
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

    private static void ClickAt(BattleworldScoreboardControl control, int screenX, int screenY)
        => control.OnClick(new ClickEvent { Button = MouseButton.Left, ScreenX = screenX, ScreenY = screenY });

    //the shadow takes a pixel on each side of the glyphs, inside the label's own padding
    private static void AssertTextFitsLabel(UILabel label)
        => (TextRenderer.MeasureWidth(label.Text) + 2).Should()
            .BeLessThanOrEqualTo(label.Width - label.PaddingLeft - label.PaddingRight, label.Text);

    private static void AssertInsideCornerBand(BattleworldScoreboardControl control, UILabel label)
    {
        label.X.Should().BeGreaterThanOrEqualTo(OrnateFrame.CORNER_WIDTH, $"{label.Name} must never sit over a corner ornament");
        (label.X + label.Width).Should().BeLessThanOrEqualTo(control.Width - OrnateFrame.CORNER_WIDTH, label.Name);
    }

    [Test]
    public void Compact_SizeLimits_SlimCornersNeverCrossAtSmallestOrLargest()
    {
        var shortestBoard = Board(Row("A", BattleworldScoreState.Alive));
        shortestBoard.Headline = string.Empty;
        shortestBoard.SecondsLeft = 0;
        shortestBoard.PlayersLeft = 5;
        var shortest = ShownControl(SmallViewport, shortestBoard, "Spectator");

        shortest.Width.Should().Be(TextRenderer.MeasureWidth("5 left") + 4 + (2 * OrnateFrame.CORNER_WIDTH),
            "the shortest lines size the panel, corner band included");
        shortest.Height.Should().Be(48);

        var (largestBoard, own) = NumberedBoard(8, playersLeft: 5);
        largestBoard.Headline = new string('A', 60);
        largestBoard.SecondsLeft = 754;
        var largest = ShownControl(BigViewport, largestBoard, own);

        largest.Width.Should().Be(220, "the longest lines stop at the compact maximum");
        largest.Height.Should().Be(48);

        foreach (var control in new[] { shortest, largest })
        {
            control.Width.Should().BeGreaterThan(2 * OrnateFrame.CORNER_WIDTH, "left and right corners never cross");
            control.Height.Should().BeGreaterThanOrEqualTo(2 * OrnateFrame.CORNER_TOP_HEIGHT, "top and mirrored bottom corners never cross");
            control.Height.Should().BeLessThanOrEqualTo(56, "compact stays small");
        }
    }

    [Test]
    public void Compact_TextInsideBorder_ForShortestAndLongestLines()
    {
        var shortestBoard = Board(Row("A", BattleworldScoreState.Alive));
        shortestBoard.Headline = string.Empty;
        shortestBoard.SecondsLeft = 0;
        shortestBoard.PlayersLeft = 5;
        var shortest = ShownControl(SmallViewport, shortestBoard, "Spectator");

        Label(shortest, "Clock").Text.Should().Be("0:00");
        Label(shortest, "CompactHeadline").Visible.Should().BeFalse("no headline, no headline label");
        foreach (var name in new[] { "Clock", "CompactLine2" })
        {
            var label = Label(shortest, name);
            AssertInsideCornerBand(shortest, label);
            AssertTextFitsLabel(label);
        }

        var longestBoard = Board(Row("A", BattleworldScoreState.Alive));
        longestBoard.Headline = "Zone shrinking now";
        longestBoard.SecondsLeft = 754;
        var longest = ShownControl(SmallViewport, longestBoard, "Spectator");

        foreach (var name in new[] { "Clock", "CompactHeadline", "CompactLine2" })
        {
            var label = Label(longest, name);
            AssertInsideCornerBand(longest, label);
            AssertTextFitsLabel(label);
        }

        var overflowBoard = Board(Row("A", BattleworldScoreState.Alive));
        overflowBoard.Headline = new string('A', 60);
        overflowBoard.SecondsLeft = 754;
        var overflow = ShownControl(SmallViewport, overflowBoard, "Spectator");

        overflow.Width.Should().Be(220);
        AssertInsideCornerBand(overflow, Label(overflow, "Clock"));
        AssertTextFitsLabel(Label(overflow, "Clock"));
        AssertInsideCornerBand(overflow, Label(overflow, "CompactHeadline"));
        AssertInsideCornerBand(overflow, Label(overflow, "CompactLine2"));
    }

    private static void AssertExpandedLayout(BattleworldScoreboardControl control, Rectangle viewport, int ownIndex)
    {
        AssertClearOfPlayerTileAndChat(control, viewport);

        var visible = control.Children.OfType<UILabel>().Where(label => label.Visible).ToList();

        foreach (var label in visible)
        {
            label.X.Should().BeGreaterThanOrEqualTo(0, label.Name);
            label.Y.Should().BeGreaterThanOrEqualTo(0, label.Name);
            (label.X + label.Width).Should().BeLessThanOrEqualTo(control.Width, label.Name);
            (label.Y + label.Height).Should().BeLessThanOrEqualTo(control.Height, label.Name);
        }

        for (var i = 0; i < visible.Count; i++)
            for (var j = i + 1; j < visible.Count; j++)
                visible[i].Bounds.Intersects(visible[j].Bounds).Should().BeFalse($"{visible[i].Name} overlaps {visible[j].Name}");

        var title = Label(control, "Title");
        (title.Y + title.Height).Should().BeLessThanOrEqualTo(OrnateFrame.CORNER_TOP_HEIGHT, "the game name rides in the top border");
        AssertInsideCornerBand(control, title);
        AssertTextFitsLabel(title);

        var clock = Label(control, "Clock");
        var header = Label(control, "Header");

        if (clock.Visible)
        {
            AssertTextFitsLabel(clock);
            (clock.Y + clock.Height).Should().BeLessThanOrEqualTo(header.Y + header.Height);
            clock.Y.Should().Be(header.Y, "clock and header share one centred line");
        }

        AssertTextFitsLabel(header);

        var divider = BattleworldScoreboardControl.DividerRect(control.Width);
        divider.Y.Should().BeGreaterThanOrEqualTo(header.Y + header.Height, "the divider sits below the header");

        var rows = VisibleRowLabels(control);
        rows.Should().HaveCount(control.ShownRowCount);

        if (rows.Count > 0)
        {
            (divider.Y + divider.Height).Should().BeLessThanOrEqualTo(rows[0].Y, "the divider sits above the first row");

            foreach (var row in rows)
                AssertTextFitsLabel(row);

            control.OwnRowMarkerY.Should().Be(rows[ownIndex].Y, "the gold marker stands beside the viewer's own row");
            var marker = BattleworldScoreboardControl.OwnMarkerRect(control.OwnRowMarkerY);
            marker.X.Should().Be(12);
            (marker.X + marker.Width).Should().BeLessThan(rows[ownIndex].X, "the marker is beside the row text, never under it");
            marker.Y.Should().BeGreaterThanOrEqualTo(rows[ownIndex].Y);
            (marker.Y + marker.Height).Should().BeLessThanOrEqualTo(rows[ownIndex].Y + rows[ownIndex].Height);
        }

        var footerTop = control.Height - OrnateFrame.BORDER_BOTTOM_HEIGHT;
        var footer = Label(control, "Footer");

        if (footer.Visible)
        {
            AssertTextFitsLabel(footer);
            (footer.Y + footer.Height).Should().BeLessThanOrEqualTo(footerTop, "the +N more line stops above the ornate footer");

            if (rows.Count > 0)
                footer.Y.Should().BeGreaterThanOrEqualTo(rows[^1].Y + rows[^1].Height, "the +N more line sits below the last row");
        }

        var menuLine = Label(control, "MenuLine");
        menuLine.Visible.Should().BeTrue();
        menuLine.Y.Should().BeGreaterThanOrEqualTo(footerTop, "the Battleworld-window line is inside the ornate footer");
        AssertInsideCornerBand(control, menuLine);
        AssertTextFitsLabel(menuLine);
    }

    [Test]
    public void Expanded_TwoRows_LayoutInsidePanelWithFooterLineInOrnateFooter()
    {
        var (board, own) = NumberedBoard(2, playersLeft: 2);
        var control = ShownControl(LargeViewport, board, own);
        control.ToggleExpanded();

        control.ShownRowCount.Should().Be(2);
        AssertExpandedLayout(control, LargeViewport, ownIndex: 1);
    }

    [Test]
    public void Expanded_EightRows_LayoutWithClickToShowFewer()
    {
        var (board, own) = NumberedBoard(8, playersLeft: 5);
        var control = ShownControl(LargeViewport, board, own);
        control.ToggleExpanded();

        control.ShownRowCount.Should().Be(8);
        Label(control, "Footer").Visible.Should().BeTrue();
        Label(control, "Footer").Text.Should().Be("Click to show fewer");
        AssertExpandedLayout(control, LargeViewport, ownIndex: 6);
    }

    [Test]
    public void Expanded_SixtyFourRows_LayoutKeepsARowAndTheMoreLine()
    {
        var (board, own) = NumberedBoard(64, playersLeft: 64);
        var control = ShownControl(SmallViewport, board, own);
        control.ToggleExpanded();

        control.ShownRowCount.Should().BeGreaterThanOrEqualTo(1);
        control.ShownRowCount.Should().BeLessThan(64);
        Label(control, "Footer").Text.Should().StartWith($"+{64 - control.ShownRowCount} more");
        AssertExpandedLayout(control, SmallViewport, ownIndex: 6);
    }

    [Test]
    public void Expanded_ClickAnywhereInFooterOpensWindow_ClickOnRowsOrMoreLineToggles()
    {
        var (board, own) = NumberedBoard(8, playersLeft: 5);
        var control = ShownControl(LargeViewport, board, own);
        var opened = 0;
        control.MenuRequested += () => opened++;
        control.ToggleExpanded();

        var firstRow = VisibleRowLabels(control)[0];
        ClickAt(control, control.ScreenX + 30, control.ScreenY + firstRow.Y + 3);
        opened.Should().Be(0, "a row click only toggles the list");
        control.IsExpanded.Should().BeFalse();

        control.ToggleExpanded();
        var footer = Label(control, "Footer");
        footer.Visible.Should().BeTrue();
        ClickAt(control, control.ScreenX + 30, control.ScreenY + footer.Y + 3);
        opened.Should().Be(0, "the +N more line is a row click, not the footer");
        control.IsExpanded.Should().BeFalse();

        control.ToggleExpanded();
        var footerTop = control.ScreenY + control.Height - OrnateFrame.BORDER_BOTTOM_HEIGHT;
        ClickAt(control, control.ScreenX + 2, footerTop + 1);
        opened.Should().Be(1, "anywhere in the ornate footer opens the Battleworld window, not just its words");
        control.IsExpanded.Should().BeTrue();

        var menuLine = Label(control, "MenuLine");
        ClickAt(control, menuLine.ScreenX + 3, menuLine.ScreenY + 3);
        opened.Should().Be(2);

        ClickAt(control, control.ScreenX + 2, control.ScreenY + control.Height - 1);
        opened.Should().Be(3, "the footer's bottom edge is still the footer");

        ClickAt(control, control.ScreenX + 30, control.ScreenY + 5);
        control.IsExpanded.Should().BeFalse();
        ClickAt(control, control.ScreenX + 30, control.ScreenY + control.Height - 1);
        control.IsExpanded.Should().BeTrue("the compact board's bottom slim border is not a footer: it toggles back open");
        opened.Should().Be(3);
    }

    [Test]
    public void PollColours_TitleClockRowsOwnOutMarkerAndShadow()
    {
        var gold = new Color(252, 215, 80);
        var silver = new Color(201, 198, 182);

        var (compactBoard, compactOwn) = NumberedBoard(8, playersLeft: 5);
        var compact = ShownControl(SmallViewport, compactBoard, compactOwn);
        Label(compact, "Clock").ForegroundColor.Should().Be(gold);
        Label(compact, "CompactHeadline").ForegroundColor.Should().Be(gold);
        Label(compact, "CompactLine2").ForegroundColor.Should().Be(silver);

        foreach (var name in new[] { "Clock", "CompactHeadline", "CompactLine2" })
            Label(compact, name).ShadowStyle.Should().Be(ShadowStyle.BothSides, $"{name} carries the black shadow");

        var board = Board(
            Row("Me", BattleworldScoreState.Alive),
            Row("You", BattleworldScoreState.Alive),
            Row("Gone", BattleworldScoreState.Out));
        var control = ShownControl(LargeViewport, board, "Me");
        control.ToggleExpanded();

        Label(control, "Title").ForegroundColor.Should().Be(gold);
        Label(control, "Clock").ForegroundColor.Should().Be(gold);
        Label(control, "Header").ForegroundColor.Should().Be(silver);
        Label(control, "MenuLine").ForegroundColor.Should().Be(new Color(214, 190, 146));
        Label(control, "Footer").ForegroundColor.Should().Be(new Color(214, 190, 146));

        var rows = VisibleRowLabels(control);
        rows[0].ForegroundColor.Should().Be(new Color(255, 255, 255), "the viewer's own row is white");
        rows[1].ForegroundColor.Should().Be(silver, "the other rows are silver");
        rows[2].ForegroundColor.Should().Be(new Color(150, 150, 150), "players who are out are dimmed grey");

        foreach (var label in control.Children.OfType<UILabel>().Where(label => label.Visible))
            label.ShadowStyle.Should().Be(ShadowStyle.BothSides, $"{label.Name} carries the black shadow");

        control.OwnRowMarkerY.Should().Be(rows[0].Y);
        var marker = BattleworldScoreboardControl.OwnMarkerRect(control.OwnRowMarkerY);
        marker.X.Should().Be(12);
        marker.Width.Should().Be(4);
        (marker.X + marker.Width).Should().BeLessThan(rows[0].X);
    }

    [Test]
    public void Clock_LowTimeColour_OnlyTheClockTurnsInTheLastTenSeconds()
    {
        var gold = new Color(252, 215, 80);
        var low = new Color(255, 120, 92);
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var (board, own) = NumberedBoard(2, playersLeft: 2);
        var control = new BattleworldScoreboardControl(SmallViewport) { Clock = () => now };
        control.Show(board, own);
        var clock = Label(control, "Clock");

        clock.ForegroundColor.Should().Be(gold);

        now = now.AddSeconds(114);
        control.Update(new GameTime());
        clock.Text.Should().Be("0:11");
        clock.ForegroundColor.Should().Be(gold, "eleven seconds left is not yet low time");

        now = now.AddSeconds(1);
        control.Update(new GameTime());
        clock.Text.Should().Be("0:10");
        clock.ForegroundColor.Should().Be(low, "the poll's low-time colour in the last ten seconds");
        Label(control, "CompactHeadline").ForegroundColor.Should().Be(gold, "only the clock turns, not its headline");

        now = now.AddSeconds(10);
        control.Update(new GameTime());
        clock.Text.Should().Be("0:00");
        clock.ForegroundColor.Should().Be(low);

        control.ToggleExpanded();
        clock.ForegroundColor.Should().Be(low, "the expanded header's clock turns too");
        Label(control, "Header").ForegroundColor.Should().Be(new Color(201, 198, 182), "the rest of the header stays silver");
    }
}

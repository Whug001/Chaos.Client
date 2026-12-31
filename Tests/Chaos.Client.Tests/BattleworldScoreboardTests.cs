using Chaos.Client.Controls.World;
using Chaos.Client.Definitions;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Tests;

public sealed class BattleworldScoreboardTests
{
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
        BattleworldScoreboardControl.HeaderText(board, 125).Should().Be("Zone shrinking - 2:05 - 9 left");
        BattleworldScoreboardControl.HeaderText(board, null).Should().Be("Zone shrinking - 9 left");

        board.Headline = string.Empty;
        BattleworldScoreboardControl.HeaderText(board, 45).Should().Be("0:45 - 9 left");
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
    public void Compact_ShowsTopFewPlusOwnRow_ExpandedShowsAll()
    {
        var rows = new[]
        {
            Row("A"), Row("B"), Row("C"), Row("D"), Row("E"), Row("F"), Row("Me"), Row("H")
        };

        BattleworldScoreboardControl.VisibleRowIndices(rows, "Me", expanded: false).Should().Equal(0, 1, 2, 3, 4, 6);
        BattleworldScoreboardControl.VisibleRowIndices(rows, "B", expanded: false).Should().Equal(0, 1, 2, 3, 4);
        BattleworldScoreboardControl.VisibleRowIndices(rows, "Spectator", expanded: false).Should().Equal(0, 1, 2, 3, 4);
        BattleworldScoreboardControl.VisibleRowIndices(rows, string.Empty, expanded: false).Should().Equal(0, 1, 2, 3, 4);
        BattleworldScoreboardControl.VisibleRowIndices(rows, "Me", expanded: true).Should().Equal(0, 1, 2, 3, 4, 5, 6, 7);
        BattleworldScoreboardControl.VisibleRowIndices(rows[..3], "Me", expanded: false).Should().Equal(0, 1, 2);
        BattleworldScoreboardControl.OwnIndex(rows, "Me").Should().Be(6);
        BattleworldScoreboardControl.OwnIndex(rows, "Nobody").Should().Be(-1);
    }

    [Test]
    public void Sample_ContainsEveryStateAndOwnRowBelowTheCompactCut()
    {
        var sample = BattleworldScoreboardControl.Sample("Rowan");
        var rows = sample.Rows.Items;

        rows.Select(r => r.State).Should().Contain(new[]
        {
            BattleworldScoreState.Place, BattleworldScoreState.Alive, BattleworldScoreState.Out
        });
        BattleworldScoreboardControl.VisibleRowIndices(rows, "Rowan", expanded: false)
            .Should().Contain(BattleworldScoreboardControl.OwnIndex(rows, "Rowan"));
        BattleworldScoreboardControl.VisibleRowIndices(rows, "Rowan", expanded: false)
            .Should().NotContain(BattleworldScoreboardControl.OwnIndex(rows, "Gwen"));
    }

    [Test]
    public void Position_IsTopCentreOfEitherHudViewport()
    {
        //small and large HUD viewports share the top edge; the overlay anchors to whichever is active
        BattleworldScoreboardControl.PositionFor(new Rectangle(0, 0, 640, 310)).Should().Be(new Point(190, 4));
        BattleworldScoreboardControl.PositionFor(new Rectangle(0, 0, 640, 402)).Should().Be(new Point(190, 4));
        BattleworldScoreboardControl.PositionFor(new Rectangle(20, 8, 640, 310)).Should().Be(new Point(210, 12));
    }

    [Test]
    public void Show_CompactThenExpanded_ClickToggles_AndHiddenForgets()
    {
        var control = new BattleworldScoreboardControl(new Rectangle(0, 0, 640, 310));
        var board = Board(Row("A"), Row("B"), Row("C"), Row("D"), Row("E"), Row("F"), Row("Me"), Row("H"));

        control.Visible.Should().BeFalse();
        control.Show(board, "Me");
        control.Visible.Should().BeTrue();
        control.HasCurrent.Should().BeTrue();
        control.IsExpanded.Should().BeFalse();
        control.ShownRowCount.Should().Be(6);

        control.OnClick(new ClickEvent { Button = MouseButton.Left });
        control.IsExpanded.Should().BeTrue();
        control.ShownRowCount.Should().Be(8);

        control.OnClick(new ClickEvent { Button = MouseButton.Right });
        control.IsExpanded.Should().BeTrue("a right click inside the frame is absorbed without toggling");

        board.Hidden = true;
        control.Show(board, "Me");
        control.Visible.Should().BeFalse();
        control.HasCurrent.Should().BeFalse();
        control.ShownRowCount.Should().Be(0);
        control.IsExpanded.Should().BeFalse();
    }

    [Test]
    public void Clear_ForgetsTheShownBoard()
    {
        var control = new BattleworldScoreboardControl(new Rectangle(0, 0, 640, 310));
        control.Show(Board(Row("A")), "A");
        control.Clear();

        control.Visible.Should().BeFalse();
        control.HasCurrent.Should().BeFalse();
        control.ShownRowCount.Should().Be(0);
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

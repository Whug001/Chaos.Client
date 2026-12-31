using Chaos.Client.Controls.Components;
using Chaos.Client.Controls.World;
using Chaos.Client.Definitions;
using Chaos.Client.Rendering;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Tests;

/// <summary>The lobby's public games panel: where it shows, what it says and what its button does.</summary>
public sealed class BattleworldQueuesTests
{
    private const ushort Lobby = 31001;
    private DateTime Now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);

    private static BattleworldQueue Game(uint queued = 0, uint playing = 0, uint? seconds = null, string key = "battle-royale")
        => new() { Key = key, Name = "Battle Royale", MinimumPlayers = 2, MaximumPlayers = 40, QueuedPlayers = queued, PlayingPlayers = playing, SecondsToStart = seconds };

    private static BattleworldQueues Queues(BattleworldActivityType activity, string key, params BattleworldQueue[] games)
        => new() { MapId = Lobby, Activity = activity, GameKey = key, Games = new() { Items = games } };

    private BattleworldQueuesControl Panel(BattleworldQueues queues)
    {
        var panel = new BattleworldQueuesControl(new Rectangle(0, 0, 640, 310)) { Clock = () => Now };
        panel.SetMap(Lobby);
        panel.Show(queues);

        return panel;
    }

    private static void Click(BattleworldQueuesControl panel, Point local)
        => panel.OnClick(new ClickEvent { Button = MouseButton.Left, ScreenX = panel.ScreenX + local.X, ScreenY = panel.ScreenY + local.Y });

    [Test]
    public void It_shows_only_on_the_lobby_map_even_when_the_update_came_first()
    {
        var panel = new BattleworldQueuesControl(new Rectangle(0, 0, 640, 310));
        panel.Show(Queues(BattleworldActivityType.None, "", Game()));
        panel.Visible.Should().BeFalse();
        panel.SetMap(Lobby);
        panel.Visible.Should().BeTrue();
        panel.SetMap(null);
        panel.Visible.Should().BeFalse();
        panel.SetMap(31002);
        panel.Visible.Should().BeFalse();
        panel.SetMap(Lobby);
        panel.Clear();
        panel.Visible.Should().BeFalse();
        panel.Show(Queues(BattleworldActivityType.None, ""));
        panel.Visible.Should().BeFalse("there is no game to join");
    }

    [Test]
    public void The_status_says_what_the_queue_waits_for()
    {
        var panel = Panel(Queues(BattleworldActivityType.None, "", Game()));
        panel.StatusText(Game()).Should().Be("Be the first to join");
        panel.StatusText(Game(playing: 12)).Should().Be("12 playing now");
        panel.StatusText(Game(1)).Should().Be("Needs 1 more");
        panel.StatusText(Game(3, seconds: 60)).Should().Be("Starts in 1:00");
        BattleworldQueuesControl.QueuedText(Game(3)).Should().Be("3 of 40 in queue");
        Now = Now.AddSeconds(15.5);
        panel.StatusText(Game(3, seconds: 60)).Should().Be("Starts in 0:45");
        Now = Now.AddSeconds(90);
        panel.StatusText(Game(3, seconds: 60)).Should().Be("Starting...");
        Panel(Queues(BattleworldActivityType.Match, "battle-royale", Game())).StatusText(Game()).Should().Be("Match starting...");
    }

    [Test]
    public void The_button_joins_then_leaves_and_waits_for_the_answer()
    {
        var joined = new List<string>();
        var left = 0;
        var panel = Panel(Queues(BattleworldActivityType.None, "", Game(), Game(key: "second")));
        panel.JoinRequested += joined.Add;
        panel.LeaveRequested += () => left++;

        Click(panel, new Point(20, 40));
        joined.Should().BeEmpty("only the button acts");
        Click(panel, BattleworldQueuesControl.ButtonRect(1).Center);
        Click(panel, BattleworldQueuesControl.ButtonRect(1).Center);
        joined.Should().Equal("second");
        Now = Now.AddSeconds(3);
        Click(panel, BattleworldQueuesControl.ButtonRect(0).Center);
        joined.Should().Equal("second", "battle-royale");

        panel.Show(Queues(BattleworldActivityType.Queued, "battle-royale", Game(1), Game(key: "second")));
        panel.ButtonText(Game()).Should().Be("Leave");
        panel.ButtonText(Game(key: "second")).Should().BeNull("one queue at a time");
        Click(panel, BattleworldQueuesControl.ButtonRect(1).Center);
        left.Should().Be(0);
        Click(panel, BattleworldQueuesControl.ButtonRect(0).Center);
        left.Should().Be(1);

        panel.Show(Queues(BattleworldActivityType.Room, "battle-royale", Game()));
        Click(panel, BattleworldQueuesControl.ButtonRect(0).Center);
        joined.Should().HaveCount(2, "someone in a room is not offered the queue");
        left.Should().Be(1);
    }

    [Test]
    public void Text_stays_clear_of_the_button_and_the_panel_of_the_player()
    {
        var panel = Panel(Queues(BattleworldActivityType.None, "", Game(), Game(), Game(), Game()));
        panel.RowCount.Should().Be(BattleworldQueuesControl.MAX_ROWS);
        BattleworldQueuesControl.ButtonRect(panel.RowCount - 1).Bottom.Should().BeLessThan(panel.Height);
        new Rectangle(panel.X, panel.Y, panel.Width, panel.Height).Intersects(new Rectangle(296, 131, 48, 48)).Should().BeFalse();

        foreach (var text in new[] { "40 of 40 in queue", "Waiting for players", "Be the first to join", "Match starting..." })
            (12 + TextRenderer.MeasureWidth(text)).Should().BeLessThan(BattleworldQueuesControl.ButtonRect(0).X, text);
    }
}

#region
using Chaos.Client.Controls.World.Popups.Tcg.Match;
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
#endregion

namespace Chaos.Client.Tests;

public sealed class TcgMatchAnimationLockTests
{
    [Test]
    public void Animation_busy_while_an_event_is_playing()
    {
        var queue = new TcgMatchEventQueue();
        queue.Enqueue(Board());
        queue.Enqueue(Board(TcgEventType.CardCast));

        TcgMatchWindow.AnimationBusy(queue, false).Should().BeTrue();

        queue.Advance(TcgMatchEventQueue.DurationMs(TcgEventType.CardCast));

        TcgMatchWindow.AnimationBusy(queue, false).Should().BeFalse();
    }

    [Test]
    public void Animation_busy_while_only_the_turn_banner_is_showing()
    {
        TcgMatchWindow.AnimationBusy(new TcgMatchEventQueue(), true).Should().BeTrue();
    }

    [Test]
    public void Animation_not_busy_when_queue_and_banner_are_empty()
    {
        TcgMatchWindow.AnimationBusy(new TcgMatchEventQueue(), false).Should().BeFalse();
    }

    private static TcgDisplayArgs Board(params TcgEventType[] types)
        => new() { Type = TcgDisplayType.Update, Events = types.Select(t => new TcgEventView(t, TcgSeat.A, 1, 2, 3, "")).ToList() };
}

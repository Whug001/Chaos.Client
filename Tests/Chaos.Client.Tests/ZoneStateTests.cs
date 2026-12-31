using Chaos.Client.Rendering;
using Chaos.DarkAges.Definitions;
using FluentAssertions;

namespace Chaos.Client.Tests;

[NotInParallel]
public class ZoneStateTests
{
    [Test]
    public void ReducedEffectsSettingIsClientLocalAndWritable()
    {
        var setting = Chaos.Client.ViewModel.SettingDefinitions.ByKey(Chaos.Client.ViewModel.SettingKey.ReduceZoneEffects);
        var old = Chaos.Client.Systems.ClientSettings.ReduceZoneEffects;
        try
        {
            setting.Set!(true);
            setting.Get!().Should().BeTrue();
            setting.Category.Should().Be(Chaos.Client.ViewModel.SettingCategory.ClientLocal);
        }
        finally { setting.Set!(old); }
    }

    [Test]
    public void TruthSnapsWhileCurtainSweepsAndCountdownDoesNotChangeRadius()
    {
        var state = new ZoneState();
        state.SetMap(64, 64);
        state.Set(32, 32, 20, 10, 6000);
        var old = state.Current;
        state.Update(2);
        state.MillisecondsUntilShrink.Should().Be(4000);
        state.PreviewBlinkHz.Should().BeGreaterThan(ZoneRenderer.PREVIEW_BLINK_HZ);
        state.Set(32, 32, 10, null, 0);
        state.IsUnsafe(47, 32).Should().BeTrue();
        state.Current!.Radius.Should().Be(10);
        state.CurtainFrom.Should().BeSameAs(old);
        state.TransitionProgress.Should().Be(0);
        state.Update(0.4f);
        state.TransitionProgress.Should().BeApproximately(0.5f, 0.001f);
        state.Update(1);
        state.TransitionProgress.Should().Be(1);
        state.Set(32, 32, 10, 5, 1);
        var current = state.Current;
        state.Update(10);
        state.Current.Should().BeSameAs(current);
        state.Preview!.Radius.Should().Be(5);
    }

    [Test]
    public void ACreepingWallGlidesTileByTileAndNeverPullsBack()
    {
        var state = new ZoneState();
        state.SetMap(64, 64);
        state.Set(32, 32, 20, 10, 6000);
        state.Set(32, 32, 20, 10, 0, 2000);
        state.IsCreeping.Should().BeTrue();
        state.Current!.Radius.Should().Be(20, "the damage border moves only when the server says so");
        Wall(state).Should().BeApproximately(20.5f, 0.01f, "the wall starts at the outer side of the border tile");
        state.Update(1);
        Wall(state).Should().BeApproximately(20, 0.01f);

        //a map refresh announces the same tile again
        state.Set(32, 32, 20, 10, 0, 1000);
        Wall(state).Should().BeApproximately(20, 0.01f);
        state.Update(5);
        Wall(state).Should().BeApproximately(19.5f, 0.01f, "a late packet leaves the wall waiting at the next tile");

        state.Set(32, 32, 19, 10, 0, 2000);
        Wall(state).Should().BeApproximately(19.5f, 0.01f, "the next tile starts where the last one ended");
        state.Update(2);
        state.Set(32, 32, 18, null, 10000);
        state.IsCreeping.Should().BeFalse();
        state.Sweep.Should().BeNull("the wall has arrived: sweeping in again would throw it outward");
        state.CurtainFrom.Should().BeNull();

        //a border that jumps still sweeps in its own time
        state.Set(32, 32, 10);
        state.Sweep.Should().NotBeNull();
        state.Update(ZoneState.CURTAIN_SWEEP_SECONDS / 2);
        state.TransitionProgress.Should().BeApproximately(0.5f, 0.001f);

        state.Set(32, 32, 9, 5, 0, 1000);
        state.Clear();
        state.IsCreeping.Should().BeFalse();
        state.Sweep.Should().BeNull();

        //distance of the wall east of the centre, in tiles
        static float Wall(ZoneState state)
        {
            var segment = state.Sweep!.Segments[0];
            var world = Microsoft.Xna.Framework.Vector2.Lerp(segment.OldStart, segment.NewStart, state.TransitionProgress);
            return ZoneSweep.WorldToGrid(world, 64).X - 32.5f;
        }
    }

    [Test]
    public void UrgentPreviewBlinkNeedsAKnownCountdown()
    {
        var state = new ZoneState();
        state.SetMap(64, 64);
        state.Set(32, 32, 20, 10, 0);
        state.PreviewBlinkHz.Should().Be(ZoneRenderer.PREVIEW_BLINK_HZ, "0 means the shrink time is not known yet");
        state.Set(32, 32, 20, 10, 1);
        state.PreviewBlinkHz.Should().Be(ZoneRenderer.PREVIEW_URGENT_BLINK_HZ);
        state.Set(32, 32, 20, 10, ZoneRenderer.PREVIEW_URGENT_MILLISECONDS);
        state.PreviewBlinkHz.Should().Be(ZoneRenderer.PREVIEW_URGENT_BLINK_HZ);
        state.Set(32, 32, 20, 10, ZoneRenderer.PREVIEW_URGENT_MILLISECONDS + 1);
        state.PreviewBlinkHz.Should().Be(ZoneRenderer.PREVIEW_BLINK_HZ);
        state.Set(32, 32, 20, 10, 4000);
        state.Update(10);
        state.MillisecondsUntilShrink.Should().Be(0);
        state.PreviewBlinkHz.Should().Be(ZoneRenderer.PREVIEW_BLINK_HZ, "a countdown that ran out is unknown again, not urgent forever");
    }

    [Test]
    public void CachesRadiiButInvalidatesOnCentreAndMapChange()
    {
        var state = new ZoneState();
        state.SetMap(64, 64);
        state.Set(32, 32, 20, 10, 5000);
        var preview = state.Preview;
        state.Set(32, 32, 10, null, 0);
        state.Current.Should().BeSameAs(preview);
        state.Set(31, 32, 10, null, 0);
        state.Current.Should().NotBeSameAs(preview);
        state.SetMap(16, 16);
        state.Current.Should().BeNull();
        state.Preview.Should().BeNull();
        state.IsUnsafe(0, 0).Should().BeFalse();
        state.Set(8, 8, 0, null, 0);
        state.IsUnsafe(8, 8).Should().BeFalse();
        state.IsUnsafe(8, 9).Should().BeTrue();
        state.Clear();
        state.Current.Should().BeNull();
        state.CurtainFrom.Should().BeNull();
        state.TransitionProgress.Should().Be(1);
    }

    [Test]
    public void AmbientFiltersAndReducedEffectsPreserveTruth()
    {
        using var effects = new AmbientEffects();
        effects.Zone.State.SetMap(64, 64);
        effects.Zone.State.Set(32, 32, 10, null, 0);
        effects.Zone.ReducedEffects = true;
        effects.Apply(MapFlags.None, true);
        effects.Zone.State.Current.Should().NotBeNull();
        effects.Zone.DrawCurtain.Should().BeFalse();
        effects.Zone.IsActive.Should().BeTrue();
        effects.Zone.HasAllocatedTextures.Should().BeFalse();
    }

    [Test]
    public void SteadyUpdatesAllocateNothing()
    {
        var state = new ZoneState();
        state.SetMap(64, 64);
        state.Set(32, 32, 32, 24, 10000);
        state.Update(0.01f);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) state.Update(0.001f);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        allocated.Should().Be(0);
    }

    [Test]
    public void InvalidAnnouncementsLeaveTheExistingTruthUntouched()
    {
        var state = new ZoneState();
        Action noMap = () => state.Set(0, 0, 1);
        noMap.Should().Throw<InvalidOperationException>();
        state.SetMap(64, 64);
        state.Set(32, 32, 20, 10, 6000);
        var truth = state.Current;
        var preview = state.Preview;
        foreach (var invalid in new Action[] { () => state.Set(0, 0, -1), () => state.Set(0, 0, 5, 5), () => state.Set(0, 0, 5, -1), () => state.Set(0, 0, 5, null, double.NaN), () => state.Set(0, 0, 5, null, 0, -1), () => state.Set(0, 0, 5, null, 0, double.NaN) })
        {
            invalid.Should().Throw<ArgumentOutOfRangeException>();
            state.Current.Should().BeSameAs(truth);
            state.Preview.Should().BeSameAs(preview);
        }
    }

    [Test]
    public void ScreenInputAndDisconnectOrLoginArrivalClearTheZone()
    {
        using var effects = new AmbientEffects();
        var screen = new Chaos.Client.Screens.WorldScreen();
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(Chaos.Client.Screens.WorldScreen).GetField("AmbientEffects", flags)!.SetValue(screen, effects);
        // Redirect suppresses the reconnect UI, allowing the real disconnect path to run without a GPU/HUD.
        typeof(Chaos.Client.Screens.WorldScreen).GetField("RedirectInProgress", flags)!.SetValue(screen, true);
        var handler = typeof(Chaos.Client.Screens.WorldScreen).GetMethod("HandleStateChanged", flags)!;
        effects.Zone.State.SetMap(64, 64);
        foreach (var destination in new[] { Chaos.Client.Networking.Definitions.ConnectionState.Disconnected, Chaos.Client.Networking.Definitions.ConnectionState.Login })
        {
            screen.SetZone(32, 32, 20, 10, 6000);
            effects.Zone.IsActive.Should().BeTrue();
            handler.Invoke(screen, new object[] { Chaos.Client.Networking.Definitions.ConnectionState.World, destination });
            effects.Zone.IsActive.Should().BeFalse();
            effects.Zone.State.Preview.Should().BeNull();
        }
        screen.SetZone(32, 32, 0);
        screen.ClearZone();
        effects.Zone.IsActive.Should().BeFalse();
    }

    [Test]
    public void The_gliding_wall_crosses_a_room_but_not_the_nothing_around_it()
    {
        //a room far from the middle of the zone, as the houses of Battle Royale are
        static bool Room(int x, int y) => x is >= 40 and < 50 && y is >= 40 and < 50;
        var state = new ZoneState();
        state.SetMap(100, 100);
        state.Set(20, 45, 26, millisecondsUntilNextTile: 1000);
        state.SetGround(Room);
        state.Update(0.5f);
        var placed = 0;

        foreach (var segment in state.Sweep!.Segments)
        {
            if (!state.TryPlace(segment, out var a, out var b))
                continue;

            placed++;
            var middle = ZoneSweep.WorldToGrid((a + b) / 2, 100);
            Room((int)middle.X, (int)middle.Y).Should().BeTrue($"{middle} has no floor");
        }

        placed.Should().BeGreaterThanOrEqualTo(10, "the wall crosses the whole room");

        //before the zone is near the room, no piece of it may show there
        state.Set(20, 45, 40, millisecondsUntilNextTile: 1000);
        foreach (var segment in state.Sweep!.Segments)
            state.TryPlace(segment, out _, out _).Should().BeFalse();
    }

    [Test]
    public void Nothing_is_drawn_where_the_map_has_no_floor()
    {
        var state = new ZoneState();
        state.SetMap(20, 20);
        state.Set(5, 5, 3, millisecondsUntilNextTile: 1000);
        state.SetGround((x, _) => x < 7);

        state.Current!.UnsafeTiles.ToArray().Should().OnlyContain(tile => tile.X < 7).And.NotBeEmpty();
        state.Current.Edges.ToArray().Should().OnlyContain(edge => edge.SafeTile.X < 7 && edge.UnsafeTile.X < 7).And.NotBeEmpty();
        state.IsCreeping.Should().BeTrue("the floor is known only after the zone, and the wall keeps moving");
        state.Sweep.Should().NotBeNull();
        state.IsGround(7, 5).Should().BeFalse();

        state.SetMap(20, 20);
        state.IsGround(7, 5).Should().BeTrue("the next map has its own floor");
    }
}

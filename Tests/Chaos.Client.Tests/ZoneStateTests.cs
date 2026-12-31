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
        foreach (var invalid in new Action[] { () => state.Set(0, 0, -1), () => state.Set(0, 0, 5, 5), () => state.Set(0, 0, 5, -1), () => state.Set(0, 0, 5, null, double.NaN) })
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
}

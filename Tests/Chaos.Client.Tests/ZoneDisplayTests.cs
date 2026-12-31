#region
using System.Buffers;
using System.Reflection;
using System.Text;
using Chaos.Client.Networking;
using Chaos.Client.Networking.Definitions;
using Chaos.Client.Rendering;
using Chaos.IO.Memory;
using Chaos.Networking.Abstractions.Definitions;
using Chaos.Networking.Converters.Server;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
#endregion

namespace Chaos.Client.Tests;

[NotInParallel]
public class ZoneDisplayTests
{
    static ZoneDisplayTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

    private static (Chaos.Client.Screens.WorldScreen Screen, AmbientEffects Effects) ScreenOnMap(short mapId, bool withMap = true)
    {
        var effects = new AmbientEffects();
        var screen = new Chaos.Client.Screens.WorldScreen();
        typeof(Chaos.Client.Screens.WorldScreen).GetField("AmbientEffects", Flags)!.SetValue(screen, effects);
        typeof(Chaos.Client.Screens.WorldScreen).GetField("CurrentMapId", Flags)!.SetValue(screen, mapId);
        if (withMap)
            effects.Zone.State.SetMap(64, 64);
        return (screen, effects);
    }

    private static void ZoneDisplay(Chaos.Client.Screens.WorldScreen screen, ZoneDisplayArgs args)
    {
        var handler = typeof(Chaos.Client.Screens.WorldScreen).GetMethod("HandleZoneDisplay", Flags);
        handler.Should().NotBeNull("the world screen handles the zone packet");
        handler!.Invoke(screen, [args]);
    }

    private static ZoneDisplayArgs Active(ushort mapId = 7, int radius = 20, int? next = 10, uint ms = 60000)
        => new()
        {
            MapId = mapId,
            Active = true,
            CentreX = 32,
            CentreY = 32,
            Radius = (ushort)radius,
            HasNextRadius = next is not null,
            NextRadius = (ushort)(next ?? 0),
            MsUntilShrink = ms,
            MsUntilNextTile = 1500
        };

    [Test]
    public void PacketReachesZoneDisplaySubscribers()
    {
        using var manager = new ConnectionManager();
        var received = new List<ZoneDisplayArgs>();
        manager.OnZoneDisplay += received.Add;

        var args = Active();
        var writer = new SpanWriter(Encoding.GetEncoding(949), usePooling: false);
        new ZoneDisplayConverter().Serialize(ref writer, args);
        var payload = writer.ToSpan().ToArray();
        var rented = ArrayPool<byte>.Shared.Rent(payload.Length);
        payload.CopyTo(rented);
        var packet = new ServerPacket((byte)ServerOpCode.ZoneDisplay, 0, rented, payload.Length);

        manager.ProcessPackets([packet]);

        received.Should().ContainSingle().Which.Should().BeEquivalentTo(args);
    }

    [Test]
    public void ActiveZoneForTheCurrentMapIsShownAndInactiveClearsIt()
    {
        var (screen, effects) = ScreenOnMap(7);
        using var _ = effects;

        ZoneDisplay(screen, Active());
        effects.Zone.IsActive.Should().BeTrue();
        effects.Zone.State.Current!.Radius.Should().Be(20);
        effects.Zone.State.Preview!.Radius.Should().Be(10);
        effects.Zone.State.MillisecondsUntilShrink.Should().Be(60000);

        ZoneDisplay(screen, new ZoneDisplayArgs { MapId = 7 });
        effects.Zone.IsActive.Should().BeFalse();
        effects.Zone.State.Preview.Should().BeNull();
    }

    [Test]
    public void ZoneForAnotherMapIsIgnoredEntirely()
    {
        var (screen, effects) = ScreenOnMap(7);
        using var _ = effects;

        ZoneDisplay(screen, Active(mapId: 9));
        effects.Zone.IsActive.Should().BeFalse("a zone for another map never shows here");

        ZoneDisplay(screen, Active());
        var shown = effects.Zone.State.Current;
        ZoneDisplay(screen, new ZoneDisplayArgs { MapId = 9 });
        effects.Zone.State.Current.Should().BeSameAs(shown, "an inactive packet for another map does not clear this map's zone");
        ZoneDisplay(screen, Active(mapId: 9, radius: 3));
        effects.Zone.State.Current.Should().BeSameAs(shown);
    }

    [Test]
    public void BadZoneValuesNeverThrowOutOfTheHandler()
    {
        var (screen, effects) = ScreenOnMap(7);
        using var _ = effects;

        ZoneDisplay(screen, Active());
        var shown = effects.Zone.State.Current;

        //the preview is not smaller than the radius: ZoneState.Set throws on this
        var act = () => ZoneDisplay(screen, Active(radius: 20, next: 20));
        act.Should().NotThrow();
        effects.Zone.State.Current.Should().BeSameAs(shown, "a bad packet leaves the shown zone untouched");

        var bigger = () => ZoneDisplay(screen, Active(radius: 20, next: 25));
        bigger.Should().NotThrow();
        effects.Zone.State.Current.Should().BeSameAs(shown);
    }

    [Test]
    public void ZoneArrivingBeforeTheMapIsReadyIsKeptAndAppliedWhenItIs()
    {
        var (screen, effects) = ScreenOnMap(7, withMap: false);
        using var _ = effects;

        var act = () => ZoneDisplay(screen, Active());
        act.Should().NotThrow("no map dimensions yet must not throw out of the handler");
        effects.Zone.IsActive.Should().BeFalse();

        effects.Zone.State.SetMap(64, 64);
        var apply = typeof(Chaos.Client.Screens.WorldScreen).GetMethod("ApplyPendingZone", Flags);
        apply.Should().NotBeNull("the kept zone is applied once the map is ready");
        apply!.Invoke(screen, null);

        effects.Zone.IsActive.Should().BeTrue();
        effects.Zone.State.Current!.Radius.Should().Be(20);
    }

    [Test]
    public void RedirectAndDisconnectForgetTheZoneAndAnyKeptZone()
    {
        var (screen, effects) = ScreenOnMap(7);
        using var _ = effects;
        typeof(Chaos.Client.Screens.WorldScreen).GetField("RedirectInProgress", Flags)!.SetValue(screen, true);

        screen.SetZone(32, 32, 20, 10, 6000);
        effects.Zone.IsActive.Should().BeTrue();
        typeof(Chaos.Client.Screens.WorldScreen).GetMethod("HandleRedirectReceived", Flags)!
            .Invoke(screen, [default(RedirectInfo)]);
        effects.Zone.IsActive.Should().BeFalse("a redirect between worlds drops the old world's zone");

        //a zone kept while the map loads is forgotten on disconnect, not applied afterwards
        var (second, secondEffects) = ScreenOnMap(7, withMap: false);
        using var __ = secondEffects;
        //suppresses the reconnect popup, which needs a built screen (same as ZoneStateTests)
        typeof(Chaos.Client.Screens.WorldScreen).GetField("RedirectInProgress", Flags)!.SetValue(second, true);
        ZoneDisplay(second, Active());
        typeof(Chaos.Client.Screens.WorldScreen).GetMethod("HandleStateChanged", Flags)!
            .Invoke(second, [ConnectionState.World, ConnectionState.Disconnected]);
        secondEffects.Zone.State.SetMap(64, 64);
        typeof(Chaos.Client.Screens.WorldScreen).GetMethod("ApplyPendingZone", Flags)!.Invoke(second, null);
        secondEffects.Zone.IsActive.Should().BeFalse();
    }
}

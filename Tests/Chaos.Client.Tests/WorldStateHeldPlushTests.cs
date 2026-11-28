using Chaos.Client.Collections;
using Chaos.DarkAges.Definitions;
using Chaos.Client.Networking;
using Chaos.Networking.Abstractions.Definitions;
using Chaos.Packets;
using Chaos.Networking.Entities.Server;
using FluentAssertions;

namespace Chaos.Client.Tests;

/// <summary>
///     <see cref="WorldState.ApplyHeldPlushLook" /> and <see cref="WorldState.HeldPlushLooks" /> keep a held Plush's
///     look across later <see cref="WorldState.AddOrUpdateAisling" /> updates, in either arrival order.
///     <see cref="WorldState" /> is static, so tests reset it before and after to avoid cross-test pollution.
/// </summary>
[NotInParallel]
public class WorldStateHeldPlushTests
{
    static WorldStateHeldPlushTests() => System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

    [Before(Test)]
    public void Setup() => WorldState.Clear();

    [After(Test)]
    public void Teardown() => WorldState.Clear();

    private static DisplayAislingArgs Args(uint id, string name = "Test")
        => new()
        {
            Id = id,
            Name = name,
            BodySprite = BodySprite.Male,
            WeaponSprite = 167
        };

    private static readonly PlushLook Look = new()
    {
        BodySprite = BodySprite.Female,
        HeadSprite = 12,
        HeadColor = DisplayColor.Lilac,
        ArmorSprite = 40,
        OvercoatSprite = 7,
        AccessorySprite1 = 3
    };

    [Test]
    public void A_look_that_arrives_before_the_display_applies()
    {
        WorldState.ApplyHeldPlushLook(5, Look);

        WorldState.AddOrUpdateAisling(Args(5));

        var plush = WorldState.GetEntity(5)!.Appearance!.Value.HeldPlush;
        plush.Should().NotBeNull();
        plush!.Look.HeadSprite.Should().Be(12);
        plush.Look.ArmorSprite.Should().Be(40);
        plush.Look.Gender.Should().Be(Gender.Female);
    }

    [Test]
    public void A_look_that_arrives_after_the_display_patches_the_entity()
    {
        WorldState.AddOrUpdateAisling(Args(5));

        WorldState.ApplyHeldPlushLook(5, Look);

        WorldState.GetEntity(5)!.Appearance!.Value.HeldPlush!.Look.HeadSprite.Should().Be(12);
    }

    [Test]
    public void A_later_display_update_keeps_the_look()
    {
        WorldState.ApplyHeldPlushLook(5, Look);
        WorldState.AddOrUpdateAisling(Args(5));

        WorldState.AddOrUpdateAisling(Args(5, "Renamed"));

        WorldState.GetEntity(5)!.Appearance!.Value.HeldPlush!.Look.HeadSprite.Should().Be(12);
    }

    [Test]
    public void A_null_look_clears_it()
    {
        WorldState.ApplyHeldPlushLook(5, Look);
        WorldState.AddOrUpdateAisling(Args(5));

        WorldState.ApplyHeldPlushLook(5, null);

        WorldState.GetEntity(5)!.Appearance!.Value.HeldPlush.Should().BeNull();
        WorldState.HeldPlushLooks.Should().NotContainKey(5u);
    }

    [Test]
    public void RemoveEntity_forgets_the_look()
    {
        WorldState.ApplyHeldPlushLook(5, Look);
        WorldState.AddOrUpdateAisling(Args(5));

        WorldState.RemoveEntity(5);
        WorldState.AddOrUpdateAisling(Args(5));

        WorldState.GetEntity(5)!.Appearance!.Value.HeldPlush.Should().BeNull();
    }

    [Test]
    public void Clear_forgets_the_look()
    {
        WorldState.ApplyHeldPlushLook(5, Look);

        WorldState.Clear();
        WorldState.AddOrUpdateAisling(Args(5));

        WorldState.GetEntity(5)!.Appearance!.Value.HeldPlush.Should().BeNull();
    }

    [Test]
    public void The_converted_look_holds_no_weapon_and_no_plush()
    {
        WorldState.ApplyHeldPlushLook(5, Look);

        var look = WorldState.HeldPlushLooks[5].Look;

        look.WeaponSprite.Should().Be(0);
        look.HeldPlush.Should().BeNull();
    }

    [Test]
    public async Task HeldPlushLook_packets_land_before_any_world_screen_exists()
    {
        //the packet can arrive in the frame the world screen is created, so SubscribeTo wires it at startup
        using var manager = new ConnectionManager();
        WorldState.SubscribeTo(manager);
        WorldState.ApplyHeldPlushLook(7, Look);

        //big-endian id 7, then a false has-look flag: clears the held plush
        var rented = System.Buffers.ArrayPool<byte>.Shared.Rent(5);
        byte[] body = [0, 0, 0, 7, 0];
        body.CopyTo(rented, 0);

        manager.ProcessPackets([new ServerPacket((byte)ServerOpCode.HeldPlushLook, 0, rented, 5)]);

        WorldState.HeldPlushLooks.Should().NotContainKey(7u);

        await Task.CompletedTask;
    }
}

#region
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using Chaos.Cryptography;
using Chaos.Extensions.Networking;
using Chaos.Packets;
using Chaos.Packets.Abstractions;
using Chaos.Client.Systems;
using Chaos.Client.Collections;
using Chaos.Client.Data.Repositories;
using Chaos.Client.Data.Models;
using Chaos.Client.Networking;
using Chaos.Client.Networking.Definitions;
using Chaos.IO.Memory;
using Chaos.Networking.Abstractions.Definitions;
using Chaos.Networking.Converters.Client;
using Chaos.Networking.Entities.Client;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
using Chaos.Client.Screens;
#endregion

namespace Chaos.Client.Tests;

[NotInParallel]
public sealed class WorldTransferTests
{
    static WorldTransferTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    [Test]
    [Arguments(ConnectionState.Disconnected, ConnectionState.Login)]
    [Arguments(ConnectionState.Connecting, ConnectionState.Login)]
    [Arguments(ConnectionState.Lobby, ConnectionState.Login)]
    [Arguments(ConnectionState.Login, ConnectionState.World)]
    [Arguments(ConnectionState.World, ConnectionState.World)]
    public void Only_the_exact_login_name_returns_a_world_to_login(ConnectionState source, ConnectionState other)
    {
        ConnectionManager.RedirectTarget(source, "Login").Should().Be(
            source == ConnectionState.Login ? ConnectionState.World : ConnectionState.Login);

        foreach (var name in new[] { "Rowan", "login", "Login ", "" })
            ConnectionManager.RedirectTarget(source, name).Should().Be(other);
    }

    private sealed class Clock : TimeProvider
    {
        internal int Seconds;
        public override long TimestampFrequency => 1;
        public override long GetTimestamp() => Seconds;
    }

    private const string Key = "abcdefghi";
    private readonly Clock Time = new();

    [Test]
    [Arguments("Rowan", "..\\Rowan", "Rowan")]
    [Arguments("Rowan", "C:\\Rowan", "Rowan")]
    [Arguments("..\\Rowan", "Rowan", "Visitor")]
    [Arguments("../Rowan", "Rowan", "Visitor")]
    [Arguments("C:\\Rowan", "Rowan", "Visitor")]
    [Arguments("C:Rowan", "Rowan", "Visitor")]
    [Arguments("\\Rowan", "Rowan", "Visitor")]
    [Arguments("/Rowan", "Rowan", "Visitor")]
    [Arguments("\\\\host\\share\\Rowan", "Rowan", "Visitor")]
    [Arguments("Rowan/Other", "Rowan", "Visitor")]
    [Arguments("Rowan\\Other", "Rowan", "Visitor")]
    [Arguments("Rowan:settings", "Rowan", "Visitor")]
    [Arguments("Rowan?", "Rowan", "Visitor")]
    [Arguments("", "Rowan", "Visitor")]
    [Arguments(" ", "Rowan", "Visitor")]
    [Arguments(".", "Rowan", "Visitor")]
    [Arguments("..", "Rowan", "Visitor")]
    [Arguments("Rowan.", "Rowan", "Visitor")]
    [Arguments("Rowan ", "Rowan", "Visitor")]
    [Arguments("Con", "Rowan", "Visitor")]
    [Arguments("nul.txt", "Rowan", "Visitor")]
    [Arguments("LPT1", "Rowan", "Visitor")]
    [Arguments("Connor", "Rowan", "Connor")]
    [Arguments("Comet", "Rowan", "Comet")]
    public void Visit_settings_use_a_plain_login_name_or_a_safe_fallback(string loginName, string displayName, string expectedName)
    {
        using var manager = new ConnectionManager();
        typeof(ConnectionManager).GetProperty(nameof(manager.State))!.SetValue(manager, ConnectionState.Login);
        manager.Login(loginName, "password");
        using var destination = Listen();
        Redirect(manager, (IPEndPoint)destination.LocalEndpoint, ConnectionState.World);
        using var visit = new WorldTravel(manager, Time);

        visit.SettingsName(displayName).Should().Be(Path.Combine(".visits", expectedName));
    }

    private static TcpListener Listen()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        return listener;
    }

    private static byte[] Frame(ConnectionManager manager, IPacketSerializable args, Crypto? crypto = null)
    {
        var serializer = (PacketSerializer)typeof(GameClient).GetField("PacketSerializer", BindingFlags.Instance | BindingFlags.NonPublic)!
                                                            .GetValue(manager.Client)!;
        var packet = serializer.Serialize(args);

        try
        {
            crypto ??= new Crypto(1, Key, "Rowan");
            if (crypto.IsServerCompressed(packet.OpCode))
                crypto.Compress(ref packet);

            packet.IsEncrypted = crypto.IsServerEncrypted(packet.OpCode);

            if (packet.IsEncrypted)
                crypto.ServerEncrypt(ref packet.MemoryOwner!, ref packet.Length, packet.OpCode, packet.Sequence);

            packet.Buffer = packet.MemoryOwner!.Memory.Span[..packet.Length];
            var (owner, length) = packet.TransferOwnership();
            packet.MemoryOwner = null;

            using (owner)
                return owner.Memory[..length].ToArray();
        } finally
        {
            packet.Dispose();
        }
    }

    private static void Until(Func<bool> condition)
        => SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(5)).Should().BeTrue();

    private static void Pump(ConnectionManager manager, Func<bool> done)
        => Until(() =>
        {
            manager.ProcessPackets([]);

            return done();
        });

    private static void CheckHandshake(ConnectionManager manager, TcpClient peer, uint id, string name, string key, byte seed,
                                         ClientFlags expectedFlags = ClientFlags.BattleworldPanel | ClientFlags.ZoneEffect)
    {
        peer.ReceiveTimeout = 5000;
        var stream = peer.GetStream();
        Span<byte> header = stackalloc byte[3];
        stream.ReadExactly(header);
        header[0].Should().Be(0xAA);
        var length = (header[1] << 8) + header[2];
        var bytes = new byte[length + 3];
        header.CopyTo(bytes);
        stream.ReadExactly(bytes.AsSpan(3));
        bytes[3].Should().Be((byte)ClientOpCode.ClientRedirected);
        var span = bytes.AsSpan();
        using var packet = new Packet(ref span, false);
        var serializer = (PacketSerializer)typeof(GameClient).GetField("PacketSerializer", BindingFlags.Instance | BindingFlags.NonPublic)!
                                                            .GetValue(manager.Client)!;
        var args = serializer.Deserialize<ClientRedirectedArgs>(in packet);
        args.Id.Should().Be(id);
        args.Name.Should().Be(name);
        args.Key.Should().Be(key);
        args.Seed.Should().Be(seed);
        args.Flags.Should().Be(expectedFlags);
        //exact payload: opcode, seed, string8 key, string8 name, big-endian id, trailing flags byte only when nonzero
        var enc = Encoding.GetEncoding(949);
        length.Should().Be(1 + 1 + (1 + enc.GetByteCount(key)) + (1 + enc.GetByteCount(name)) + 4
                           + (expectedFlags == ClientFlags.None ? 0 : 1));
    }

    private static void Redirect(ConnectionManager manager, IPEndPoint target, ConnectionState source, string name = "Rowan",
                                 uint id = 17, string key = Key, byte seed = 1)
    {
        using var origin = Listen();
        manager.Client.Connect("127.0.0.1", ((IPEndPoint)origin.LocalEndpoint).Port);
        using var peer = origin.AcceptTcpClient();
        typeof(ConnectionManager).GetProperty(nameof(manager.State))!.SetValue(manager, source);
        typeof(ConnectionManager).GetField("PendingTargetState", BindingFlags.NonPublic | BindingFlags.Instance)!
                                 .SetValue(manager, source);
        manager.Client.Crypto = new Crypto(1, Key, "Rowan");
        var redirect = Frame(manager, new RedirectArgs { EndPoint = target, Id = id, Key = key, Seed = seed, Name = name });
        peer.GetStream().Write([..redirect, ..Frame(manager, new LocationArgs { X = 99 })]);
        peer.Client.Shutdown(SocketShutdown.Send);
        Until(() => manager.State == ConnectionState.Disconnected);
        List<ServerPacket> batch = [];
        manager.ProcessPackets(batch);
        batch.Count.Should().Be(2);
        manager.PlayerX.Should().Be(0);
    }

    [Test]
    public void Early_packets_wait_for_replacement_and_drive_real_entry()
    {
        using var manager = new ConnectionManager { ServerName = "Unora" };
        typeof(ConnectionManager).GetProperty(nameof(manager.State))!.SetValue(manager, ConnectionState.Login);
        manager.Login("Rowan", "password");
        using var home = Listen();
        Redirect(manager, (IPEndPoint)home.LocalEndpoint, ConnectionState.Login);
        using var initialHomePeer = home.AcceptTcpClient();
        CheckHandshake(manager, initialHomePeer, 17, "Rowan", Key, 1);
        manager.State.Should().Be(ConnectionState.World);
        manager.IsRedirecting.Should().BeFalse();
        manager.IsVisiting.Should().BeFalse();
        using var source = new WorldTravel(manager, Time);
        WorldState.PlayerEntityId = 5;
        WorldState.PlayerName = "Rowan";
        WorldState.AddOrUpdateAisling(new DisplayAislingArgs { Id = 5, Name = "Rowan" });
        WorldState.Inventory.SetGold(500);
        using var destination = Listen();
        List<int> received = [];
        manager.OnLocationChanged += (x, _) => received.Add(x);
        Redirect(manager, (IPEndPoint)destination.LocalEndpoint, ConnectionState.World, "ArenaRowan", 42, "visit-key", 2);
        manager.IsVisiting.Should().BeTrue();
        manager.IsRedirecting.Should().BeTrue();
        source.Step(true).Should().Be(TravelAction.Wait);
        using var peer = destination.AcceptTcpClient();
        var queued = 0;
        manager.Client.OnPacketReceived += _ => Interlocked.Increment(ref queued);
        var stream = peer.GetStream();
        var visitCrypto = new Crypto(2, "visit-key", "ArenaRowan");
        stream.Write([..Frame(manager, new LocationArgs { X = 1 }, visitCrypto), ..Frame(manager, new LocationArgs { X = 2 }, visitCrypto)]);
        Until(() => Volatile.Read(ref queued) == 2);
        Pump(manager, () => !manager.IsRedirecting);
        CheckHandshake(manager, peer, 42, "ArenaRowan", "visit-key", 2);
        received.Should().BeEmpty();
        source.Step(true).Should().Be(TravelAction.Replace);
        var next = source.Replacement();
        source.Dispose();
        using var visit = next;
        visit.Activate();
        WorldState.GetEntity(5).Should().BeNull();
        WorldState.PlayerEntityId.Should().Be(0);
        WorldState.PlayerName.Should().BeEmpty();
        WorldState.Inventory.Gold.Should().Be(0);
        WorldState.PlayerName = "Rowan";
        AvatarCapture.CurrentCardName.Should().BeNull();
        visit.ServerName.Should().BeEmpty();
        visit.SettingsName("Rowan").Should().Be(Path.Combine(".visits", "Rowan"));
        Time.Seconds = 25;
        Pump(manager, () => received.Count >= 2);
        received.Should().Equal(1, 2);
        Time.Seconds = 45;
        visit.Step(true).Should().Be(TravelAction.Wait);
        stream.Write(Frame(manager, new MapDataArgs { Width = 1, MapData = new byte[6] }, visitCrypto));
        var rows = 0;
        manager.OnMapData += _ => rows++;
        Pump(manager, () => rows == 1);
        Time.Seconds = 65;
        visit.Step(true).Should().Be(TravelAction.Wait);

        foreach (var args in new IPacketSerializable[]
                 {
                     new UserIdArgs { Id = 8 }, new MapInfoArgs { Name = "Arena" }, new AttributesArgs(),
                     new MapLoadCompleteArgs(), new MapChangeCompleteArgs()
                 })
            stream.Write(Frame(manager, args, visitCrypto));

        Pump(manager, () => visit.EntryComplete);
        visit.Step(false).Should().Be(TravelAction.Wait);
        visit.Step(true).Should().Be(TravelAction.Resume);
        Redirect(manager, (IPEndPoint)home.LocalEndpoint, ConnectionState.World, "Rowan", 93, "home-key1", 3);
        using var returnedPeer = home.AcceptTcpClient();
        manager.IsVisiting.Should().BeFalse();
        AvatarCapture.CurrentCardName.Should().BeNull();
        Pump(manager, () => !manager.IsRedirecting);
        CheckHandshake(manager, returnedPeer, 93, "Rowan", "home-key1", 3);
        using var returned = visit.Replacement();
        visit.Dispose();
        returned.Activate();
        //Reading CurrentCardName at home would load GlobalSettings, which opens a message box without game files.
        AvatarCapture.Visiting.Should().BeFalse();
        returned.ServerName.Should().Be("Unora");
        returned.SettingsName("Rowan").Should().Be("Rowan");
    }

    [Test]
    public void Login_redirect_is_synchronous_and_uses_default_salt()
    {
        using var manager = new ConnectionManager();
        using var login = Listen();
        Redirect(manager, (IPEndPoint)login.LocalEndpoint, ConnectionState.World, "Login");
        manager.State.Should().Be(ConnectionState.Login);
        manager.IsRedirecting.Should().BeFalse();
        var salts = typeof(Crypto).GetField("KeySalts", BindingFlags.Instance | BindingFlags.NonPublic)!;
        salts.GetValue(manager.Client.Crypto).Should().BeEquivalentTo(manager.Client.Crypto.GenerateKeySalts("default"));
    }

    [Test]
    public void Refused_destination_returns_to_login()
    {
        using var manager = new ConnectionManager();
        using var travel = new WorldTravel(manager, Time);
        using var refused = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        refused.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        Redirect(manager, (IPEndPoint)refused.LocalEndPoint!, ConnectionState.World);
        Pump(manager, () => !manager.IsRedirecting);
        travel.Step(false).Should().Be(TravelAction.Login);
    }

    [Test]
    public void Pending_switch_times_out_and_disposal_observes_connect()
    {
        using var manager = new ConnectionManager();
        using var travel = new WorldTravel(manager, Time);
        using var destination = Listen();
        Redirect(manager, (IPEndPoint)destination.LocalEndpoint, ConnectionState.World);
        Time.Seconds = 30;
        travel.Step(false).Should().Be(TravelAction.Login);
        manager.Dispose();
        manager.IsRedirecting.Should().BeFalse();
        typeof(ConnectionManager).GetField("TransferConnect", BindingFlags.Instance | BindingFlags.NonPublic)!
                                 .GetValue(manager).Should().BeNull();
        manager.Client.Connected.Should().BeFalse();
    }

    [Test]
    public void Servers_redirecting_to_each_other_share_one_deadline()
    {
        using var manager = new ConnectionManager();
        using var first = Listen();
        using var second = Listen();
        var travel = new WorldTravel(manager, Time);

        for (var i = 0; i < 6; i++)
        {
            Time.Seconds = i * 22;
            Redirect(manager, (IPEndPoint)(i % 2 == 0 ? first : second).LocalEndpoint, ConnectionState.World);
            Pump(manager, () => !manager.IsRedirecting);
            travel.Step(false).Should().Be(TravelAction.Replace);
            var next = travel.Replacement();
            travel.Dispose();
            travel = next;
        }

        Time.Seconds = 120;
        travel.Step(false).Should().Be(TravelAction.Login);
        travel.Dispose();
    }

    [Test]
    public void Saves_do_nothing_before_a_character_is_known()
    {
        var settings = new LocalPlayerSettingsRepository();

        Action save = () =>
        {
            settings.SaveFamilyList(new FamilyList());
            settings.SaveFriendList(["Rowan"]);
            settings.SaveMacros(new string[10]);
            settings.SaveSkillChants([]);
            settings.SaveSpellChants([]);
        };

        save.Should().NotThrow();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public void Silent_or_endlessly_streaming_destination_times_out(bool streaming)
    {
        using var manager = new ConnectionManager();
        using var source = new WorldTravel(manager, Time);
        using var destination = Listen();
        Redirect(manager, (IPEndPoint)destination.LocalEndpoint, ConnectionState.World);
        using var peer = destination.AcceptTcpClient();
        Pump(manager, () => !manager.IsRedirecting);
        using var visit = source.Replacement();
        source.Dispose();
        visit.Activate();

        if (streaming)
            for (var i = 1; i <= 5; i++)
            {
                Time.Seconds = i * 22;
                peer.GetStream().Write(Frame(manager, new LocationArgs { X = i }));
                Pump(manager, () => manager.PlayerX == i);
                visit.Step(false).Should().Be(TravelAction.Wait);
            }

        Time.Seconds = streaming ? 120 : 30;
        visit.Step(false).Should().Be(TravelAction.Login);
    }

    [Test]
    public void Login_AdvertisesWorldTransferBattleworldPanelAndZoneEffect()
    {
        using var manager = new ConnectionManager();
        using var login = Listen();
        manager.Client.Connect("127.0.0.1", ((IPEndPoint)login.LocalEndpoint).Port);
        using var peer = login.AcceptTcpClient();
        manager.Client.Crypto = new Crypto(1, Key, "Rowan");
        typeof(ConnectionManager).GetProperty(nameof(manager.State))!.SetValue(manager, ConnectionState.Login);

        manager.Login("Rowan", "password", 11, 22);

        peer.ReceiveTimeout = 5000;
        var stream = peer.GetStream();
        Span<byte> header = stackalloc byte[3];
        stream.ReadExactly(header);
        header[0].Should().Be(0xAA);
        var length = (header[1] << 8) + header[2];
        var bytes = new byte[length + 3];
        header.CopyTo(bytes);
        stream.ReadExactly(bytes.AsSpan(3));
        bytes[3].Should().Be((byte)ClientOpCode.Login);
        //opcode, sequence, string8 name, string8 password, 14-byte client-info block, platform byte, flags byte,
        //plus the 8 bytes client encryption appends (hash tail and key bytes)
        length.Should().Be(1 + (1 + 5) + (1 + 8) + 14 + 1 + 1 + 9);

        //the serializer does not decrypt (the receive loop does), so decrypt as the login server would:
        //framing is signature, length, opcode, sequence, then the encrypted buffer
        var payload = bytes.AsSpan(5);
        new Crypto(1, Key, "Rowan").ServerDecrypt(ref payload, (byte)ClientOpCode.Login, bytes[4]);
        payload.Length.Should().Be(31);

        var reader = new SpanReader(Encoding.GetEncoding(949), payload);
        var args = new LoginConverter().Deserialize(ref reader);
        reader.Remaining.Should().Be(0);
        args.Name.Should().Be("Rowan");
        args.Password.Should().Be("password");
        args.ClientId1.Should().Be(11);
        args.ClientId2.Should().Be(22);
        args.Platform.Should().Be(ClientPlatform.Pc);
        args.Flags.Should().Be(ClientFlags.WorldTransfer | ClientFlags.BattleworldPanel | ClientFlags.ZoneEffect);
        ((byte)args.Flags).Should().Be(7);
    }

    [Test]
    public void LoginConverter_WritesPlatformThenFlagsAsTrailingBytes()
    {
        var writer = new SpanWriter(Encoding.GetEncoding(949), usePooling: false);
        new LoginConverter().Serialize(ref writer, new LoginArgs
        {
            Name = "Rowan",
            Password = "password",
            ClientId1 = 11,
            ClientId2 = 22,
            IsValid = true,
            Platform = ClientPlatform.Pc,
            Flags = ClientFlags.WorldTransfer | ClientFlags.BattleworldPanel
        });

        var bytes = writer.ToSpan().ToArray();
        //string8 name, string8 password, 14-byte client-info block, platform, flags
        bytes.Length.Should().Be((1 + 5) + (1 + 8) + 14 + 1 + 1);
        bytes[^2].Should().Be((byte)ClientPlatform.Pc);
        bytes[^1].Should().Be(3);
    }

    [Test]
    public void RedirectAck_ExactBytes_PanelAppendsOneByte_LegacyKeepsExactLength()
    {
        var enc = Encoding.GetEncoding(949);

        byte[] Serialize(ClientFlags flags)
        {
            var writer = new SpanWriter(enc, usePooling: false);
            new ClientRedirectedConverter().Serialize(ref writer, new ClientRedirectedArgs
            {
                Seed = 1,
                Key = Key,
                Name = "Rowan",
                Id = 17,
                Flags = flags
            });
            return writer.ToSpan().ToArray();
        }

        var panel = Serialize(ClientFlags.BattleworldPanel);
        panel.Should().Equal(
            new byte[] { 1, 9 }.Concat(Encoding.ASCII.GetBytes(Key))
                                .Concat(new byte[] { 5 })
                                .Concat(Encoding.ASCII.GetBytes("Rowan"))
                                .Concat(new byte[] { 0, 0, 0, 17, 2 })
                                .ToArray());

        var legacy = Serialize(ClientFlags.None);
        legacy.Should().Equal(panel[..^1]);
    }

    [Test]
    public void RedirectAcks_ReAdvertiseBattleworldPanelAndZoneEffectOnEveryWorldHop_AndNotToLogin()
    {
        using var manager = new ConnectionManager();
        using var home = Listen();
        using var arena = Listen();

        //local login redirect into the home world
        Redirect(manager, (IPEndPoint)home.LocalEndpoint, ConnectionState.Login);
        using var homePeer = home.AcceptTcpClient();
        CheckHandshake(manager, homePeer, 17, "Rowan", Key, 1);
        manager.State.Should().Be(ConnectionState.World);

        //world to world: home (Unora) to the visiting world
        Redirect(manager, (IPEndPoint)arena.LocalEndpoint, ConnectionState.World, "ArenaRowan", 42, "visit-key", 2);
        using var arenaPeer = arena.AcceptTcpClient();
        Pump(manager, () => !manager.IsRedirecting);
        CheckHandshake(manager, arenaPeer, 42, "ArenaRowan", "visit-key", 2);

        //and back again: the panel bit must survive the return hop too
        Redirect(manager, (IPEndPoint)home.LocalEndpoint, ConnectionState.World, "Rowan", 93, "home-key1", 3);
        using var returnedPeer = home.AcceptTcpClient();
        Pump(manager, () => !manager.IsRedirecting);
        CheckHandshake(manager, returnedPeer, 93, "Rowan", "home-key1", 3);

        //a redirect back to login is not a world acknowledgement: legacy bytes, no trailing flags (the ZoneEffect bit rides beside BattleworldPanel on world hops, checked by CheckHandshake)
        using var login = Listen();
        Redirect(manager, (IPEndPoint)login.LocalEndpoint, ConnectionState.World, "Login", 55, "login-key", 4);
        using var loginPeer = login.AcceptTcpClient();
        CheckHandshake(manager, loginPeer, 55, "Login", "login-key", 4, ClientFlags.None);
        manager.State.Should().Be(ConnectionState.Login);
    }
}

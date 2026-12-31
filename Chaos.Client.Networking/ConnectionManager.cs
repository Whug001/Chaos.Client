#region
using System.Buffers;
using System.Diagnostics;
using System.Net;
using Chaos.Cryptography;
using Chaos.DarkAges.Definitions;
using Chaos.Geometry;
using Chaos.Geometry.Abstractions.Definitions;
using Chaos.DarkAges.Karting;
using Chaos.Networking.Abstractions.Definitions;
using Chaos.Networking.Entities.Client;
using Chaos.Networking.Entities.Server;
using Chaos.Packets;
using Chaos.Packets.Abstractions;
#endregion

namespace Chaos.Client.Networking;

/// <summary>
///     Manages the connection lifecycle: Lobby handshake, login redirect, and world entry. Drives state transitions and
///     orchestrates the GameClient through each phase.
/// </summary>
public sealed partial class ConnectionManager : IDisposable
{
    private readonly Action<ServerPacket>?[] PacketHandlers = new Action<ServerPacket>?[byte.MaxValue + 1];
    private WorldEntryState EntryState;
    private RedirectInfo? PendingRedirect;
    private Task? TransferConnect;
    private CancellationTokenSource? TransferTimeout;
    private bool WorldTransfer;
    private IPEndPoint? HomeWorld;

    /// <summary>Whether the destination differs from the world selected at login.</summary>
    public bool IsVisiting { get; private set; }

    /// <summary>Raised for decoded world entry packets, including each map row.</summary>
    public event Action? EntryProgress;

    private static bool Visiting(IPEndPoint? home, IPEndPoint destination)
        => !destination.Equals(home);
    private bool TamerClientOutOfDateWarned;

    /// <summary>
    ///     The local player's unique entity ID, assigned by the server upon world entry.
    /// </summary>
    public uint AislingId { get; private set; }

    /// <summary>
    ///     The name of the logged-in character, populated when <see cref="Login" /> is called.
    /// </summary>
    public string AislingName { get; private set; } = string.Empty;

    /// <summary>
    ///     The player's latest merged attribute snapshot. Partial server updates are merged so this always reflects the full state.
    /// </summary>
    public AttributesArgs? Attributes { get; private set; }

    /// <summary>
    ///     The current map's metadata (map ID, dimensions, flags), updated on each map change.
    /// </summary>
    public MapInfoArgs? MapInfo { get; private set; }

    /// <summary>
    ///     The player's current X tile coordinate, updated on walk confirmations and location packets.
    /// </summary>
    public int PlayerX { get; private set; }

    /// <summary>
    ///     The player's current Y tile coordinate, updated on walk confirmations and location packets.
    /// </summary>
    public int PlayerY { get; private set; }

    /// <summary>
    ///     The name of the server the client is currently connected to.
    /// </summary>
    public string ServerName { get; set; } = string.Empty;

    /// <summary>
    ///     The current phase of the connection lifecycle. Fires <see cref="StateChanged" /> on transitions.
    /// </summary>
    public ConnectionState State
    {
        get;

        private set
        {
            if (field == value)
                return;

            var old = field;
            field = value;

            //a new login may bring a newer tamer protocol again, so the out-of-date warning may show once more
            if (value == ConnectionState.Login)
                TamerClientOutOfDateWarned = false;

            StateChanged?.Invoke(old, value);
        }
    } = ConnectionState.Disconnected;

    /// <summary>
    ///     A redirect has been received and the old connection is being torn down before it is followed. The state passes
    ///     through <see cref="ConnectionState.Disconnected" /> meanwhile, which is not a lost connection.
    /// </summary>
    public bool IsRedirecting => PendingRedirect is not null;

    /// <summary>
    ///     The low-level TCP client used for packet I/O, encryption, and socket management.
    /// </summary>
    public GameClient Client { get; }

    public ConnectionManager()
    {
        Client = new GameClient();
        Client.OnDisconnected += HandleDisconnected;
        IndexHandlers();
    }

    private void SendIfWorld<T>(T args) where T : IPacketSerializable
    {
        if (State != ConnectionState.World)
            return;

        Client.Send(args);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        CancelRedirect();
        Client.Dispose();
    }

    /// <summary>Stops a pending transfer before the connection is reused or disposed.</summary>
    public void CancelRedirect()
    {
        PendingRedirect = null;
        TransferTimeout?.Cancel();

        if (TransferConnect is not null)
            FinishConnect();
    }

    private Exception? FinishConnect()
    {
        try
        {
            TransferConnect!.GetAwaiter().GetResult();

            return null;
        } catch (Exception ex)
        {
            Debug.WriteLine($"Transfer connection ended: {ex}");

            return ex;
        } finally
        {
            TransferTimeout!.Dispose();
            TransferTimeout = null;
            TransferConnect = null;
        }
    }

    /// <summary>
    ///     Sends a password change request to the login server.
    /// </summary>
    /// <param name="name">The account name.</param>
    /// <param name="currentPassword">The current password.</param>
    /// <param name="newPassword">The new password.</param>
    public void ChangePassword(string name, string currentPassword, string newPassword)
    {
        if (State != ConnectionState.Login)
            return;

        Client.Send(
            new PasswordChangeArgs
            {
                Name = name,
                CurrentPassword = currentPassword,
                NewPassword = newPassword
            });
    }

    public void SendKartInput(KartInputArgs args) => SendIfWorld(args);

    private void SendIfLogin<T>(T args) where T : IPacketSerializable
    {
        if (State != ConnectionState.Login)
            return;
        Client.Send(args);
    }


    /// <summary>
    ///     Sends a click on an entity (NPC, creature, aisling, ground item).
    /// </summary>
    public void ClickEntity(uint targetId)
        => SendIfWorld(
            new ClickArgs
            {
                ClickType = ClickType.TargetId,
                TargetId = targetId
            });

    /// <summary>
    ///     Sends a click on a map tile.
    /// </summary>
    public void ClickTile(int x, int y)
        => SendIfWorld(
            new ClickArgs
            {
                ClickType = ClickType.TargetPoint,
                TargetPoint = new Point(x, y)
            });

    /// <summary>
    ///     Sends a world map node click.
    /// </summary>
    public void ClickWorldMapNode(
        ushort mapId,
        int x,
        int y,
        ushort checkSum)
        => SendIfWorld(
            new WorldMapClickArgs
            {
                MapId = mapId,
                Point = new Point(x, y),
                CheckSum = checkSum
            });

    /// <summary>
    ///     Connects to the lobby server, performs the Version/ConnectionInfo handshake.
    /// </summary>
    /// <param name="host">The lobby server hostname or IP address.</param>
    /// <param name="port">The lobby server port.</param>
    /// <param name="clientVersion">The client version to send during handshake.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task ConnectToLobbyAsync(
        string host,
        int port,
        ushort clientVersion,
        CancellationToken ct = default)
    {
        State = ConnectionState.Connecting;
        Client.Crypto = new Crypto();
        Client.SetSequence(0);

        //set all acceptconnection handler state before connectasync starts the receive loop.
        //the receive loop starts inside connectasync and acceptconnection can arrive immediately,
        //so the handler must have everything it needs before the socket connects.
        LobbyClientVersion = clientVersion;
        PendingLobbyVersion = true;
        PendingTargetState = ConnectionState.Lobby;

        try
        {
            await Client.ConnectAsync(host, port, ct);
        } catch (Exception ex)
        {
            PendingLobbyVersion = false;
            State = ConnectionState.Disconnected;
            OnError?.Invoke($"Failed to connect to lobby: {ex.Message}");
        }
    }

    /// <summary>
    ///     Sends the finalized character creation request (appearance choices) to the login server.
    /// </summary>
    /// <param name="hairStyle">The selected hair style index.</param>
    /// <param name="gender">The selected gender.</param>
    /// <param name="hairColor">The selected hair color.</param>
    public void CreateCharFinalize(byte hairStyle, Gender gender, DisplayColor hairColor)
    {
        if (State != ConnectionState.Login)
            return;

        Client.Send(
            new CreateCharFinalizeArgs
            {
                HairStyle = hairStyle,
                Gender = gender,
                HairColor = hairColor
            });
    }

    /// <summary>
    ///     Sends the initial character creation request (name and password) to the login server.
    /// </summary>
    /// <param name="name">The character name.</param>
    /// <param name="password">The account password.</param>
    public void CreateCharInitial(string name, string password)
    {
        if (State != ConnectionState.Login)
            return;

        Client.Send(
            new CreateCharInitialArgs
            {
                Name = name,
                Password = password
            });
    }

    /// <summary>
    ///     Sends a gold drop request onto the ground.
    /// </summary>
    /// <param name="amount">The amount of gold to drop.</param>
    /// <param name="x">The destination tile X coordinate.</param>
    /// <param name="y">The destination tile Y coordinate.</param>
    public void DropGold(int amount, int x, int y)
        => SendIfWorld(
            new GoldDropArgs
            {
                Amount = amount,
                DestinationPoint = new Point(x, y)
            });

    /// <summary>
    ///     Sends a gold give request to a creature/NPC.
    /// </summary>
    /// <param name="amount">The amount of gold to give.</param>
    /// <param name="targetId">The target entity ID.</param>
    public void DropGoldOnCreature(int amount, uint targetId)
        => SendIfWorld(
            new GoldDroppedOnCreatureArgs
            {
                Amount = amount,
                TargetId = targetId
            });

    /// <summary>
    ///     Sends an item drop request onto the ground.
    /// </summary>
    /// <param name="sourceSlot">The inventory slot of the item to drop.</param>
    /// <param name="x">The destination tile X coordinate.</param>
    /// <param name="y">The destination tile Y coordinate.</param>
    /// <param name="count">The number of items to drop (for stackable items).</param>
    public void DropItem(
        byte sourceSlot,
        int x,
        int y,
        int count = 1)
        => SendIfWorld(
            new ItemDropArgs
            {
                SourceSlot = sourceSlot,
                DestinationPoint = new Point(x, y),
                Count = count
            });

    /// <summary>
    ///     Sends an item give request to a creature/NPC.
    /// </summary>
    /// <param name="sourceSlot">The inventory slot of the item to give.</param>
    /// <param name="targetId">The target entity ID.</param>
    /// <param name="count">The number of items to give (for stackable items).</param>
    public void DropItemOnCreature(byte sourceSlot, uint targetId, byte count = 1)
        => SendIfWorld(
            new ItemDroppedOnCreatureArgs
            {
                SourceSlot = sourceSlot,
                TargetId = targetId,
                Count = count
            });

    private void FollowPendingRedirect()
    {
        if (PendingRedirect is not { } redirect)
            return;

        State = ConnectionState.Connecting;

        //lobby→login uses empty keysaltseed (falls back to "default"), login→world uses character name
        var keySaltSeed = redirect.TargetState == ConnectionState.Login ? string.Empty : redirect.Name;
        Client.Crypto = new Crypto(redirect.Seed, redirect.Key, keySaltSeed);
        Client.SetSequence(0);
        EntryState = WorldEntryState.None;

        PendingTargetState = redirect.TargetState;

        if (redirect.TargetState == ConnectionState.World)
        {
            AislingId = 0;
            Attributes = null;
            MapInfo = null;
            PlayerX = PlayerY = 0;
            TamerClientOutOfDateWarned = false;
        }

        if (WorldTransfer)
        {
            TransferTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            TransferConnect = Client.ConnectAsync(redirect.EndPoint.Address.ToString(), redirect.EndPoint.Port, TransferTimeout.Token);

            return;
        }

        CompleteRedirect(redirect);
    }

    private void CompleteRedirect(RedirectInfo redirect)
    {
        PendingRedirect = null;

        try
        {
            if (TransferConnect is not null)
            {
                if (FinishConnect() is { } error)
                    throw new IOException(error.Message, error);

                if (!Client.Connected)
                    throw new IOException("The destination closed the connection.");
            } else
                Client.Connect(redirect.EndPoint.Address.ToString(), redirect.EndPoint.Port);
        } catch (Exception ex)
        {
            State = ConnectionState.Disconnected;
            OnError?.Invoke($"Failed to connect after redirect: {ex.Message}");

            return;
        }

        //send clientredirected immediately after connecting.
        //not all servers send acceptconnection before expecting this packet.
        State = PendingTargetState;

        //A close while Connecting is ignored by HandleDisconnected.
        if (!Client.Connected)
        {
            State = ConnectionState.Disconnected;

            return;
        }

        Client.Send(
            new ClientRedirectedArgs
            {
                Id = redirect.Id,
                Seed = redirect.Seed,
                Key = redirect.Key,
                Name = redirect.Name,
                //world servers restore WorldTransfer from the signed redirect, which carries no panel bit;
                //re-advertise the panel and zone bits on every ack to a world so the native packets keep flowing across hops
                Flags = State == ConnectionState.World ? ClientFlags.BattleworldPanel | ClientFlags.ZoneEffect : ClientFlags.None
            });

        if (State == ConnectionState.Login)
            RequestHomepage();
    }

    /// <summary>
    ///     Sends login credentials to the login server.
    /// </summary>
    /// <param name="name">The character name.</param>
    /// <param name="password">The account password.</param>
    /// <param name="clientId1">First client identification value.</param>
    /// <param name="clientId2">Second client identification value.</param>
    public void Login(
        string name,
        string password,
        uint clientId1 = 1,
        uint clientId2 = 1)
    {
        if (State != ConnectionState.Login)
            return;

        IsVisiting = false;
        HomeWorld = null;
        AislingName = name;

        Client.Send(
            new LoginArgs
            {
                Name = name,
                Password = password,
                ClientId1 = clientId1,
                ClientId2 = clientId2,
                Flags = ClientFlags.WorldTransfer | ClientFlags.BattleworldPanel | ClientFlags.ZoneEffect,
                IsValid = true
            });
    }

    //--- inventory ---

    /// <summary>
    ///     Fired when an item is added to the inventory pane.
    /// </summary>
    public event AddItemToPaneHandler? OnAddItemToPane;

    //--- skills / spells ---

    /// <summary>
    ///     Fired when a skill is added to the skill pane.
    /// </summary>
    public event AddSkillToPaneHandler? OnAddSkillToPane;

    /// <summary>
    ///     Fired when a spell is added to the spell pane.
    /// </summary>
    public event AddSpellToPaneHandler? OnAddSpellToPane;

    /// <summary>
    ///     Fired when a spell/effect animation should play.
    /// </summary>
    public event AnimationHandler? OnAnimation;

    /// <summary>
    ///     Fired when player attributes are updated.
    /// </summary>
    public event AttributesHandler? OnAttributes;

    /// <summary>
    ///     Fired when a body animation is triggered on an entity.
    /// </summary>
    public event BodyAnimationHandler? OnBodyAnimation;

    /// <summary>
    ///     Fired when the server reports which prize emotes the character has unlocked.
    /// </summary>
    public event Action<EmoteUnlocksArgs>? OnEmoteUnlocks;

    /// <summary>
    ///     Fired when a casting animation should be cancelled.
    /// </summary>
    public event CancelCastingHandler? OnCancelCasting;

    /// <summary>
    ///     Fired when the server confirms the player's own walk. Args: (direction, oldX, oldY).
    /// </summary>
    public event ClientWalkResponseHandler? OnClientWalkResponse;

    /// <summary>
    ///     Fired when the server refuses the player's own walk instead of acking it. Args: (x, y, direction).
    /// </summary>
    public event WalkRejectHandler? OnWalkReject;

    /// <summary>
    ///     Fired when a skill or spell cooldown starts.
    /// </summary>
    public event CooldownHandler? OnCooldown;

    /// <summary>
    ///     Fired when another entity changes facing direction. Args: (sourceId, direction).
    /// </summary>
    public event CreatureTurnHandler? OnCreatureTurn;

    /// <summary>
    ///     Fired when another entity walks. Args: (sourceId, oldX, oldY, direction).
    /// </summary>
    public event CreatureWalkHandler? OnCreatureWalk;

    /// <summary>
    ///     Fired when an aisling display is received.
    /// </summary>
    public event DisplayAislingHandler? OnDisplayAisling;

    /// <summary>
    ///     Fired when a bulletin board should be displayed.
    /// </summary>
    public event DisplayBoardHandler? OnDisplayBoard;

    /// <summary>
    ///     Fired when an NPC dialog should be displayed.
    /// </summary>
    public event DisplayDialogHandler? OnDisplayDialog;

    /// <summary>
    ///     Fired when an editable notepad should be displayed.
    /// </summary>
    public event DisplayEditableNotepadHandler? OnDisplayEditableNotepad;

    /// <summary>
    ///     Fired when an exchange/trade window should be displayed.
    /// </summary>
    public event DisplayExchangeHandler? OnDisplayExchange;

    /// <summary>
    ///     Fired when a group invite is received.
    /// </summary>
    public event DisplayGroupInviteHandler? OnDisplayGroupInvite;

    //--- npc interaction ---

    /// <summary>
    ///     Fired when an NPC menu should be displayed.
    /// </summary>
    public event DisplayMenuHandler? OnDisplayMenu;

    /// <summary>
    ///     Fired when a public chat message is displayed.
    /// </summary>
    public event DisplayPublicMessageHandler? OnDisplayPublicMessage;

    /// <summary>
    ///     Fired when a chat translation is received.
    /// </summary>
    public event ChatTranslationHandler? OnChatTranslation;

    /// <summary>
    ///     Fired when a read-only notepad should be displayed.
    /// </summary>
    public event DisplayReadonlyNotepadHandler? OnDisplayReadonlyNotepad;

    /// <summary>
    ///     Fired when an equipment slot is cleared.
    /// </summary>
    public event DisplayUnequipHandler? OnDisplayUnequip;

    /// <summary>
    ///     Fired when a visible entity (non-aisling) is received.
    /// </summary>
    public event DisplayVisibleEntitiesHandler? OnDisplayVisibleEntities;

    /// <summary>
    ///     Fired when an entity's tint color is set.
    /// </summary>
    public event SetEntityTintHandler? OnSetEntityTint;

    /// <summary>
    ///     Fired when an entity's current steps-per-second override changes, or when it becomes visible.
    /// </summary>
    public event SetEntitySpeedHandler? OnSetEntitySpeed;

    /// <summary>
    ///     Fired when an entity's remaining damage-absorption barrier changes, or when it becomes visible.
    /// </summary>
    public event SetEntityBarrierHandler? OnSetEntityBarrier;

    /// <summary>
    ///     Fired when the playing song or its Harmony changes.
    /// </summary>
    public event SetSongStateHandler? OnSetSongState;

    public event SetIchorStateHandler? OnSetIchorState;

    public event SetRageStateHandler? OnSetRageState;

    public event SetValorStateHandler? OnSetValorState;

    public event SetMaliceStateHandler? OnSetMaliceState;

    public event SetOxygenStateHandler? OnSetOxygenState;

    public event SetBindStateHandler? OnSetBindState;

    public event SetMapEffectsHandler? OnSetMapEffects;

    public event SetSpellTargetFilterHandler? OnSetSpellTargetFilter;

    public event SetGroupStateHandler? OnSetGroupState;

    public event SetGroupPositionsHandler? OnSetGroupPositions;

    /// <summary>
    ///     Fired when the server issues a song call to answer.
    /// </summary>
    public event SongCallHandler? OnSongCall;

    /// <summary>
    ///     Fired when the server sends the player's user options.
    /// </summary>
    public event UserOptionsHandler? OnUserOptions;

    /// <summary>
    ///     Fired when a market display packet is received from the server.
    /// </summary>
    public event MarketDisplayHandler? OnMarketDisplay;

    /// <summary>
    ///     Fired when a bank display packet is received from the server.
    /// </summary>
    public event BankDisplayHandler? OnBankDisplay;

    /// <summary>
    ///     Fired when a slot machine display packet is received from the server.
    /// </summary>
    public event SlotMachineDisplayHandler? OnSlotMachineDisplay;

    /// <summary>
    ///     Fired when a wheel (Gilded Spindle) display packet is received from the server.
    /// </summary>
    public event WheelDisplayHandler? OnWheelDisplay;

    /// <summary>
    ///     Fired when a lockpick window display packet is received from the server.
    /// </summary>
    public event LockpickDisplayHandler? OnLockpickDisplay;

    /// <summary>
    ///     Fired when a mount window display packet is received from the server.
    /// </summary>
    public event MountWindowDisplayHandler? OnMountWindowDisplay;

    /// <summary>
    ///     Fired when an effects window display packet is received from the server.
    /// </summary>
    public event EffectWindowDisplayHandler? OnEffectWindowDisplay;

    /// <summary>
    ///     Fired when a crane prize reveal packet is received from the server: the prize a won capsule held.
    /// </summary>
    public event Action<CranePrizeRevealArgs>? OnCranePrizeReveal;

    /// <summary>
    ///     Fired when a held Plush look packet is received from the server: the look of the crane Plush a player holds,
    ///     or null when none is showing.
    /// </summary>
    public event Action<HeldPlushLookArgs>? OnHeldPlushLook;

    /// <summary>
    ///     Fired when a crane controls packet is received from the server: the operator's steering started (with the
    ///     seconds left), its countdown ticked, or it ended.
    /// </summary>
    public event Action<CraneControlsArgs>? OnCraneControls;

    /// <summary>
    ///     Fired when a guild hall editor display packet is received from the server: open, close, refused, tiles or NPCs.
    /// </summary>
    public event GuildHallEditorDisplayHandler? OnGuildHallEditorDisplay;
    public event HallBattleDisplayHandler? OnHallBattleDisplay;

    /// <summary>
    ///     Fired when a fishing window display packet is received from the server.
    /// </summary>
    public event FishingDisplayHandler? OnFishingDisplay;

    public event CarvingRubbingDisplayHandler? OnCarvingRubbingDisplay;

    public event TurkeyShootDisplayHandler? OnTurkeyShootDisplay;
    public event BrassRingDisplayHandler? OnBrassRingDisplay;

    public event CannonFairDisplayHandler? OnCannonFairDisplay;

    /// <summary>
    ///     Fired when the server opens or closes the Pumpkin Carving window.
    /// </summary>
    public event PumpkinCarvingDisplayHandler? OnPumpkinCarvingDisplay;

    /// <summary>
    ///     Fired when the server says how a Pumpkin Carving pumpkin looks.
    /// </summary>
    public event PumpkinLookHandler? OnPumpkinLook;

    /// <summary>
    ///     Fired when the server lights or puts out a non-player entity's lantern.
    /// </summary>
    public event EntityLanternHandler? OnEntityLantern;

    /// <summary>
    ///     Fired when the quest log list is received from the server.
    /// </summary>
    public event QuestLogDisplayHandler? OnQuestLogDisplay;

    /// <summary>
    ///     Fired when the server asks for the hotkey help window (Terminus's "Hotkeys").
    /// </summary>
    public event HotkeyHelpOpenHandler? OnHotkeyHelpOpen;

    /// <summary>
    ///     Fired when a poker table display packet is received from the server.
    /// </summary>
    public event PokerTableDisplayHandler? OnPokerTableDisplay;

    /// <summary>
    ///     Fired when a beauty shop display packet is received from the server.
    /// </summary>
    public event BeautyShopDisplayHandler? OnBeautyShopDisplay;

    /// <summary>
    ///     Fired when a dye shop display packet is received from the server.
    /// </summary>
    public event DyeShopDisplayHandler? OnDyeShopDisplay;

    public event FittingRoomDisplayHandler? OnFittingRoomDisplay;

    public event BugReportOpenHandler? OnBugReportOpen;

    /// <summary>
    ///     Fired when the Theatre's lighting setup arrives (on entering the Theatre and after each change).
    /// </summary>
    public event StageLightingStateHandler? OnStageLightingState;
    public event CinemaStateHandler? OnCinemaState;

    /// <summary>Fired when the current map's mirrors arrive (on entering a map with the mirror script).</summary>
    public event MirrorLayoutHandler? OnMirrorLayout;

    /// <summary>Fired for every Tumble Tower state packet (layout, tile changes, falls, label numbers, clear).</summary>
    public event TumbleTowerStateHandler? OnTumbleTowerState;

    /// <summary>Fired for every Drowned Causeway state packet (schedule, phase and clock, hold, clear).</summary>
    public event DrownedCausewayStateHandler? OnDrownedCausewayState;

    /// <summary>Fired for every Glass Way state packet (round and clock, lit pane, go, step, crack, survivors, label, clear).</summary>
    public event GlassWayStateHandler? OnGlassWayState;
    public event EntityLookHandler? OnEntityLook;

    public event KartTrackLayoutReceivedHandler? KartTrackLayoutReceived;
    public event KartSnapshotReceivedHandler? KartSnapshotReceived;
    public event KartRaceEventReceivedHandler? KartRaceEventReceived;

    /// <summary>Fired when a player's reflection climbs out of a haunted mirror nearby.</summary>
    public event MirrorDoubleHandler? OnMirrorDouble;

    /// <summary>
    ///     Fired when the server opens, updates the scene list of, or closes the Stage Lighting window.
    /// </summary>
    public event StageLightingBoardHandler? OnStageLightingBoard;

    /// <summary>Fired when the server opens the guild cloak editor or updates its status line.</summary>
    public event GuildCloakEditorHandler? OnGuildCloakEditor;

    /// <summary>Fired when the server says which design a player's guild cloak shows.</summary>
    public event GuildCloakLookHandler? OnGuildCloakLook;

    /// <summary>Fired when an approved guild cloak design arrives.</summary>
    public event GuildCloakDesignHandler? OnGuildCloakDesign;

    /// <summary>Fired when the player's emblem book arrives.</summary>
    public event EmblemBookHandler? OnEmblemBook;

    /// <summary>Fired when the server opens or updates the guild cloak review window.</summary>
    public event GuildCloakReviewListHandler? OnGuildCloakReviewList;

    /// <summary>Fired when the server opens or refreshes the mayor's town import window.</summary>
    public event TownImportBoardHandler? OnTownImportBoard;

    /// <summary>Fired when the server opens or refreshes the admin town import window.</summary>
    public event TownImportAdminHandler? OnTownImportAdmin;

    /// <summary>Fired when the server opens or refreshes the ballot window.</summary>
    public event TownBallotHandler? OnTownBallot;
    /// <summary>Fired when the server opens, refreshes or closes the Arena Host Panel.</summary>
    public event ArenaHostDisplayHandler? OnArenaHostDisplay;

    /// <summary>Fired when the server opens, refreshes, updates or closes the crafting windows.</summary>
    public event CraftingDisplayHandler? OnCraftingDisplay;

    /// <summary>Fired when the server opens or refreshes the commission board window.</summary>
    public event CommissionBoardDisplayHandler? OnCommissionBoardDisplay;

    /// <summary>Fired when the server sends the card windows a binder snapshot, an opened pack, or close.</summary>
    public event TcgCollectionDisplayHandler? OnTcgCollectionDisplay;

    /// <summary>Fired when the server sends a ranked queue update, a ready check, ranked info, or a ranked result.</summary>
    public event TcgRankedDisplayHandler? OnTcgRankedDisplay;

    /// <summary>Fired when the server sends a card challenge, an offer, or the challenge windows closing.</summary>
    public event TcgDisplayHandler? OnTcgDisplay;

    /// <summary>Fired when the server sends the stable window a catalog, a snapshot, or close.</summary>
    public event TamerDisplayHandler? OnTamerDisplay;

    /// <summary>Fired when the server sends one battle part: a start, events, or end.</summary>
    public event TamerBattleDisplayHandler? OnTamerBattleDisplay;

    /// <summary>
    ///     The orange-bar text shown when a tamer packet fails to decode: the server speaks a newer tamer protocol.
    /// </summary>
    public const string TamerClientOutOfDateMessage = "Your client is out of date for the tamer feature. Please update.";

    /// <summary>
    ///     Fired at most once per login when a tamer packet (TamerDisplay, TamerBattleDisplay, SetBindState) fails to
    ///     decode, so the UI can warn that the client is out of date instead of failing silently.
    /// </summary>
    public event TamerClientOutOfDateHandler? OnTamerClientOutOfDate;

    /// <summary>Fired when the server sends one season of the Endless Tower leaderboard.</summary>
    public event TowerLeaderboardHandler? OnTowerLeaderboard;

    /// <summary>Fired when the server opens, refreshes or answers a Mileth College window, or sends a picture part.</summary>
    public event CollegeDisplayHandler? OnCollegeDisplay;

    /// <summary>The song composer for a town contest, the contest review window, or a town song to play.</summary>
    public event TownContestDisplayHandler? OnTownContestDisplay;

    /// <summary>The town banner posts on the current map.</summary>
    public event TownBannerPostsHandler? OnTownBannerPosts;

    /// <summary>The learn-ability popup for a skill or spell, sent right after the requirements menu.</summary>
    public event LearnAbilityDisplayHandler? OnLearnAbilityDisplay;

    /// <summary>Fired when the server opens the guild emblem editor or updates its status line.</summary>
    public event GuildEmblemEditorHandler? OnGuildEmblemEditor;

    /// <summary>Fired when an approved guild emblem arrives.</summary>
    public event GuildEmblemDesignHandler? OnGuildEmblemDesign;

    /// <summary>
    ///     Fired when door states are updated.
    /// </summary>
    public event DoorHandler? OnDoor;

    /// <summary>
    ///     Fired when a status effect is applied or removed.
    /// </summary>
    public event EffectHandler? OnEffect;

    //--- equipment ---

    /// <summary>
    ///     Fired when an equipment slot is updated.
    /// </summary>
    public event EquipmentHandler? OnEquipment;

    /// <summary>
    ///     Fired when an error occurs during connection or handshake.
    /// </summary>
    public event ConnectionErrorHandler? OnError;

    /// <summary>
    ///     Fired when a logout response is received.
    /// </summary>
    public event ExitResponseHandler? OnExitResponse;

    /// <summary>
    ///     Fired after the server forced the client to echo a packet. The packet has already been sent; this event is
    ///     informational.
    /// </summary>
    public event ForceClientPacketHandler? OnForceClientPacket;

    //--- visual / audio ---

    /// <summary>
    ///     Fired when an entity's health bar should be displayed.
    /// </summary>
    public event HealthBarHandler? OnHealthBar;

    //--- world state ---

    /// <summary>
    ///     Fired when the ambient light level changes (time of day).
    /// </summary>
    public event LightLevelHandler? OnLightLevel;

    /// <summary>
    ///     Fired when the player's location changes.
    /// </summary>
    public event LocationChangedHandler? OnLocationChanged;

    /// <summary>
    ///     Fired when a login control is received (e.g. homepage URL).
    /// </summary>
    public event LoginControlHandler? OnLoginControl;

    /// <summary>
    ///     Fired when a login message is received (success, failure, or informational).
    /// </summary>
    public event LoginMessageHandler? OnLoginMessage;

    /// <summary>
    ///     Fired when a login notice (EULA) is received.
    /// </summary>
    public event LoginNoticeHandler? OnLoginNotice;

    /// <summary>
    ///     Fired when a map change is about to begin.
    /// </summary>
    public event MapChangePendingHandler? OnMapChangePending;

    /// <summary>
    ///     Fired for each row of map data received.
    /// </summary>
    public event MapDataHandler? OnMapData;

    /// <summary>
    ///     Fired when map info is received, before map data arrives.
    /// </summary>
    public event MapInfoHandler? OnMapInfo;

    /// <summary>
    ///     Fired when the server signals that map loading is complete.
    /// </summary>
    public event MapLoadCompleteHandler? OnMapLoadComplete;

    /// <summary>
    ///     Fired when metadata is received.
    /// </summary>
    public event MetaDataHandler? OnMetaData;

    /// <summary>
    ///     Fired when another player's profile is received.
    /// </summary>
    public event OtherProfileHandler? OnOtherProfile;

    /// <summary>
    ///     Fired when a portrait picture is received.
    /// </summary>
    public event PortraitPictureHandler? OnPortraitPicture;

    /// <summary>
    ///     Fired when a painted portrait display is received.
    /// </summary>
    public event PaintedPortraitDisplayHandler? OnPaintedPortraitDisplay;

    /// <summary>
    ///     Fired when a redirect is received and the client needs to connect to a new server.
    /// </summary>
    public event RedirectReceivedHandler? OnRedirectReceived;

    /// <summary>
    ///     Fired when a viewport refresh response is received.
    /// </summary>
    public event RefreshResponseHandler? OnRefreshResponse;

    /// <summary>
    ///     Fired when an entity is removed from the viewport.
    /// </summary>
    public event RemoveEntityHandler? OnRemoveEntity;

    /// <summary>
    ///     Fired when an item is removed from the inventory pane.
    /// </summary>
    public event RemoveItemFromPaneHandler? OnRemoveItemFromPane;

    /// <summary>
    ///     Fired when a skill is removed from the skill pane.
    /// </summary>
    public event RemoveSkillFromPaneHandler? OnRemoveSkillFromPane;

    /// <summary>
    ///     Fired when a spell is removed from the spell pane.
    /// </summary>
    public event RemoveSpellFromPaneHandler? OnRemoveSpellFromPane;

    /// <summary>
    ///     Fired when the player's own profile is received.
    /// </summary>
    public event SelfProfileHandler? OnSelfProfile;

    //--- chat / messages ---

    /// <summary>
    ///     Fired when a system message is received (yellow text, overhead, etc.).
    /// </summary>
    public event ServerMessageHandler? OnServerMessage;

    /// <summary>
    ///     Fired when the lobby handshake completes and the server table is received.
    /// </summary>
    public event ServerTableReceivedHandler? OnServerTableReceived;

    /// <summary>
    ///     Fired when a sound or music track should play.
    /// </summary>
    public event SoundHandler? OnSound;

    /// <summary>
    ///     Fired when the server assigns the local player's entity ID during world entry.
    /// </summary>
    public event UserIdHandler? OnUserId;

    /// <summary>
    ///     Fired when world entry is complete and all essential data (user ID, map, location, attributes) has been received.
    /// </summary>
    public event WorldEntryCompleteHandler? OnWorldEntryComplete;

    /// <summary>
    ///     Fired when a world list (online players) is received.
    /// </summary>
    public event WorldListHandler? OnWorldList;

    /// <summary>
    ///     Fired when the world map should be displayed.
    /// </summary>
    public event WorldMapHandler? OnWorldMap;

    //--- arena ---

    /// <summary>
    ///     Fired when a poll packet is received.
    /// </summary>
    public event Action<PollArgs>? OnPoll;

    /// <summary>
    ///     Sends a pickup request from a tile.
    /// </summary>
    /// <param name="x">The source tile X coordinate.</param>
    /// <param name="y">The source tile Y coordinate.</param>
    /// <param name="destinationSlot">The inventory slot to place the item in.</param>
    public void PickupItem(int x, int y, byte destinationSlot)
        => SendIfWorld(
            new PickupArgs
            {
                SourcePoint = new Point(x, y),
                DestinationSlot = destinationSlot
            });

    /// <summary>
    ///     Processes queued inbound packets, driving state transitions. Call this from the game loop's Update method.
    /// </summary>
    /// <param name="buffer">A reusable list that receives drained packets; cleared by the caller between frames.</param>
    public void ProcessPackets(List<ServerPacket> buffer)
    {
        //Finish on the game thread. Screen.Update installs the new handlers before the next drain.
        if (TransferConnect is { } connect)
        {
            if (connect.IsCompleted)
                CompleteRedirect(PendingRedirect!.Value);

            return;
        }

        Client.DrainPackets(buffer);

        var tamerDecodeFailed = false;

        foreach (var pkt in buffer)
        {
            try
            {
                if (PendingRedirect is null)
                    HandlePacket(pkt);
            } catch (Exception ex)
            {
                //malformed packet — skip. only a decode failure warns: a subscriber throwing after a
                //successful decode is that subscriber's bug, not a newer server protocol.
                Debug.WriteLine($"[ConnectionManager] ProcessPackets opcode {pkt.OpCode} skipped: {ex.Message}");

                if (ex is TamerDecodeException)
                    tamerDecodeFailed = true;
            } finally
            {
                ArrayPool<byte>.Shared.Return(pkt.Data);
            }
        }

        //the warning fires after every buffer is returned, so a throwing warning subscriber cannot skip the
        //rest of the batch or leak a rented buffer
        if (tamerDecodeFailed)
            WarnOnceForTamerVersionSkew();

        //follow pending redirect once the old connection is fully torn down
        if (PendingRedirect is not null && !Client.Connected)
            FollowPendingRedirect();
    }

    /// <summary>
    ///     Sends a raise stat request.
    /// </summary>
    /// <param name="stat">The stat to raise.</param>
    public void RaiseStat(Stat stat)
        => SendIfWorld(
            new RaiseStatArgs
            {
                Stat = stat
            });

    /// <summary>
    ///     Sends an exit/logout request.
    /// </summary>
    /// <param name="isRequest"><see langword="true" /> to request the logout dialog; <see langword="false" /> to confirm logout.</param>
    public void RequestExit(bool isRequest = true)
        => SendIfWorld(
            new ExitRequestArgs
            {
                IsRequest = isRequest
            });

    /// <summary>
    ///     Requests the homepage URL from the login server.
    /// </summary>
    public void RequestHomepage()
    {
        if (State != ConnectionState.Login)
            return;

        Client.Send(new HomepageRequestArgs());
    }

    /// <summary>
    ///     Requests tile data for the current map from the server.
    /// </summary>
    public void RequestMapData() => SendIfWorld(new MapDataRequestArgs());

    /// <summary>
    ///     Requests the full login notice (EULA) from the login server.
    /// </summary>
    public void RequestNotice()
    {
        if (State != ConnectionState.Login)
            return;

        Client.Send(new NoticeRequestArgs());
    }

    /// <summary>
    ///     Sends a refresh request (F5).
    /// </summary>
    public void RequestRefresh() => SendIfWorld(new RefreshRequestArgs());

    /// <summary>
    ///     Sends a self profile request.
    /// </summary>
    public void RequestSelfProfile() => SendIfWorld(new SelfProfileRequestArgs());

    /// <summary>
    ///     Requests the server table from the lobby.
    /// </summary>
    public void RequestServerTable()
    {
        if (State != ConnectionState.Lobby)
            return;

        Client.Send(
            new ServerTableRequestArgs
            {
                ServerTableRequestType = ServerTableRequestType.RequestTable
            });
    }

    /// <summary>
    ///     Sends a world list request.
    /// </summary>
    public void RequestWorldList() => SendIfWorld(new WorldListRequestArgs());

    /// <summary>
    ///     Selects a server from the server table by ID, triggering a redirect.
    /// </summary>
    /// <param name="serverId">The server ID from the server table.</param>
    public void SelectServer(byte serverId)
    {
        if (State != ConnectionState.Lobby)
            return;

        Client.Send(
            new ServerTableRequestArgs
            {
                ServerTableRequestType = ServerTableRequestType.ServerId,
                ServerId = serverId
            });
    }

    /// <summary>
    ///     Sends a poll vote to the server.
    /// </summary>
    /// <param name="pollId">The poll ID being voted on.</param>
    /// <param name="optionIndex">The zero-based index of the chosen option.</param>
    public void SendVote(byte pollId, byte optionIndex)
        => SendIfWorld(new VoteArgs { PollId = pollId, OptionIndex = optionIndex });

    /// <summary>
    ///     Tells the server which owned title to make active, via a user-option Set carrying the title index.
    /// </summary>
    public void SendSetActiveTitle(byte index)
        => SendIfWorld(new OptionToggleArgs { Action = UserOptionAction.Set, Option = UserOption.ActiveTitle, Value = index });

    /// <summary>
    ///     Adds a player to the ignore list.
    /// </summary>
    /// <param name="targetName">The name of the player to ignore.</param>
    public void SendAddIgnore(string targetName)
        => SendIfWorld(
            new IgnoreArgs
            {
                IgnoreType = IgnoreType.AddUser,
                TargetName = targetName
            });

    /// <summary>
    ///     Sends a begin chant packet to start spell casting.
    /// </summary>
    /// <param name="castLineCount">The number of chant lines for this spell.</param>
    public void SendBeginChant(byte castLineCount)
        => SendIfWorld(
            new BeginChantArgs
            {
                CastLineCount = castLineCount
            });

    /// <summary>
    ///     Sends a board/mail interaction (view board, read post, send mail, delete, etc.).
    /// </summary>
    /// <param name="requestType">The type of board interaction.</param>
    /// <param name="boardId">The board ID.</param>
    /// <param name="postId">The post ID for read/delete operations.</param>
    /// <param name="startPostId">The starting post ID for paginated listing.</param>
    /// <param name="controls">Board control flags (previous/next page availability).</param>
    /// <param name="to">The recipient name for mail.</param>
    /// <param name="subject">The post or mail subject.</param>
    /// <param name="message">The post or mail body text.</param>
    public void SendBoardInteraction(
        BoardRequestType requestType,
        ushort boardId = 0,
        short postId = 0,
        short startPostId = 0,
        BoardControls? controls = null,
        string? to = null,
        string? subject = null,
        string? message = null)
        => SendIfWorld(
            new BoardInteractionArgs
            {
                BoardRequestType = requestType,
                BoardId = boardId,
                PostId = postId,
                StartPostId = startPostId,
                Controls = controls,
                To = to,
                Subject = subject,
                Message = message
            });

    /// <summary>
    ///     Sends a chant line message.
    /// </summary>
    /// <param name="message">The chant text to display.</param>
    public void SendChant(string message)
        => SendIfWorld(
            new ChantArgs
            {
                ChantMessage = message
            });

    /// <summary>
    ///     Sends a CreateGroupbox request with recruitment configuration.
    /// </summary>
    /// <param name="playerName">The owner's (sender's) own character name. The protocol's
    /// TargetName field on CreateGroupbox is the sender's own name, not the groupbox title.</param>
    /// <param name="name">The group box name.</param>
    /// <param name="note">The recruitment note.</param>
    /// <param name="minLevel">Minimum level requirement.</param>
    /// <param name="maxLevel">Maximum level requirement.</param>
    /// <param name="maxWarriors">Maximum number of warriors.</param>
    /// <param name="maxWizards">Maximum number of wizards.</param>
    /// <param name="maxRogues">Maximum number of rogues.</param>
    /// <param name="maxPriests">Maximum number of priests.</param>
    /// <param name="maxMonks">Maximum number of monks.</param>
    public void SendCreateGroupBox(
        string playerName,
        string name,
        string note,
        byte minLevel,
        byte maxLevel,
        byte maxWarriors,
        byte maxWizards,
        byte maxRogues,
        byte maxPriests,
        byte maxMonks)
        => SendIfWorld(
            new GroupInviteArgs
            {
                ClientGroupSwitch = ClientGroupSwitch.CreateGroupbox,
                //TargetName in CreateGroupbox is the owner's (sender's) own name, not
                //the groupbox title. The title lives in GroupBoxInfo.Name.
                TargetName = playerName,
                GroupBoxInfo = new CreateGroupBoxInfo
                {
                    Name = name,
                    Note = note,
                    MinLevel = minLevel,
                    MaxLevel = maxLevel,
                    MaxWarriors = maxWarriors,
                    MaxWizards = maxWizards,
                    MaxRogues = maxRogues,
                    MaxPriests = maxPriests,
                    MaxMonks = maxMonks
                }
            });

    /// <summary>
    ///     Sends a dialog interaction response (Next, Close, option select, text input).
    /// </summary>
    /// <param name="entityType">The type of entity that owns the dialog.</param>
    /// <param name="entityId">The entity ID of the dialog owner.</param>
    /// <param name="pursuitId">The pursuit ID of the current dialog chain.</param>
    /// <param name="dialogId">The dialog ID being responded to.</param>
    /// <param name="argsType">The type of response arguments.</param>
    /// <param name="option">The selected option index, if applicable.</param>
    /// <param name="args">Additional string arguments (e.g. text input values).</param>
    public void SendDialogResponse(
        EntityType entityType,
        uint entityId,
        ushort pursuitId,
        ushort dialogId,
        DialogArgsType argsType = DialogArgsType.None,
        byte? option = null,
        List<string>? args = null)
        => SendIfWorld(
            new DialogInteractionArgs
            {
                EntityType = entityType,
                EntityId = entityId,
                PursuitId = pursuitId,
                DialogId = dialogId,
                DialogArgsType = argsType,
                Option = option,
                Args = args
            });

    /// <summary>
    ///     Sends the player's profile text to the server. The portrait is always sent empty: the server ignores
    ///     the picture in the login reply.
    /// </summary>
    /// <param name="portraitData">Always empty.</param>
    /// <param name="profileMessage">The profile text.</param>
    public void SendEditableProfile(byte[] portraitData, string profileMessage)
    {
        if (State != ConnectionState.World)
            return;

        SendIfWorld(
            new EditableProfileArgs
            {
                PortraitData = portraitData,
                ProfileMessage = profileMessage
            });
    }

    /// <summary>
    ///     Sends the player's portrait bytes to the server. Empty removes the portrait.
    /// </summary>
    /// <param name="picture">The raw PNG or JPEG portrait bytes.</param>
    public void SendPortraitSet(byte[] picture)
        => SendIfWorld(
            new PortraitSetArgs
            {
                Picture = picture
            });

    /// <summary>
    ///     Asks the server for one portrait picture by hash, for profile tooltips.
    /// </summary>
    /// <param name="hash">The 64-char hash of the portrait picture.</param>
    public void SendPortraitFetch(string hash)
        => SendIfWorld(
            new PortraitFetchArgs
            {
                Hash = hash
            });

    /// <summary>
    ///     Sends the portrait window canvas picture to make a Painted Portrait item. Refusals arrive as Whispers.
    /// </summary>
    /// <param name="picture">The raw PNG portrait bytes.</param>
    public void SendPaintedPortraitMake(byte[] picture)
        => SendIfWorld(
            new PaintedPortraitMakeArgs
            {
                Picture = picture
            });

    /// <summary>
    ///     Wears a Painted Portrait item by its unique id. The item is kept.
    /// </summary>
    /// <param name="uniqueId">The unique id of the Painted Portrait item.</param>
    public void SendPaintedPortraitSet(ulong uniqueId)
        => SendIfWorld(
            new PaintedPortraitSetArgs
            {
                UniqueId = uniqueId
            });

    /// <summary>
    ///     Sends an emote request (body animation 9-44).
    /// </summary>
    /// <param name="bodyAnimation">The emote body animation to play.</param>
    public void SendEmote(BodyAnimation bodyAnimation)
        => SendIfWorld(
            new EmoteArgs
            {
                BodyAnimation = bodyAnimation
            });

    /// <summary>
    ///     Sends an exchange interaction.
    /// </summary>
    /// <param name="type">The exchange action type.</param>
    /// <param name="otherId">The other player's entity ID.</param>
    /// <param name="sourceSlot">The inventory slot of the item being exchanged.</param>
    /// <param name="itemCount">The number of items to exchange (for stackable items).</param>
    /// <param name="goldAmount">The amount of gold to exchange.</param>
    public void SendExchangeInteraction(
        ExchangeRequestType type,
        uint otherId = 0,
        byte? sourceSlot = null,
        ushort? itemCount = null,
        int? goldAmount = null)
        => SendIfWorld(
            new ExchangeInteractionArgs
            {
                ExchangeRequestType = type,
                OtherPlayerId = otherId,
                SourceSlot = sourceSlot,
                ItemCount = itemCount,
                GoldAmount = goldAmount
            });

    /// <summary>
    ///     Sends a group invite or group management action.
    /// </summary>
    /// <param name="action">The group action to perform.</param>
    /// <param name="targetName">The target player name, if applicable.</param>
    public void SendGroupInvite(ClientGroupSwitch action, string? targetName = null)
        => SendIfWorld(
            new GroupInviteArgs
            {
                ClientGroupSwitch = action,
                TargetName = targetName ?? string.Empty
            });

    /// <summary>
    ///     Asks the server to move a raid member to another party. Raid leader only; the server checks.
    /// </summary>
    public void SendRaidMove(string memberName, byte party)
        => SendIfWorld(
            new GroupInviteArgs
            {
                ClientGroupSwitch = ClientGroupSwitch.MoveToParty,
                TargetName = memberName,
                Party = party
            });

    /// <summary>
    ///     Requests the current ignore list from the server.
    /// </summary>
    public void SendIgnoreRequest()
        => SendIfWorld(
            new IgnoreArgs
            {
                IgnoreType = IgnoreType.Request
            });

    /// <summary>
    ///     Sends a menu interaction response (pursuit selection).
    /// </summary>
    /// <param name="entityType">The type of entity that owns the menu.</param>
    /// <param name="entityId">The entity ID of the menu owner.</param>
    /// <param name="pursuitId">The selected pursuit ID.</param>
    /// <param name="slot">The selected slot index, if applicable.</param>
    /// <param name="args">Additional string arguments.</param>
    public void SendMenuResponse(
        EntityType entityType,
        uint entityId,
        ushort pursuitId,
        byte? slot = null,
        string[]? args = null)
        => SendIfWorld(
            new MenuInteractionArgs
            {
                EntityType = entityType,
                EntityId = entityId,
                PursuitId = pursuitId,
                Slot = slot,
                Args = args
            });

    /// <summary>
    ///     Sends a metadata request to the server (checksums or specific file data).
    /// </summary>
    /// <param name="requestType">The type of metadata request.</param>
    /// <param name="name">The metadata file name, for specific file requests.</param>
    public void SendMetaDataRequest(MetaDataRequestType requestType, string? name = null)
        => Client.Send(
            new MetaDataRequestArgs
            {
                MetaDataRequestType = requestType,
                Name = name
            });

    /// <summary>
    ///     Asks the server to send the full current user-option list. The server responds with the
    ///     <see cref="OnUserOptions" /> event.
    /// </summary>
    public void SendRequestUserOptions()
        => SendIfWorld(new OptionToggleArgs { Action = UserOptionAction.RequestAll });

    /// <summary>
    ///     Asks the server to set a user option to a specific value. This is the single mutation verb for user options.
    /// </summary>
    /// <param name="option">The user option to set.</param>
    /// <param name="value">The value to assign.</param>
    public void SendSetUserOption(UserOption option, bool value)
        => SendSetUserOption(option, (byte)(value ? 1 : 0));

    /// <summary>
    ///     Asks the server to set a non-boolean user option to a specific value (e.g. the chat filter mode
    ///     index on <c>UserOption.ChatFilterMode</c>). Same Set action; the meaning of <paramref name="value" />
    ///     is the option's own (ActiveTitle carries a title index the same way).
    /// </summary>
    /// <param name="option">The user option to set.</param>
    /// <param name="value">The value to assign.</param>
    public void SendSetUserOption(UserOption option, byte value)
        => SendIfWorld(new OptionToggleArgs { Action = UserOptionAction.Set, Option = option, Value = value });

    /// <summary>
    ///     Sends a market search request with the specified criteria.
    /// </summary>
    /// <param name="criteria">The search criteria.</param>
    public void SendMarketSearch(MarketSearchCriteria criteria)
        => SendIfWorld(new MarketInteractionArgs { Type = MarketInteractionType.Search, Criteria = criteria });

    /// <summary>
    ///     Requests a spin at whichever slot machine this character currently occupies.
    /// </summary>
    public void SendSlotSpin() => SendIfWorld(new SlotMachineInteractionArgs { Type = SlotInteractionType.Spin });

    /// <summary>
    ///     Tells the server this character is done with the slot machine they occupy.
    /// </summary>
    public void SendSlotClose() => SendIfWorld(new SlotMachineInteractionArgs { Type = SlotInteractionType.Close });

    /// <summary>
    ///     Requests a spin at whichever Gilded Spindle wheel this character currently occupies, at the given tier.
    /// </summary>
    /// <param name="stakeIndex">Index into the tier list the server sent in its Open display.</param>
    public void SendWheelSpin(byte stakeIndex)
        => SendIfWorld(new WheelInteractionArgs { Type = WheelInteractionType.Spin, StakeIndex = stakeIndex });

    /// <summary>
    ///     Tells the server this character is done with the wheel they occupy.
    /// </summary>
    public void SendWheelClose() => SendIfWorld(new WheelInteractionArgs { Type = WheelInteractionType.Close });


    /// <summary>
    ///     Tries to turn the lock of the chest this character is picking, with the pick at the given angle
    ///     (0 = left, 90 = up, 180 = right).
    /// </summary>
    public void SendLockpickTurn(byte pickDegrees)
        => SendIfWorld(new LockpickInteractionArgs { Type = LockpickInteractionType.Turn, PickDegrees = pickDegrees });

    /// <summary>
    ///     Tells the server this character closed the lockpick window.
    /// </summary>
    public void SendLockpickClose() => SendIfWorld(new LockpickInteractionArgs { Type = LockpickInteractionType.Close });

    /// <summary>
    ///     Tells the server which mount and cloak this character chose in the mount window.
    /// </summary>
    public void SendMountWindowChoose(byte mount, DisplayColor color)
        => SendIfWorld(new MountWindowChooseArgs { Mount = mount, Color = color });

    /// <summary>The player picked an effect in the effects window. Effect 0 clears the pick.</summary>
    public void SendEffectWindowChoose(EffectWindowKind kind, byte effect)
        => SendIfWorld(new EffectWindowChooseArgs { Kind = kind, Effect = effect });

    public void SendEffectWindowChoose(EffectWindowKind kind, byte effect, ChatBubbleLook? customLook)
        => SendIfWorld(new EffectWindowChooseArgs { Kind = kind, Effect = effect, CustomLook = customLook });

    /// <summary>Sends one guild hall editor action. The server checks and expands it.</summary>
    public void SendGuildHallEditor(GuildHallEditorArgs args) => SendIfWorld(args);

    public void SendHallBattleAction(HallBattleActionArgs args) => SendIfWorld(args);

    /// <summary>The player pressed and is holding the line.</summary>
    public void SendFishingHold() => SendIfWorld(new FishingInteractionArgs { Type = FishingInteractionType.Hold });

    /// <summary>The player let go of the line.</summary>
    public void SendFishingRelease() => SendIfWorld(new FishingInteractionArgs { Type = FishingInteractionType.Release });

    /// <summary>The player closed the fishing window.</summary>
    public void SendFishingClose() => SendIfWorld(new FishingInteractionArgs { Type = FishingInteractionType.Close });

    public void SendTurkeyShootAction(TurkeyShootActionArgs args) => SendIfWorld(args);
    public void SendBrassRingAction(BrassRingActionArgs args) => SendIfWorld(args);

    public void SendCannonFairAction(CannonFairActionArgs args) => SendIfWorld(args);

    /// <summary>Sends the carving grid. <paramref name="done" /> is true when the window is closing.</summary>
    public void SendPumpkinCarvingSave(byte[] grid, bool done)
        => SendIfWorld(
            new PumpkinCarvingSaveArgs
            {
                Grid = grid,
                Done = done
            });

    /// <summary>
    ///     Opens the quest log. The server answers with the list and keeps it current until Close.
    /// </summary>
    public void SendQuestLogOpen() => SendIfWorld(new QuestLogRequestArgs { Type = QuestLogRequestType.Open });

    /// <summary>
    ///     Tells the server the quest log closed, so it stops sending updates.
    /// </summary>
    public void SendQuestLogClose() => SendIfWorld(new QuestLogRequestArgs { Type = QuestLogRequestType.Close });

    /// <summary>
    ///     Gives up a quest. The server checks it is active and safe to abandon.
    /// </summary>
    public void SendQuestLogGiveUp(string questKey)
        => SendIfWorld(new QuestLogRequestArgs { Type = QuestLogRequestType.GiveUp, QuestKey = questKey });

    /// <summary>
    ///     Takes the given poker action at the table this character currently occupies.
    /// </summary>
    /// <param name="action">The <c>PokerAction</c> byte value being taken.</param>
    /// <remarks>
    ///     Betting is fixed-limit, so a bet or a raise carries no amount -- the street's size is the only size.
    /// </remarks>
    public void SendPokerAct(byte action)
        => SendIfWorld(
            new PokerTableInteractionArgs
            {
                Type = PokerInteractionType.Act,
                Action = action
            });

    /// <summary>
    ///     Tells the server this character is leaving the poker table they occupy.
    /// </summary>
    public void SendPokerLeave() => SendIfWorld(new PokerTableInteractionArgs { Type = PokerInteractionType.Leave });

    /// <summary>
    ///     Tells the server this character is sitting out of the current hand at the poker table they occupy.
    /// </summary>
    public void SendPokerSitOut() => SendIfWorld(new PokerTableInteractionArgs { Type = PokerInteractionType.SitOut });

    /// <summary>
    ///     Tells the server this character is sitting back in at the poker table they occupy.
    /// </summary>
    public void SendPokerSitIn() => SendIfWorld(new PokerTableInteractionArgs { Type = PokerInteractionType.SitIn });

    /// <summary>
    ///     Tells the server this character is done with the poker table they occupy.
    /// </summary>
    public void SendPokerClose() => SendIfWorld(new PokerTableInteractionArgs { Type = PokerInteractionType.Close });

    /// <summary>
    ///     Asks Josephine to apply the chosen look. Values only -- the server prices and validates everything.
    /// </summary>
    public void SendBeautyShopApply(Gender gender, ushort hairStyle, DisplayColor hairColor, BodyColor bodyColor, byte faceSprite)
        => SendIfWorld(
            new BeautyShopInteractionArgs
            {
                Type = BeautyShopInteractionType.Apply,
                Gender = gender,
                HairStyle = hairStyle,
                HairColor = hairColor,
                BodyColor = bodyColor,
                FaceSprite = faceSprite
            });

    /// <summary>
    ///     Tells the server the mirror was closed without applying.
    /// </summary>
    public void SendBeautyShopClose() => SendIfWorld(new BeautyShopInteractionArgs { Type = BeautyShopInteractionType.Close });

    /// <summary>
    ///     Asks the dye shop to dye the item in the given slot. Values only -- the server prices and validates everything.
    /// </summary>
    public void SendDyeShopApply(byte slot, ulong uniqueId, DisplayColor color)
        => SendIfWorld(
            new DyeShopInteractionArgs
            {
                Type = DyeShopInteractionType.Apply,
                Slot = slot,
                UniqueId = uniqueId,
                Color = color
            });

    /// <summary>
    ///     Tells the server the dye shop was closed without applying.
    /// </summary>
    public void SendDyeShopClose() => SendIfWorld(new DyeShopInteractionArgs { Type = DyeShopInteractionType.Close });


    /// <summary>Sends a filled-in bug report. When its picture length is above zero, the picture follows in parts.</summary>
    public void SendBugReportSubmit(BugReportInteractionArgs submit) => SendIfWorld(submit);

    /// <summary>Sends one piece of a bug report's picture.</summary>
    public void SendBugReportPicturePart(uint reportId, byte partIndex, byte[] data)
        => SendIfWorld(
            new BugReportInteractionArgs
            {
                Type = BugReportInteractionType.PicturePart,
                ReportId = reportId,
                PartIndex = partIndex,
                Data = data
            });

    /// <summary>Tells the server the report window was closed without sending, so it can drop the report.</summary>
    public void SendBugReportCancel(uint reportId)
        => SendIfWorld(
            new BugReportInteractionArgs
            {
                Type = BugReportInteractionType.Cancel,
                ReportId = reportId
            });

    /// <summary>Sends one Stage Lighting edit. The server checks the sender's role and every value.</summary>
    public void SendStageLightingInteraction(StageLightingInteractionArgs args) => SendIfWorld(args);


    /// <summary>Sends a save or submit from the guild cloak editor. The server checks the sender and the design.</summary>
    public void SendGuildCloakEditorInteraction(GuildCloakEditorInteractionArgs args) => SendIfWorld(args);

    /// <summary>Asks for one approved guild cloak design.</summary>
    public void SendGuildCloakDesignRequest(int designId) => SendIfWorld(new GuildCloakDesignRequestArgs { DesignId = designId });

    public void SendEmblemBookRequest() => SendIfWorld(new EmblemBookRequestArgs());

    public void SendEmblemChoice(string key) => SendIfWorld(new EmblemChoiceArgs { Key = key });

    /// <summary>Sends an admin's approve or reject. The server checks the sender is an admin.</summary>
    public void SendGuildCloakReviewInteraction(GuildCloakReviewInteractionArgs args) => SendIfWorld(args);

    public void SendTownImportBoardInteraction(TownImportBoardInteractionArgs args) => SendIfWorld(args);

    public void SendTownImportAdminInteraction(TownImportAdminInteractionArgs args) => SendIfWorld(args);

    public void SendTownBallotInteraction(TownBallotInteractionArgs args) => SendIfWorld(args);

    /// <summary>A host panel button. The server checks host rank and every rule again.</summary>
    public void SendArenaHostAction(ArenaHostActionArgs args) => SendIfWorld(args);

    /// <summary>A crafting window action. The server checks the station, the recipe and the bag again.</summary>
    public void SendCraftingAction(CraftingActionArgs args) => SendIfWorld(args);

    /// <summary>A commission board window action. The server checks the request, the role and every cap again.</summary>
    public void SendCommissionBoardAction(CommissionBoardActionArgs args) => SendIfWorld(args);

    /// <summary>A native Battleworld lobby action. The server rechecks identity, eligibility and freshness; Text may hold a password and is never logged.</summary>
    public void SendBattleworldAction(BattleworldActionArgs args) => SendIfWorld(args);

    /// <summary>A card binder window request. The server checks the player, the binder and every rule again.</summary>
    public void SendTcgCollectionAction(TcgCollectionActionArgs args) => SendIfWorld(args);

    /// <summary>A card match or challenge request. The server checks every rule again.</summary>
    public void SendTcgAction(TcgActionArgs args) => SendIfWorld(args);

    /// <summary>A stable window request. The server checks the player, every id, key, count and number again.</summary>
    public void SendTamerAction(TamerActionArgs args) => SendIfWorld(args);

    /// <summary>Sends a Mileth College window action. The server checks every rule again.</summary>
    public void SendCollegeAction(CollegeActionArgs args) => SendIfWorld(args);

    /// <summary>A town contest song entry, the mayor's pick, or an admin's decision.</summary>
    public void SendTownContestAction(TownContestActionArgs args) => SendIfWorld(args);

    /// <summary>Asks for one season of the Endless Tower leaderboard; season 0 is the current one.</summary>
    public void SendTowerLeaderboardRequest(TowerLeaderboardRequestArgs args) => SendIfWorld(args);

    /// <summary>Sends a save or submit from the guild emblem editor. The server checks the sender and the emblem.</summary>
    public void SendGuildEmblemEditorInteraction(GuildEmblemEditorInteractionArgs args) => SendIfWorld(args);

    /// <summary>Asks for one approved guild emblem.</summary>
    public void SendGuildEmblemDesignRequest(int designId) => SendIfWorld(new GuildEmblemDesignRequestArgs { DesignId = designId });

    /// <summary>
    ///     Sends a market buy request for a specific listing.
    /// </summary>
    /// <param name="listingId">The listing ID to buy.</param>
    /// <param name="quantity">The quantity to purchase.</param>
    public void SendMarketBuy(ulong listingId, int quantity)
        => SendIfWorld(new MarketInteractionArgs { Type = MarketInteractionType.Buy, ListingId = listingId, Amount = quantity });

    /// <summary>
    ///     Sends a market create listing request from an inventory slot.
    /// </summary>
    /// <param name="slot">The inventory slot of the item to list.</param>
    /// <param name="amount">The quantity to list.</param>
    public void SendMarketCreateListing(byte slot, int amount)
        => SendIfWorld(new MarketInteractionArgs { Type = MarketInteractionType.CreateListing, Slot = slot, Amount = amount });

    /// <summary>
    ///     Sends a market set price request for an existing listing.
    /// </summary>
    /// <param name="listingId">The listing ID to update.</param>
    /// <param name="unitPrice">The new per-unit price.</param>
    public void SendMarketSetPrice(ulong listingId, int unitPrice)
        => SendIfWorld(new MarketInteractionArgs { Type = MarketInteractionType.SetPrice, ListingId = listingId, UnitPrice = unitPrice });

    /// <summary>
    ///     Sends a market delist request to remove items from a listing.
    /// </summary>
    /// <param name="listingId">The listing ID to delist from.</param>
    /// <param name="amount">The quantity to delist.</param>
    public void SendMarketDelist(ulong listingId, int amount)
        => SendIfWorld(new MarketInteractionArgs { Type = MarketInteractionType.Delist, ListingId = listingId, Amount = amount });

    /// <summary>
    ///     Sends a request to add inventory items to an existing market listing of the player's (adopts its price).
    /// </summary>
    /// <param name="listingId">The target listing to add to.</param>
    /// <param name="slot">The inventory slot of the item to add.</param>
    /// <param name="amount">The quantity to add.</param>
    public void SendMarketAddToListing(ulong listingId, byte slot, int amount)
        => SendIfWorld(new MarketInteractionArgs { Type = MarketInteractionType.AddToListing, ListingId = listingId, Slot = slot, Amount = amount });

    /// <summary>
    ///     Sends a market collect gold request to claim pending payout.
    /// </summary>
    public void SendMarketCollectGold()
        => SendIfWorld(new MarketInteractionArgs { Type = MarketInteractionType.CollectGold });

    /// <summary>
    ///     Sends a market view-logs request to fetch the player's own completed-sale history.
    /// </summary>
    public void SendMarketViewLogs()
        => SendIfWorld(new MarketInteractionArgs { Type = MarketInteractionType.ViewLogs });

    /// <summary>
    ///     Requests one category's items.
    /// </summary>
    /// <remarks>
    ///     The server's open session supplies the bank and the filter it was built with.
    /// </remarks>
    /// <param name="categoryName">The category to open.</param>
    public void SendBankRequestCategory(string categoryName)
        => SendIfWorld(
            new BankInteractionArgs
            {
                Type = BankInteractionType.RequestCategory,
                CategoryName = categoryName
            });

    /// <summary>
    ///     Searches the whole bank. Returns a category list, never items.
    /// </summary>
    /// <param name="query">The search text. Empty means unfiltered.</param>
    public void SendBankSearch(string query)
        => SendIfWorld(new BankInteractionArgs { Type = BankInteractionType.Search, Query = query });

    /// <summary>
    ///     Withdraws an item by its display name — the bank's key.
    /// </summary>
    /// <param name="itemName">The display name of the banked item.</param>
    /// <param name="amount">The quantity to withdraw.</param>
    public void SendBankWithdrawItem(string itemName, int amount)
        => SendIfWorld(
            new BankInteractionArgs
            {
                Type = BankInteractionType.WithdrawItem,
                ItemName = itemName,
                Amount = amount
            });

    /// <summary>
    ///     Deposits an item from an inventory slot.
    /// </summary>
    /// <param name="slot">The inventory slot of the item to bank.</param>
    /// <param name="amount">The quantity to deposit.</param>
    public void SendBankDepositItem(byte slot, int amount)
        => SendIfWorld(
            new BankInteractionArgs
            {
                Type = BankInteractionType.DepositItem,
                Slot = slot,
                Amount = amount
            });

    /// <summary>
    ///     Withdraws gold from the bank.
    /// </summary>
    /// <param name="amount">The amount of gold to withdraw.</param>
    public void SendBankWithdrawGold(int amount)
        => SendIfWorld(new BankInteractionArgs { Type = BankInteractionType.WithdrawGold, Amount = amount });

    /// <summary>
    ///     Deposits gold into the bank.
    /// </summary>
    /// <param name="amount">The amount of gold to deposit.</param>
    public void SendBankDepositGold(int amount)
        => SendIfWorld(new BankInteractionArgs { Type = BankInteractionType.DepositGold, Amount = amount });

    /// <summary>
    ///     Tells the server the bank window closed, ending the session it holds.
    /// </summary>
    public void SendBankClose() => SendIfWorld(new BankInteractionArgs { Type = BankInteractionType.Close });

    /// <summary>
    ///     Sends a public (normal) chat message visible to nearby players.
    /// </summary>
    /// <param name="message">The chat message text.</param>
    public void SendPublicMessage(string message)
        => SendIfWorld(
            new PublicMessageArgs
            {
                Message = message,
                PublicMessageType = PublicMessageType.Normal
            });

    /// <summary>
    ///     Removes a player from the ignore list.
    /// </summary>
    /// <param name="targetName">The name of the player to un-ignore.</param>
    public void SendRemoveIgnore(string targetName)
        => SendIfWorld(
            new IgnoreArgs
            {
                IgnoreType = IgnoreType.RemoveUser,
                TargetName = targetName
            });

    /// <summary>
    ///     Sends notepad text for an editable notepad slot.
    /// </summary>
    /// <param name="slot">The notepad slot index.</param>
    /// <param name="message">The notepad text content.</param>
    public void SendSetNotepad(byte slot, string message)
        => SendIfWorld(
            new SetNotepadArgs
            {
                Slot = slot,
                Message = message
            });

    /// <summary>
    ///     Sends a shout message (! prefix) visible to all players on the map.
    /// </summary>
    /// <param name="message">The shout message text.</param>
    public void SendShout(string message)
        => SendIfWorld(
            new PublicMessageArgs
            {
                Message = message,
                PublicMessageType = PublicMessageType.Shout
            });

    /// <summary>
    ///     Sends a social status change to the server.
    /// </summary>
    /// <param name="status">The new social status.</param>
    public void SendSocialStatus(SocialStatus status)
        => SendIfWorld(
            new SocialStatusArgs
            {
                SocialStatus = status
            });

    /// <summary>
    ///     Sends a whisper to a specific player.
    /// </summary>
    /// <param name="targetName">The recipient player name.</param>
    /// <param name="message">The whisper message text.</param>
    public void SendWhisper(string targetName, string message)
        => SendIfWorld(
            new WhisperArgs
            {
                TargetName = targetName,
                Message = message
            });

    /// <summary>
    ///     Sends a spacebar (assail) request.
    /// </summary>
    public void Spacebar() => SendIfWorld(new SpacebarArgs());

    /// <summary>
    ///     Fired when the connection state changes. Args: (oldState, newState).
    /// </summary>
    public event ConnectionStateChangedHandler? StateChanged;

    /// <summary>
    ///     Sends a swap slot request between two panel positions.
    /// </summary>
    /// <param name="panelType">The panel type (inventory, skill, or spell).</param>
    /// <param name="slot1">The first slot position.</param>
    /// <param name="slot2">The second slot position.</param>
    public void SwapSlot(PanelType panelType, byte slot1, byte slot2)
        => SendIfWorld(
            new SwapSlotArgs
            {
                PanelType = panelType,
                Slot1 = slot1,
                Slot2 = slot2
            });

    /// <summary>
    ///     Toggles group membership (join/leave the current group).
    /// </summary>
    public void ToggleGroup() => SendIfWorld(new ToggleGroupArgs());

    /// <summary>
    ///     Sends a turn request to face the specified direction.
    /// </summary>
    /// <param name="direction">The direction to face.</param>
    public void Turn(Direction direction)
        => SendIfWorld(
            new TurnArgs
            {
                Direction = direction
            });

    /// <summary>
    ///     Answers a song call. Notes not entered are sent as 0.
    /// </summary>
    public void SendSongAnswer(
        ushort callId,
        byte note1,
        byte note2,
        byte note3,
        byte note4)
        => SendIfWorld(
            new SongAnswerArgs
            {
                CallId = callId,
                Note1 = note1,
                Note2 = note2,
                Note3 = note3,
                Note4 = note4
            });

    /// <summary>
    ///     Sends an unequip request for the specified equipment slot.
    /// </summary>
    /// <param name="slot">The equipment slot to unequip.</param>
    public void Unequip(EquipmentSlot slot)
        => SendIfWorld(
            new UnequipArgs
            {
                EquipmentSlot = slot
            });

    /// <summary>
    ///     Sends an item use request (equip, consume).
    /// </summary>
    /// <param name="slot">The inventory slot of the item to use.</param>
    public void UseItem(byte slot)
        => SendIfWorld(
            new ItemUseArgs
            {
                SourceSlot = slot
            });

    /// <summary>
    ///     Sends a skill use request.
    /// </summary>
    /// <param name="slot">The skill book slot to use.</param>
    public void UseSkill(byte slot)
        => SendIfWorld(
            new SkillUseArgs
            {
                SourceSlot = slot
            });

    /// <summary>
    ///     Sends a spell use request.
    /// </summary>
    /// <param name="slot">The spell book slot to use.</param>
    /// <param name="argsData">Optional targeting data for targeted spells.</param>
    public void UseSpell(byte slot, byte[]? argsData = null)
        => SendIfWorld(
            new SpellUseArgs
            {
                SourceSlot = slot,
                ArgsData = argsData ?? []
            });

    /// <summary>
    ///     Sends a targeted spell cast at a specific entity and position.
    /// </summary>
    /// <param name="slot">The spell book slot to use.</param>
    /// <param name="targetId">The target entity ID.</param>
    /// <param name="targetX">The target tile X coordinate.</param>
    /// <param name="targetY">The target tile Y coordinate.</param>
    public void UseSpellOnTarget(
        byte slot,
        uint targetId,
        int targetX,
        int targetY)
    {
        var argsData = new byte[8];
        argsData[0] = (byte)(targetId >> 24);
        argsData[1] = (byte)(targetId >> 16);
        argsData[2] = (byte)(targetId >> 8);
        argsData[3] = (byte)targetId;
        argsData[4] = (byte)(targetX >> 8);
        argsData[5] = (byte)targetX;
        argsData[6] = (byte)(targetY >> 8);
        argsData[7] = (byte)targetY;

        UseSpell(slot, argsData);
    }

    /// <summary>
    ///     Sends a walk request in the specified direction.
    /// </summary>
    /// <param name="direction">The direction to walk.</param>
    public void Walk(Direction direction)
    {
        if (State != ConnectionState.World)
            return;

        Client.Send(
            new ClientWalkArgs
            {
                Direction = direction,
                StepCount = WalkStepCount++
            });
    }

    #region Private
    private ushort LobbyClientVersion;
    private bool PendingLobbyVersion;
    private ConnectionState PendingTargetState;
    private byte WalkStepCount;

    private void IndexHandlers()
    {
        //lobby
        PacketHandlers[(byte)ServerOpCode.AcceptConnection] = HandleAcceptConnection;
        PacketHandlers[(byte)ServerOpCode.ConnectionInfo] = HandleConnectionInfo;
        PacketHandlers[(byte)ServerOpCode.ServerTableResponse] = HandleServerTableResponse;
        PacketHandlers[(byte)ServerOpCode.Redirect] = HandleRedirect;

        //login
        PacketHandlers[(byte)ServerOpCode.LoginMessage] = HandleLoginMessage;
        PacketHandlers[(byte)ServerOpCode.LoginNotice] = HandleLoginNotice;
        PacketHandlers[(byte)ServerOpCode.LoginControl] = HandleLoginControl;

        //world entry
        PacketHandlers[(byte)ServerOpCode.UserId] = HandleUserId;
        PacketHandlers[(byte)ServerOpCode.MapInfo] = HandleMapInfo;
        PacketHandlers[(byte)ServerOpCode.MapData] = HandleMapData;
        PacketHandlers[(byte)ServerOpCode.MapLoadComplete] = HandleMapLoadComplete;
        PacketHandlers[(byte)ServerOpCode.MapChangeComplete] = HandleMapChangeComplete;
        PacketHandlers[(byte)ServerOpCode.Location] = HandleLocation;
        PacketHandlers[(byte)ServerOpCode.Attributes] = HandleAttributes;
        PacketHandlers[(byte)ServerOpCode.DisplayVisibleEntities] = HandleDisplayVisibleEntities;
        PacketHandlers[(byte)ServerOpCode.SetEntityTint] = HandleSetEntityTint;
        PacketHandlers[(byte)ServerOpCode.SetEntitySpeed] = HandleSetEntitySpeed;
        PacketHandlers[(byte)ServerOpCode.SetEntityBarrier] = HandleSetEntityBarrier;
        PacketHandlers[(byte)ServerOpCode.SetSongState] = HandleSetSongState;
        PacketHandlers[(byte)ServerOpCode.SetIchorState] = HandleSetIchorState;
        PacketHandlers[(byte)ServerOpCode.SetRageState] = HandleSetRageState;
        PacketHandlers[(byte)ServerOpCode.SetValorState] = HandleSetValorState;
        PacketHandlers[(byte)ServerOpCode.SetMaliceState] = HandleSetMaliceState;
        PacketHandlers[(byte)ServerOpCode.SetOxygenState] = HandleSetOxygenState;
        PacketHandlers[(byte)ServerOpCode.SetBindState] = HandleSetBindState;
        PacketHandlers[(byte)ServerOpCode.SetMapEffects] = HandleSetMapEffects;
        PacketHandlers[(byte)ServerOpCode.SetSpellTargetFilter] = HandleSetSpellTargetFilter;
        PacketHandlers[(byte)ServerOpCode.SetGroupState] = HandleSetGroupState;
        PacketHandlers[(byte)ServerOpCode.SetGroupPositions] = HandleSetGroupPositions;
        PacketHandlers[(byte)ServerOpCode.SongCall] = HandleSongCall;
        PacketHandlers[(byte)ServerOpCode.UserOptions] = HandleUserOptions;
        PacketHandlers[(byte)ServerOpCode.MarketDisplay] = HandleMarketDisplay;
        PacketHandlers[(byte)ServerOpCode.BankDisplay] = HandleBankDisplay;
        PacketHandlers[(byte)ServerOpCode.SlotMachineDisplay] = HandleSlotMachineDisplay;
        PacketHandlers[(byte)ServerOpCode.WheelDisplay] = HandleWheelDisplay;
        PacketHandlers[(byte)ServerOpCode.LockpickDisplay] = HandleLockpickDisplay;
        PacketHandlers[(byte)ServerOpCode.MountWindowDisplay] = HandleMountWindowDisplay;
        PacketHandlers[(byte)ServerOpCode.EffectWindowDisplay] = HandleEffectWindowDisplay;
        PacketHandlers[(byte)ServerOpCode.CranePrizeReveal] = HandleCranePrizeReveal;
        PacketHandlers[(byte)ServerOpCode.HeldPlushLook] = HandleHeldPlushLook;
        PacketHandlers[(byte)ServerOpCode.CraneControls] = HandleCraneControls;
        PacketHandlers[(byte)ServerOpCode.GuildHallEditorDisplay] = HandleGuildHallEditorDisplay;
        PacketHandlers[(byte)ServerOpCode.HallBattleDisplay] = HandleHallBattleDisplay;
        PacketHandlers[(byte)ServerOpCode.BattleworldDisplay] = HandleBattleworldDisplay;
        PacketHandlers[(byte)ServerOpCode.ZoneDisplay] = HandleZoneDisplay;
        PacketHandlers[(byte)ServerOpCode.FishingDisplay] = HandleFishingDisplay;
        PacketHandlers[(byte)ServerOpCode.CarvingRubbingDisplay] = HandleCarvingRubbingDisplay;
        PacketHandlers[(byte)ServerOpCode.TurkeyShootDisplay] = HandleTurkeyShootDisplay;
        PacketHandlers[(byte)ServerOpCode.BrassRingDisplay] = HandleBrassRingDisplay;
        PacketHandlers[(byte)ServerOpCode.CannonFairDisplay] = HandleCannonFairDisplay;
        PacketHandlers[(byte)ServerOpCode.PumpkinCarvingDisplay] = HandlePumpkinCarvingDisplay;
        PacketHandlers[(byte)ServerOpCode.PumpkinLook] = HandlePumpkinLook;
        PacketHandlers[(byte)ServerOpCode.EntityLantern] = HandleEntityLantern;
        PacketHandlers[(byte)ServerOpCode.QuestLogDisplay] = HandleQuestLogDisplay;
        PacketHandlers[(byte)ServerOpCode.HotkeyHelpOpen] = HandleHotkeyHelpOpen;
        PacketHandlers[(byte)ServerOpCode.PokerTableDisplay] = HandlePokerTableDisplay;
        PacketHandlers[(byte)ServerOpCode.BeautyShopDisplay] = HandleBeautyShopDisplay;
        PacketHandlers[(byte)ServerOpCode.DyeShopDisplay] = HandleDyeShopDisplay;
        PacketHandlers[(byte)ServerOpCode.FittingRoomDisplay] = HandleFittingRoomDisplay;
        PacketHandlers[(byte)ServerOpCode.BugReportOpen] = HandleBugReportOpen;
        PacketHandlers[(byte)ServerOpCode.StageLightingState] = HandleStageLightingState;
        PacketHandlers[(byte)ServerOpCode.CinemaState] = HandleCinemaState;
        PacketHandlers[(byte)ServerOpCode.MirrorLayout] = HandleMirrorLayout;
        PacketHandlers[(byte)ServerOpCode.TumbleTowerState] = HandleTumbleTowerState;
        PacketHandlers[(byte)ServerOpCode.DrownedCausewayState] = HandleDrownedCausewayState;
        PacketHandlers[(byte)ServerOpCode.GlassWayState] = HandleGlassWayState;
        PacketHandlers[(byte)ServerOpCode.EntityLook] = HandleEntityLook;
        PacketHandlers[(byte)ServerOpCode.KartTrackLayout] = HandleKartTrackLayout;
        PacketHandlers[(byte)ServerOpCode.KartSnapshot] = HandleKartSnapshot;
        PacketHandlers[(byte)ServerOpCode.KartRaceEvent] = HandleKartRaceEvent;
        PacketHandlers[(byte)ServerOpCode.MirrorDouble] = HandleMirrorDouble;
        PacketHandlers[(byte)ServerOpCode.StageLightingBoard] = HandleStageLightingBoard;
        PacketHandlers[(byte)ServerOpCode.GuildCloakEditor] = HandleGuildCloakEditor;
        PacketHandlers[(byte)ServerOpCode.GuildCloakLook] = HandleGuildCloakLook;
        PacketHandlers[(byte)ServerOpCode.GuildCloakDesign] = HandleGuildCloakDesign;
        PacketHandlers[(byte)ServerOpCode.EmblemBook] = HandleEmblemBook;
        PacketHandlers[(byte)ServerOpCode.GuildCloakReviewList] = HandleGuildCloakReviewList;
        PacketHandlers[(byte)ServerOpCode.TownImportBoard] = HandleTownImportBoard;
        PacketHandlers[(byte)ServerOpCode.TownImportAdmin] = HandleTownImportAdmin;
        PacketHandlers[(byte)ServerOpCode.TownBallot] = HandleTownBallot;
        PacketHandlers[(byte)ServerOpCode.ArenaHostDisplay] = HandleArenaHostDisplay;
        PacketHandlers[(byte)ServerOpCode.CraftingDisplay] = HandleCraftingDisplay;
        PacketHandlers[(byte)ServerOpCode.CommissionBoardDisplay] = HandleCommissionBoardDisplay;
        PacketHandlers[(byte)ServerOpCode.TcgCollectionDisplay] = HandleTcgCollectionDisplay;
        PacketHandlers[(byte)ServerOpCode.TcgRankedDisplay] = HandleTcgRankedDisplay;
        PacketHandlers[(byte)ServerOpCode.TcgDisplay] = HandleTcgDisplay;
        PacketHandlers[(byte)ServerOpCode.TamerDisplay] = HandleTamerDisplay;
        PacketHandlers[(byte)ServerOpCode.TamerBattleDisplay] = HandleTamerBattleDisplay;
        PacketHandlers[(byte)ServerOpCode.TowerLeaderboard] = HandleTowerLeaderboard;
        PacketHandlers[(byte)ServerOpCode.CollegeDisplay] = HandleCollegeDisplay;
        PacketHandlers[(byte)ServerOpCode.TownContestDisplay] = HandleTownContestDisplay;
        PacketHandlers[(byte)ServerOpCode.TownBannerPosts] = HandleTownBannerPosts;
        PacketHandlers[(byte)ServerOpCode.LearnAbilityDisplay] = HandleLearnAbilityDisplay;
        PacketHandlers[(byte)ServerOpCode.GuildEmblemEditor] = HandleGuildEmblemEditor;
        PacketHandlers[(byte)ServerOpCode.GuildEmblemDesign] = HandleGuildEmblemDesign;
        PacketHandlers[(byte)ServerOpCode.DisplayAisling] = HandleDisplayAisling;

        //world entities
        PacketHandlers[(byte)ServerOpCode.RemoveEntity] = HandleRemoveEntity;
        PacketHandlers[(byte)ServerOpCode.CreatureWalk] = HandleCreatureWalk;
        PacketHandlers[(byte)ServerOpCode.ClientWalkResponse] = HandleClientWalkResponse;
        PacketHandlers[(byte)ServerOpCode.WalkReject] = HandleWalkReject;
        PacketHandlers[(byte)ServerOpCode.CreatureTurn] = HandleCreatureTurn;

        //chat / messages
        PacketHandlers[(byte)ServerOpCode.ServerMessage] = HandleServerMessage;
        PacketHandlers[(byte)ServerOpCode.DisplayPublicMessage] = HandleDisplayPublicMessage;
        PacketHandlers[(byte)ServerOpCode.ChatTranslation] = HandleChatTranslation;

        //inventory
        PacketHandlers[(byte)ServerOpCode.AddItemToPane] = HandleAddItemToPane;
        PacketHandlers[(byte)ServerOpCode.RemoveItemFromPane] = HandleRemoveItemFromPane;

        //skills / spells
        PacketHandlers[(byte)ServerOpCode.AddSkillToPane] = HandleAddSkillToPane;
        PacketHandlers[(byte)ServerOpCode.RemoveSkillFromPane] = HandleRemoveSkillFromPane;
        PacketHandlers[(byte)ServerOpCode.AddSpellToPane] = HandleAddSpellToPane;
        PacketHandlers[(byte)ServerOpCode.RemoveSpellFromPane] = HandleRemoveSpellFromPane;

        //equipment
        PacketHandlers[(byte)ServerOpCode.Equipment] = HandleEquipment;
        PacketHandlers[(byte)ServerOpCode.DisplayUnequip] = HandleDisplayUnequip;

        //visual / audio
        PacketHandlers[(byte)ServerOpCode.HealthBar] = HandleHealthBar;
        PacketHandlers[(byte)ServerOpCode.Sound] = HandleSound;
        PacketHandlers[(byte)ServerOpCode.BodyAnimation] = HandleBodyAnimation;
        PacketHandlers[(byte)ServerOpCode.EmoteUnlocks] = HandleEmoteUnlocks;
        PacketHandlers[(byte)ServerOpCode.Animation] = HandleAnimation;
        PacketHandlers[(byte)ServerOpCode.Cooldown] = HandleCooldown;
        PacketHandlers[(byte)ServerOpCode.Effect] = HandleEffect;

        //world state
        PacketHandlers[(byte)ServerOpCode.LightLevel] = HandleLightLevel;
        PacketHandlers[(byte)ServerOpCode.Door] = HandleDoor;
        PacketHandlers[(byte)ServerOpCode.RefreshResponse] = HandleRefreshResponse;
        PacketHandlers[(byte)ServerOpCode.MapChangePending] = HandleMapChangePending;

        //npc interaction
        PacketHandlers[(byte)ServerOpCode.DisplayMenu] = HandleDisplayMenu;
        PacketHandlers[(byte)ServerOpCode.DisplayDialog] = HandleDisplayDialog;
        PacketHandlers[(byte)ServerOpCode.DisplayBoard] = HandleDisplayBoard;
        PacketHandlers[(byte)ServerOpCode.DisplayExchange] = HandleDisplayExchange;
        PacketHandlers[(byte)ServerOpCode.DisplayGroupInvite] = HandleDisplayGroupInvite;

        //profiles / lists
        PacketHandlers[(byte)ServerOpCode.EditableProfileRequest] = HandleEditableProfileRequest;
        PacketHandlers[(byte)ServerOpCode.SelfProfile] = HandleSelfProfile;
        PacketHandlers[(byte)ServerOpCode.OtherProfile] = HandleOtherProfile;
        PacketHandlers[(byte)ServerOpCode.PortraitPicture] = HandlePortraitPicture;
        PacketHandlers[(byte)ServerOpCode.PaintedPortraitDisplay] = HandlePaintedPortraitDisplay;
        PacketHandlers[(byte)ServerOpCode.WorldList] = HandleWorldList;
        PacketHandlers[(byte)ServerOpCode.WorldMap] = HandleWorldMap;

        //notepads
        PacketHandlers[(byte)ServerOpCode.DisplayEditableNotepad] = HandleDisplayEditableNotepad;
        PacketHandlers[(byte)ServerOpCode.DisplayReadonlyNotepad] = HandleDisplayReadonlyNotepad;

        //misc
        PacketHandlers[(byte)ServerOpCode.ExitResponse] = HandleExitResponse;
        PacketHandlers[(byte)ServerOpCode.ForceClientPacket] = HandleForceClientPacket;
        PacketHandlers[(byte)ServerOpCode.CancelCasting] = HandleCancelCasting;
        PacketHandlers[(byte)ServerOpCode.MetaData] = HandleMetaData;

        //poll
        PacketHandlers[(byte)ServerOpCode.Poll] = HandlePoll;
    }

    private void HandlePacket(ServerPacket pkt)
    {
        var handler = PacketHandlers[pkt.OpCode];
        handler?.Invoke(pkt);
    }

    /// <summary>
    ///     Marks a tamer packet that failed to decode: the server speaks a newer tamer protocol than this client. Only
    ///     decode failures throw this; a subscriber throwing after a successful decode leaves it unwrapped so the
    ///     out-of-date warning stays silent.
    /// </summary>
    private sealed class TamerDecodeException(byte opCode, Exception inner)
        : Exception($"Tamer packet {(ServerOpCode)opCode} failed to decode.", inner);

    /// <summary>
    ///     Warns once per login that the server speaks a newer tamer protocol. Runs after the packet loop so a
    ///     throwing subscriber cannot skip the rest of a batch. The flag sets only when at least one subscriber is
    ///     told: with nobody listening the next failure still warns.
    /// </summary>
    private void WarnOnceForTamerVersionSkew()
    {
        if (TamerClientOutOfDateWarned)
            return;

        var handler = OnTamerClientOutOfDate;

        if (handler is null)
            return;

        //one throwing subscriber must not stop the rest of the list
        foreach (TamerClientOutOfDateHandler single in handler.GetInvocationList())
        {
            try
            {
                single();
            } catch (Exception ex)
            {
                Debug.WriteLine($"[ConnectionManager] OnTamerClientOutOfDate skipped: {ex.Message}");
            }
        }

        TamerClientOutOfDateWarned = true;
    }

    private void HandleAcceptConnection(ServerPacket _)
    {
        if (PendingLobbyVersion)
        {
            //lobby handshake — send version packet
            PendingLobbyVersion = false;
            State = PendingTargetState;

            Client.Send(
                new VersionArgs
                {
                    Version = LobbyClientVersion
                });
        }

        //redirected connections send clientredirected in followredirectasync
        //immediately after connecting, without waiting for acceptconnection.
    }

    private void HandleConnectionInfo(ServerPacket pkt)
    {
        var args = Client.Deserialize<ConnectionInfoArgs>(in pkt);

        //lobby always uses empty keysaltseed (crypto falls back to "default")
        //must explicitly pass keysaltseed to avoid binding to the 2-arg constructor
        //crypto(byte seed, string keysaltseed) which generates a random key
        Client.Crypto = new Crypto(args.Seed, args.Key, null);

        //crypto is now configured — safe to request the server table
        if (State == ConnectionState.Lobby)
            RequestServerTable();
    }

    private void HandleServerTableResponse(ServerPacket pkt)
    {
        var args = Client.Deserialize<ServerTableResponseArgs>(in pkt);
        var serverTableData = ServerTableData.Parse(args.ServerTable);
        OnServerTableReceived?.Invoke(serverTableData);
    }

    /// <summary>Only the exact default redirect name returns a world session to login.</summary>
    public static ConnectionState RedirectTarget(ConnectionState source, string name)
        => source switch
        {
            ConnectionState.Login => ConnectionState.World,
            ConnectionState.World when name != "Login" => ConnectionState.World,
            _ => ConnectionState.Login
        };

    private void HandleRedirect(ServerPacket pkt)
    {
        var args = Client.Deserialize<RedirectArgs>(in pkt);

        //The receive loop can see EOF before the game thread drains the final redirect.
        var source = State == ConnectionState.Disconnected ? PendingTargetState : State;
        var targetState = RedirectTarget(source, args.Name);
        WorldTransfer = source == ConnectionState.World && targetState == ConnectionState.World;

        if (source == ConnectionState.Login)
            HomeWorld = args.EndPoint;

        IsVisiting = WorldTransfer && Visiting(HomeWorld, args.EndPoint);
        PendingRedirect = new RedirectInfo(
            args.EndPoint,
            args.Seed,
            args.Key,
            args.Name,
            args.Id,
            targetState);

        //begin teardown immediately — the redirect will be followed from the game loop
        //once the old connection is fully dead.
        try
        {
            OnRedirectReceived?.Invoke(PendingRedirect.Value);
        } finally
        {
            Client.Disconnect();
        }
    }

    private void HandleLoginMessage(ServerPacket pkt)
    {
        var args = Client.Deserialize<LoginMessageArgs>(in pkt);
        OnLoginMessage?.Invoke(args);
    }

    private void HandleLoginNotice(ServerPacket pkt)
    {
        var args = Client.Deserialize<LoginNoticeArgs>(in pkt);
        OnLoginNotice?.Invoke(args);
    }

    private void HandleLoginControl(ServerPacket pkt)
    {
        var args = Client.Deserialize<LoginControlArgs>(in pkt);
        OnLoginControl?.Invoke(args);
    }

    private void HandleUserId(ServerPacket pkt)
    {
        var args = Client.Deserialize<UserIdArgs>(in pkt);
        AislingId = args.Id;
        OnUserId?.Invoke(args.Id, args.BaseClass);
        EntryState |= WorldEntryState.UserId;
        EntryProgress?.Invoke();
        CheckWorldEntryComplete();
    }

    private void HandleMapInfo(ServerPacket pkt)
    {
        var args = Client.Deserialize<MapInfoArgs>(in pkt);
        MapInfo = args;
        EntryState |= WorldEntryState.MapInfo;
        EntryProgress?.Invoke();
        OnMapInfo?.Invoke(args);
    }

    private void HandleMapData(ServerPacket pkt)
    {
        var args = Client.Deserialize<MapDataArgs>(in pkt);
        EntryProgress?.Invoke();
        OnMapData?.Invoke(args);
    }

    private void HandleMapLoadComplete(ServerPacket _)
    {
        EntryState |= WorldEntryState.MapLoaded;
        EntryProgress?.Invoke();
        OnMapLoadComplete?.Invoke();
        CheckWorldEntryComplete();
    }

    private void HandleMapChangeComplete(ServerPacket _)
    {
        EntryState |= WorldEntryState.MapChangeComplete;
        EntryProgress?.Invoke();
        CheckWorldEntryComplete();
    }

    private void HandleLocation(ServerPacket pkt)
    {
        var args = Client.Deserialize<LocationArgs>(in pkt);
        PlayerX = args.X;
        PlayerY = args.Y;
        EntryState |= WorldEntryState.Location;
        EntryProgress?.Invoke();
        OnLocationChanged?.Invoke(args.X, args.Y);
        CheckWorldEntryComplete();
    }

    private void HandleAttributes(ServerPacket pkt)
    {
        var args = Client.Deserialize<AttributesArgs>(in pkt);

        //merge partial updates with previously stored attributes so consumers always get a complete picture
        if (Attributes is not null)
            args = MergeAttributes(Attributes, args);

        Attributes = args;
        EntryState |= WorldEntryState.Attributes;
        EntryProgress?.Invoke();
        OnAttributes?.Invoke(args);
        CheckWorldEntryComplete();
    }

    private static AttributesArgs MergeAttributes(AttributesArgs previous, AttributesArgs incoming)
    {
        var flags = incoming.StatUpdateType;

        //start from previous complete state, then overlay the incoming partial fields
        var merged = previous with
        {
            StatUpdateType = flags
        };

        if (flags.HasFlag(StatUpdateType.Primary))
            merged = merged with
            {
                Level = incoming.Level,
                Ability = incoming.Ability,
                MaximumHp = incoming.MaximumHp,
                MaximumMp = incoming.MaximumMp,
                Str = incoming.Str,
                Int = incoming.Int,
                Wis = incoming.Wis,
                Con = incoming.Con,
                Dex = incoming.Dex,
                UnspentPoints = incoming.UnspentPoints,
                MaxWeight = incoming.MaxWeight,
                CurrentWeight = incoming.CurrentWeight
            };

        if (flags.HasFlag(StatUpdateType.Vitality))
            merged = merged with
            {
                CurrentHp = incoming.CurrentHp,
                CurrentMp = incoming.CurrentMp
            };

        if (flags.HasFlag(StatUpdateType.ExpGold))
            merged = merged with
            {
                TotalExp = incoming.TotalExp,
                ToNextLevel = incoming.ToNextLevel,
                TotalAbility = incoming.TotalAbility,
                ToNextAbility = incoming.ToNextAbility,
                GamePoints = incoming.GamePoints,
                Gold = incoming.Gold
            };

        if (flags.HasFlag(StatUpdateType.Secondary))
            merged = merged with
            {
                Blind = incoming.Blind,
                HasUnreadMail = incoming.HasUnreadMail,
                OffenseElement = incoming.OffenseElement,
                DefenseElement = incoming.DefenseElement,
                MagicResistance = incoming.MagicResistance,
                Ac = incoming.Ac,
                Dmg = incoming.Dmg,
                Hit = incoming.Hit
            };

        if (flags.HasFlag(StatUpdateType.GameMasterA))
            merged = merged with
            {
                IsAdmin = incoming.IsAdmin
            };

        return merged;
    }

    private void HandleDisplayVisibleEntities(ServerPacket pkt)
    {
        var args = Client.Deserialize<DisplayVisibleEntitiesArgs>(in pkt);
        OnDisplayVisibleEntities?.Invoke(args);
    }

    private void HandleSetEntityTint(ServerPacket pkt)
    {
        var args = Client.Deserialize<SetEntityTintArgs>(in pkt);
        OnSetEntityTint?.Invoke(args);
    }

    private void HandleSetEntitySpeed(ServerPacket pkt)
    {
        var args = Client.Deserialize<SetEntitySpeedArgs>(in pkt);
        OnSetEntitySpeed?.Invoke(args);
    }

    private void HandleSetEntityBarrier(ServerPacket pkt)
    {
        var args = Client.Deserialize<SetEntityBarrierArgs>(in pkt);
        OnSetEntityBarrier?.Invoke(args);
    }

    private void HandleSetSongState(ServerPacket pkt)
    {
        var args = Client.Deserialize<SetSongStateArgs>(in pkt);
        OnSetSongState?.Invoke(args);
    }

    private void HandleSetIchorState(ServerPacket pkt)
    {
        var args = Client.Deserialize<SetIchorStateArgs>(in pkt);
        OnSetIchorState?.Invoke(args);
    }

    private void HandleSetRageState(ServerPacket pkt)
    {
        var args = Client.Deserialize<SetRageStateArgs>(in pkt);
        OnSetRageState?.Invoke(args);
    }

    private void HandleSetValorState(ServerPacket pkt)
    {
        var args = Client.Deserialize<SetValorStateArgs>(in pkt);
        OnSetValorState?.Invoke(args);
    }

    private void HandleSetMaliceState(ServerPacket pkt)
    {
        var args = Client.Deserialize<SetMaliceStateArgs>(in pkt);
        OnSetMaliceState?.Invoke(args);
    }

    private void HandleSetOxygenState(ServerPacket pkt)
    {
        var args = Client.Deserialize<SetOxygenStateArgs>(in pkt);
        OnSetOxygenState?.Invoke(args);
    }

    private void HandleSetBindState(ServerPacket pkt)
    {
        SetBindStateArgs args;

        try
        {
            args = Client.Deserialize<SetBindStateArgs>(in pkt);
        } catch (Exception ex)
        {
            throw new TamerDecodeException(pkt.OpCode, ex);
        }

        OnSetBindState?.Invoke(args);
    }

    private void HandleSetMapEffects(ServerPacket pkt)
    {
        var args = Client.Deserialize<SetMapEffectsArgs>(in pkt);
        OnSetMapEffects?.Invoke(args);
    }

    private void HandleSetSpellTargetFilter(ServerPacket pkt)
    {
        var args = Client.Deserialize<SetSpellTargetFilterArgs>(in pkt);
        OnSetSpellTargetFilter?.Invoke(args);
    }

    private void HandleSetGroupState(ServerPacket pkt)
    {
        var args = Client.Deserialize<SetGroupStateArgs>(in pkt);
        OnSetGroupState?.Invoke(args);
    }

    private void HandleSetGroupPositions(ServerPacket pkt)
    {
        var args = Client.Deserialize<SetGroupPositionsArgs>(in pkt);
        OnSetGroupPositions?.Invoke(args);
    }

    private void HandleSongCall(ServerPacket pkt)
    {
        var args = Client.Deserialize<SongCallArgs>(in pkt);
        OnSongCall?.Invoke(args);
    }

    private void HandleUserOptions(ServerPacket pkt)
    {
        var args = Client.Deserialize<UserOptionsArgs>(in pkt);
        OnUserOptions?.Invoke(args);
    }

    private void HandleMarketDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<MarketDisplayArgs>(in pkt);
        OnMarketDisplay?.Invoke(args);
    }

    private void HandleBankDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<BankDisplayArgs>(in pkt);
        OnBankDisplay?.Invoke(args);
    }

    private void HandleSlotMachineDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<SlotMachineDisplayArgs>(in pkt);
        OnSlotMachineDisplay?.Invoke(args);
    }

    private void HandleWheelDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<WheelDisplayArgs>(in pkt);
        OnWheelDisplay?.Invoke(args);
    }

    private void HandleLockpickDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<LockpickDisplayArgs>(in pkt);
        OnLockpickDisplay?.Invoke(args);
    }

    private void HandleMountWindowDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<MountWindowDisplayArgs>(in pkt);
        OnMountWindowDisplay?.Invoke(args);
    }

    private void HandleEffectWindowDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<EffectWindowDisplayArgs>(in pkt);
        OnEffectWindowDisplay?.Invoke(args);
    }

    private void HandleCranePrizeReveal(ServerPacket pkt)
    {
        var args = Client.Deserialize<CranePrizeRevealArgs>(in pkt);
        OnCranePrizeReveal?.Invoke(args);
    }

    private void HandleHeldPlushLook(ServerPacket pkt)
    {
        var args = Client.Deserialize<HeldPlushLookArgs>(in pkt);
        OnHeldPlushLook?.Invoke(args);
    }

    private void HandleCraneControls(ServerPacket pkt)
    {
        var args = Client.Deserialize<CraneControlsArgs>(in pkt);
        OnCraneControls?.Invoke(args);
    }

    private void HandleGuildHallEditorDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<GuildHallEditorDisplayArgs>(in pkt);
        OnGuildHallEditorDisplay?.Invoke(args);
    }

    private void HandleHallBattleDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<HallBattleDisplayArgs>(in pkt);
        OnHallBattleDisplay?.Invoke(args);
    }

    private void HandleCarvingRubbingDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<CarvingRubbingDisplayArgs>(in pkt);
        OnCarvingRubbingDisplay?.Invoke(args);
    }

    private void HandleFishingDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<FishingDisplayArgs>(in pkt);
        OnFishingDisplay?.Invoke(args);
    }

    private void HandleTurkeyShootDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<TurkeyShootDisplayArgs>(in pkt);
        OnTurkeyShootDisplay?.Invoke(args);
    }

    private void HandleBrassRingDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<BrassRingDisplayArgs>(in pkt);
        OnBrassRingDisplay?.Invoke(args);
    }

    private void HandleCannonFairDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<CannonFairDisplayArgs>(in pkt);
        OnCannonFairDisplay?.Invoke(args);
    }

    private void HandlePumpkinCarvingDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<PumpkinCarvingDisplayArgs>(in pkt);
        OnPumpkinCarvingDisplay?.Invoke(args);
    }

    private void HandlePumpkinLook(ServerPacket pkt)
    {
        var args = Client.Deserialize<PumpkinLookArgs>(in pkt);
        OnPumpkinLook?.Invoke(args);
    }

    private void HandleEntityLantern(ServerPacket pkt)
    {
        var args = Client.Deserialize<EntityLanternArgs>(in pkt);
        OnEntityLantern?.Invoke(args);
    }

    private void HandleQuestLogDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<QuestLogDisplayArgs>(in pkt);
        OnQuestLogDisplay?.Invoke(args);
    }

    private void HandleHotkeyHelpOpen(ServerPacket pkt)
    {
        Client.Deserialize<HotkeyHelpOpenArgs>(in pkt);
        OnHotkeyHelpOpen?.Invoke();
    }

    private void HandlePokerTableDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<PokerTableDisplayArgs>(in pkt);
        OnPokerTableDisplay?.Invoke(args);
    }

    private void HandleBeautyShopDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<BeautyShopDisplayArgs>(in pkt);
        OnBeautyShopDisplay?.Invoke(args);
    }

    private void HandleDyeShopDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<DyeShopDisplayArgs>(in pkt);
        OnDyeShopDisplay?.Invoke(args);
    }

    private void HandleFittingRoomDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<FittingRoomDisplayArgs>(in pkt);
        OnFittingRoomDisplay?.Invoke(args);
    }


    private void HandleBugReportOpen(ServerPacket pkt)
    {
        var args = Client.Deserialize<BugReportOpenArgs>(in pkt);
        OnBugReportOpen?.Invoke(args);
    }

    private void HandleStageLightingState(ServerPacket pkt)
    {
        var args = Client.Deserialize<StageLightingStateArgs>(in pkt);
        OnStageLightingState?.Invoke(args);
    }

    private void HandleCinemaState(ServerPacket pkt)
    {
        var args = Client.Deserialize<CinemaStateArgs>(in pkt);
        OnCinemaState?.Invoke(args);
    }

    private void HandleMirrorLayout(ServerPacket pkt)
    {
        var args = Client.Deserialize<MirrorLayoutArgs>(in pkt);
        OnMirrorLayout?.Invoke(args);
    }

    private void HandleTumbleTowerState(ServerPacket pkt)
    {
        var args = Client.Deserialize<TumbleTowerStateArgs>(in pkt);
        OnTumbleTowerState?.Invoke(args);
    }

    private void HandleDrownedCausewayState(ServerPacket pkt)
    {
        var args = Client.Deserialize<DrownedCausewayStateArgs>(in pkt);
        OnDrownedCausewayState?.Invoke(args);
    }

    private void HandleGlassWayState(ServerPacket pkt)
    {
        var args = Client.Deserialize<GlassWayStateArgs>(in pkt);
        OnGlassWayState?.Invoke(args);
    }

    private void HandleEntityLook(ServerPacket pkt)
    {
        var args = Client.Deserialize<EntityLookArgs>(in pkt);
        OnEntityLook?.Invoke(args);
    }

    private void HandleKartTrackLayout(ServerPacket pkt)
    {
        var args = Client.Deserialize<KartTrackLayoutArgs>(in pkt);
        KartTrackLayoutReceived?.Invoke(args);
    }

    private void HandleKartSnapshot(ServerPacket pkt)
    {
        var args = Client.Deserialize<KartSnapshotArgs>(in pkt);
        KartSnapshotReceived?.Invoke(args);
    }

    private void HandleKartRaceEvent(ServerPacket pkt)
    {
        var args = Client.Deserialize<KartRaceEventArgs>(in pkt);
        KartRaceEventReceived?.Invoke(args);
    }

    private void HandleMirrorDouble(ServerPacket pkt)
    {
        var args = Client.Deserialize<MirrorDoubleArgs>(in pkt);
        OnMirrorDouble?.Invoke(args);
    }

    private void HandleStageLightingBoard(ServerPacket pkt)
    {
        var args = Client.Deserialize<StageLightingBoardArgs>(in pkt);
        OnStageLightingBoard?.Invoke(args);
    }


    private void HandleGuildCloakEditor(ServerPacket pkt)
    {
        var args = Client.Deserialize<GuildCloakEditorArgs>(in pkt);
        OnGuildCloakEditor?.Invoke(args);
    }

    private void HandleGuildCloakLook(ServerPacket pkt)
    {
        var args = Client.Deserialize<GuildCloakLookArgs>(in pkt);
        OnGuildCloakLook?.Invoke(args);
    }

    private void HandleGuildCloakDesign(ServerPacket pkt)
    {
        var args = Client.Deserialize<GuildCloakDesignArgs>(in pkt);
        OnGuildCloakDesign?.Invoke(args);
    }

    private void HandleEmblemBook(ServerPacket pkt)
    {
        var args = Client.Deserialize<EmblemBookArgs>(in pkt);
        OnEmblemBook?.Invoke(args);
    }

    private void HandleGuildCloakReviewList(ServerPacket pkt)
    {
        var args = Client.Deserialize<GuildCloakReviewListArgs>(in pkt);
        OnGuildCloakReviewList?.Invoke(args);
    }

    private void HandleTownImportBoard(ServerPacket pkt)
    {
        var args = Client.Deserialize<TownImportBoardArgs>(in pkt);
        OnTownImportBoard?.Invoke(args);
    }

    private void HandleTownImportAdmin(ServerPacket pkt)
    {
        var args = Client.Deserialize<TownImportAdminArgs>(in pkt);
        OnTownImportAdmin?.Invoke(args);
    }

    private void HandleTownBallot(ServerPacket pkt)
    {
        var args = Client.Deserialize<TownBallotArgs>(in pkt);
        OnTownBallot?.Invoke(args);
    }

    private void HandleArenaHostDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<ArenaHostDisplayArgs>(in pkt);
        OnArenaHostDisplay?.Invoke(args);
    }

    private void HandleCraftingDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<CraftingDisplayArgs>(in pkt);
        OnCraftingDisplay?.Invoke(args);
    }

    private void HandleCommissionBoardDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<CommissionBoardDisplayArgs>(in pkt);
        OnCommissionBoardDisplay?.Invoke(args);
    }

    private void HandleTcgCollectionDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<TcgCollectionDisplayArgs>(in pkt);
        OnTcgCollectionDisplay?.Invoke(args);
    }

    private void HandleTcgRankedDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<TcgRankedDisplayArgs>(in pkt);
        OnTcgRankedDisplay?.Invoke(args);
    }

    private void HandleTcgDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<TcgDisplayArgs>(in pkt);
        OnTcgDisplay?.Invoke(args);
    }

    private void HandleTamerDisplay(ServerPacket pkt)
    {
        TamerDisplayArgs args;

        try
        {
            args = Client.Deserialize<TamerDisplayArgs>(in pkt);
        } catch (Exception ex)
        {
            throw new TamerDecodeException(pkt.OpCode, ex);
        }

        OnTamerDisplay?.Invoke(args);
    }

    private void HandleTamerBattleDisplay(ServerPacket pkt)
    {
        TamerBattleDisplayArgs args;

        try
        {
            args = Client.Deserialize<TamerBattleDisplayArgs>(in pkt);
        } catch (Exception ex)
        {
            throw new TamerDecodeException(pkt.OpCode, ex);
        }

        OnTamerBattleDisplay?.Invoke(args);
    }

    private void HandleLearnAbilityDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<LearnAbilityDisplayArgs>(in pkt);
        OnLearnAbilityDisplay?.Invoke(args);
    }

    private void HandleTownBannerPosts(ServerPacket pkt)
    {
        var args = Client.Deserialize<TownBannerPostsArgs>(in pkt);
        OnTownBannerPosts?.Invoke(args);
    }

    private void HandleTownContestDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<TownContestDisplayArgs>(in pkt);
        OnTownContestDisplay?.Invoke(args);
    }

    private void HandleCollegeDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<CollegeDisplayArgs>(in pkt);
        OnCollegeDisplay?.Invoke(args);
    }

    private void HandleTowerLeaderboard(ServerPacket pkt)
    {
        var args = Client.Deserialize<TowerLeaderboardArgs>(in pkt);
        OnTowerLeaderboard?.Invoke(args);
    }

    private void HandleGuildEmblemEditor(ServerPacket pkt)
    {
        var args = Client.Deserialize<GuildEmblemEditorArgs>(in pkt);
        OnGuildEmblemEditor?.Invoke(args);
    }

    private void HandleGuildEmblemDesign(ServerPacket pkt)
    {
        var args = Client.Deserialize<GuildEmblemDesignArgs>(in pkt);
        OnGuildEmblemDesign?.Invoke(args);
    }

    private void HandleDisplayAisling(ServerPacket pkt)
    {
        var args = Client.Deserialize<DisplayAislingArgs>(in pkt);
        OnDisplayAisling?.Invoke(args);
    }

    private void CheckWorldEntryComplete()
    {
        if (State != ConnectionState.World)
            return;

        if (!EntryState.HasFlag(WorldEntryState.AllRequired))
            return;

        //clear the flag so we don't fire again until the next world entry
        EntryState = WorldEntryState.None;
        OnWorldEntryComplete?.Invoke();
    }

    private void HandleRemoveEntity(ServerPacket pkt)
    {
        var args = Client.Deserialize<RemoveEntityArgs>(in pkt);
        OnRemoveEntity?.Invoke(args.SourceId);
    }

    private void HandleCreatureWalk(ServerPacket pkt)
    {
        var args = Client.Deserialize<CreatureWalkArgs>(in pkt);

        OnCreatureWalk?.Invoke(
            args.SourceId,
            args.OldPoint.X,
            args.OldPoint.Y,
            args.Direction);
    }

    private void HandleClientWalkResponse(ServerPacket pkt)
    {
        var args = Client.Deserialize<ClientWalkResponseArgs>(in pkt);
        OnClientWalkResponse?.Invoke(args.Direction, args.OldPoint.X, args.OldPoint.Y);
    }

    private void HandleWalkReject(ServerPacket pkt)
    {
        var args = Client.Deserialize<WalkRejectArgs>(in pkt);
        PlayerX = args.X;
        PlayerY = args.Y;
        OnWalkReject?.Invoke(args.X, args.Y, args.Direction);
    }

    private void HandleCreatureTurn(ServerPacket pkt)
    {
        var args = Client.Deserialize<CreatureTurnArgs>(in pkt);
        OnCreatureTurn?.Invoke(args.SourceId, args.Direction);
    }

    //--- chat / messages ---

    private void HandleServerMessage(ServerPacket pkt)
    {
        var args = Client.Deserialize<ServerMessageArgs>(in pkt);
        OnServerMessage?.Invoke(args);
    }

    private void HandleDisplayPublicMessage(ServerPacket pkt)
    {
        var args = Client.Deserialize<DisplayPublicMessageArgs>(in pkt);
        OnDisplayPublicMessage?.Invoke(args);
    }

    private void HandleChatTranslation(ServerPacket pkt)
    {
        var args = Client.Deserialize<ChatTranslationArgs>(in pkt);
        OnChatTranslation?.Invoke(args);
    }

    //--- inventory ---

    private void HandleAddItemToPane(ServerPacket pkt)
    {
        var args = Client.Deserialize<AddItemToPaneArgs>(in pkt);
        OnAddItemToPane?.Invoke(args);
    }

    private void HandleRemoveItemFromPane(ServerPacket pkt)
    {
        var args = Client.Deserialize<RemoveItemFromPaneArgs>(in pkt);
        OnRemoveItemFromPane?.Invoke(args);
    }

    //--- skills / spells ---

    private void HandleAddSkillToPane(ServerPacket pkt)
    {
        var args = Client.Deserialize<AddSkillToPaneArgs>(in pkt);
        OnAddSkillToPane?.Invoke(args);
    }

    private void HandleRemoveSkillFromPane(ServerPacket pkt)
    {
        var args = Client.Deserialize<RemoveSkillFromPaneArgs>(in pkt);
        OnRemoveSkillFromPane?.Invoke(args);
    }

    private void HandleAddSpellToPane(ServerPacket pkt)
    {
        var args = Client.Deserialize<AddSpellToPaneArgs>(in pkt);
        OnAddSpellToPane?.Invoke(args);
    }

    private void HandleRemoveSpellFromPane(ServerPacket pkt)
    {
        var args = Client.Deserialize<RemoveSpellFromPaneArgs>(in pkt);
        OnRemoveSpellFromPane?.Invoke(args);
    }

    //--- equipment ---

    private void HandleEquipment(ServerPacket pkt)
    {
        var args = Client.Deserialize<EquipmentArgs>(in pkt);
        OnEquipment?.Invoke(args);
    }

    private void HandleDisplayUnequip(ServerPacket pkt)
    {
        var args = Client.Deserialize<DisplayUnequipArgs>(in pkt);
        OnDisplayUnequip?.Invoke(args);
    }

    //--- visual / audio ---

    private void HandleHealthBar(ServerPacket pkt)
    {
        var args = Client.Deserialize<HealthBarArgs>(in pkt);
        OnHealthBar?.Invoke(args);
    }

    private void HandleSound(ServerPacket pkt)
    {
        var args = Client.Deserialize<SoundArgs>(in pkt);
        OnSound?.Invoke(args);
    }

    private void HandleBodyAnimation(ServerPacket pkt)
    {
        var args = Client.Deserialize<BodyAnimationArgs>(in pkt);
        OnBodyAnimation?.Invoke(args);
    }

    private void HandleEmoteUnlocks(ServerPacket pkt)
    {
        var args = Client.Deserialize<EmoteUnlocksArgs>(in pkt);
        OnEmoteUnlocks?.Invoke(args);
    }

    private void HandleAnimation(ServerPacket pkt)
    {
        var args = Client.Deserialize<AnimationArgs>(in pkt);
        OnAnimation?.Invoke(args);
    }

    private void HandleCooldown(ServerPacket pkt)
    {
        var args = Client.Deserialize<CooldownArgs>(in pkt);
        OnCooldown?.Invoke(args);
    }

    private void HandleEffect(ServerPacket pkt)
    {
        var args = Client.Deserialize<EffectArgs>(in pkt);
        OnEffect?.Invoke(args);
    }

    //--- world state ---

    private void HandleLightLevel(ServerPacket pkt)
    {
        var args = Client.Deserialize<LightLevelArgs>(in pkt);
        OnLightLevel?.Invoke(args);
    }

    private void HandleDoor(ServerPacket pkt)
    {
        var args = Client.Deserialize<DoorArgs>(in pkt);
        OnDoor?.Invoke(args);
    }

    private void HandleRefreshResponse(ServerPacket _) => OnRefreshResponse?.Invoke();

    private void HandleMapChangePending(ServerPacket _) => OnMapChangePending?.Invoke();

    //--- npc interaction ---

    private void HandleDisplayMenu(ServerPacket pkt)
    {
        var args = Client.Deserialize<DisplayMenuArgs>(in pkt);
        OnDisplayMenu?.Invoke(args);
    }

    private void HandleDisplayDialog(ServerPacket pkt)
    {
        var args = Client.Deserialize<DisplayDialogArgs>(in pkt);
        OnDisplayDialog?.Invoke(args);
    }

    private void HandleDisplayBoard(ServerPacket pkt)
    {
        var args = Client.Deserialize<DisplayBoardArgs>(in pkt);
        OnDisplayBoard?.Invoke(args);
    }

    private void HandleDisplayExchange(ServerPacket pkt)
    {
        var args = Client.Deserialize<DisplayExchangeArgs>(in pkt);
        OnDisplayExchange?.Invoke(args);
    }

    private void HandleDisplayGroupInvite(ServerPacket pkt)
    {
        var args = Client.Deserialize<DisplayGroupInviteArgs>(in pkt);
        OnDisplayGroupInvite?.Invoke(args);
    }

    //--- profiles / lists ---

    private void HandleEditableProfileRequest(ServerPacket _) => OnEditableProfileRequest?.Invoke();

    /// <summary>
    ///     Fired when the server requests the player's portrait and profile text.
    /// </summary>
    public event EditableProfileRequestHandler? OnEditableProfileRequest;

    private void HandleSelfProfile(ServerPacket pkt)
    {
        var args = Client.Deserialize<SelfProfileArgs>(in pkt);
        OnSelfProfile?.Invoke(args);
    }

    private void HandleOtherProfile(ServerPacket pkt)
    {
        var args = Client.Deserialize<OtherProfileArgs>(in pkt);
        OnOtherProfile?.Invoke(args);
    }

    private void HandlePortraitPicture(ServerPacket pkt)
    {
        var args = Client.Deserialize<PortraitPictureArgs>(in pkt);
        OnPortraitPicture?.Invoke(args);
    }

    private void HandlePaintedPortraitDisplay(ServerPacket pkt)
    {
        var args = Client.Deserialize<PaintedPortraitDisplayArgs>(in pkt);
        OnPaintedPortraitDisplay?.Invoke(args);
    }

    private void HandleWorldList(ServerPacket pkt)
    {
        var args = Client.Deserialize<WorldListArgs>(in pkt);
        OnWorldList?.Invoke(args);
    }

    private void HandleWorldMap(ServerPacket pkt)
    {
        var args = Client.Deserialize<WorldMapArgs>(in pkt);
        OnWorldMap?.Invoke(args);
    }

    //--- notepads ---

    private void HandleDisplayEditableNotepad(ServerPacket pkt)
    {
        var args = Client.Deserialize<DisplayEditableNotepadArgs>(in pkt);
        OnDisplayEditableNotepad?.Invoke(args);
    }

    private void HandleDisplayReadonlyNotepad(ServerPacket pkt)
    {
        var args = Client.Deserialize<DisplayReadonlyNotepadArgs>(in pkt);
        OnDisplayReadonlyNotepad?.Invoke(args);
    }

    //--- misc ---

    private void HandleExitResponse(ServerPacket pkt)
    {
        var args = Client.Deserialize<ExitResponseArgs>(in pkt);
        OnExitResponse?.Invoke(args);
    }

    private void HandleForceClientPacket(ServerPacket pkt)
    {
        var args = Client.Deserialize<ForceClientPacketArgs>(in pkt);

        var owner = MemoryPool<byte>.Shared.Rent(args.Data.Length);
        args.Data.CopyTo(owner.Memory.Span);

        var packet = new Packet((byte)args.ClientOpCode, owner, args.Data.Length);
        Client.Send(ref packet);

        OnForceClientPacket?.Invoke(args);
    }

    private void HandleCancelCasting(ServerPacket _) => OnCancelCasting?.Invoke();

    private void HandleMetaData(ServerPacket pkt)
    {
        var args = Client.Deserialize<MetaDataArgs>(in pkt);
        OnMetaData?.Invoke(args);
    }

    //--- poll ---

    private void HandlePoll(ServerPacket pkt)
    {
        var args = Client.Deserialize<PollArgs>(in pkt);
        OnPoll?.Invoke(args);
    }

    private void HandleDisconnected()
    {
        if (State != ConnectionState.Connecting)
            State = ConnectionState.Disconnected;
    }
    #endregion
}

/// <summary>
///     Contains redirect information received from the server.
/// </summary>
public readonly record struct RedirectInfo(
    IPEndPoint EndPoint,
    byte Seed,
    string Key,
    string Name,
    uint Id,
    ConnectionState TargetState);
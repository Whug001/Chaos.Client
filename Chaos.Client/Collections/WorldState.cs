#region
using Chaos.Client.Data;
using Chaos.Client.Data.Models;
using Chaos.Client.Data.Utilities;
using Chaos.Client.Extensions;
using Chaos.Client.Models;
using Chaos.Client.Networking;
using Chaos.Client.Rendering;
using Chaos.Client.Systems;
using Chaos.Client.ViewModel;
using Chaos.Client.ViewModel.CommissionBoard;
using Chaos.DarkAges.Definitions;
using Chaos.Extensions.Common;
using Chaos.Geometry;
using Chaos.Geometry.Abstractions;
using Chaos.Geometry.Abstractions.Definitions;
using Chaos.Networking.Entities.Server;
#endregion

namespace Chaos.Client.Collections;

/// <summary>
///     Tracks all visible entities in the current map and exposes all authoritative game state (inventory, skills, spells,
///     equipment, chat, etc.) via static ViewModel properties. Updated from network packets, read by WorldScreen for rendering.
/// </summary>
public static class WorldState
{
    private static readonly Dictionary<uint, WorldEntity> Entities = [];
    private static readonly List<WorldEntity> SortBuffer = [];
    private static int SortVersion;
    private static int LastSortedVersion = -1;

    //cached chant data — loaded once per login, invalidated on save
    private static List<SkillChantEntry>? CachedSkillChants;
    private static List<SpellChantEntry>? CachedSpellChants;

    /// <summary>
    ///     The player's entity ID, assigned by the server.
    /// </summary>
    public static uint PlayerEntityId { get; set; }

    /// <summary>
    ///     The player's character name, set from the initial SelfProfile packet.
    /// </summary>
    public static string PlayerName { get; set; } = string.Empty;

    /// <summary>
    ///     Whether the player has attained master class status. Set from the SelfProfile packet's EnableMasterQuestMetaData flag.
    /// </summary>
    public static bool IsMaster { get; set; }

    /// <summary>
    ///     The player's advanced class, read from the SelfProfile packet's display class. <see cref="AdvClass.None" />
    ///     until they advance.
    /// </summary>
    public static AdvClass AdvClass { get; set; }

    /// <summary>
    ///     The player's base class, from the UserId packet sent during world entry. This is the authoritative
    ///     class source: the SelfProfile packet's display string can read "Master", which is a profile title
    ///     rather than a class, so it must not be used to decide the class.
    /// </summary>
    public static BaseClass BaseClass { get; set; }

    /// <summary>
    ///     Name of the map the player is currently on, from the MapInfo packet (the same string the HUD zone label
    ///     shows). Consumed by <see cref="Chaos.Client.Systems.AvatarCapture" /> for the launcher card.
    /// </summary>
    public static string CurrentZoneName { get; set; } = string.Empty;

    /// <summary>
    ///     Active spell/effect animations currently playing in the world.
    /// </summary>
    public static List<Animation> ActiveEffects { get; } = [];

    /// <summary>
    ///     Active projectile animations currently in flight.
    /// </summary>
    public static List<Projectile> ActiveProjectiles { get; } = [];

    /// <summary>
    ///     Authoritative player attributes (stats, HP/MP, exp, etc.).
    /// </summary>
    public static PlayerAttributes Attributes { get; } = new();

    /// <summary>
    ///     Authoritative poll/voting state.
    /// </summary>
    public static Poll Poll { get; } = new();

    /// <summary>
    ///     Authoritative bulletin board / mail state.
    /// </summary>
    public static Board Board { get; } = new();

    /// <summary>
    ///     Authoritative bank state.
    /// </summary>
    public static BankState Bank { get; } = new();

    /// <summary>
    ///     Authoritative chat and orange bar message state.
    /// </summary>
    public static ViewModel.Chat Chat { get; } = new();

    /// <summary>
    ///     Active creature death dissolve animations.
    /// </summary>
    public static List<EntityRemovalAnimation> DyingEffects { get; } = [];

    /// <summary>
    ///     Authoritative equipment state.
    /// </summary>
    public static Equipment Equipment { get; } = new();

    /// <summary>
    ///     Authoritative exchange (trade) state.
    /// </summary>
    public static Exchange Exchange { get; } = new();

    /// <summary>
    ///     Derived per-frame state (sort order, hover, tile under cursor) populated only by
    ///     <see cref="Chaos.Client.Screens.WorldScreen" />.Update; NOT authoritative game state like Inventory/Equipment.
    /// </summary>
    public static DrawState CurrentFrame { get; } = new();

    /// <summary>
    ///     Authoritative group/party membership state.
    /// </summary>
    public static GroupState Group { get; } = new();

    /// <summary>
    ///     Vitals, class, look and effects for everyone in the group, as the server last reported them. Feeds the
    ///     floating group panels; <see cref="Group" /> stays the name-and-leader view the group tab is built on.
    /// </summary>
    public static GroupMembersState GroupMembers { get; } = new();

    /// <summary>
    ///     Where the other group members on the player's map instance stand. Feeds the town map pins.
    /// </summary>
    public static GroupPositionsState GroupPositions { get; } = new();

    /// <summary>
    ///     Authoritative group invite state.
    /// </summary>
    public static GroupInvite GroupInvite { get; } = new();

    /// <summary>
    ///     What the four hotbars hold. Client-only and per character: loaded from the character's <c>Hotbars.cfg</c> when
    ///     they enter the world, and not cleared on a map change or logout, since it is not server state.
    /// </summary>
    public static HotbarSet Hotbars { get; } = new();

    /// <summary>
    ///     Authoritative inventory state with gold tracking.
    /// </summary>
    public static Inventory Inventory { get; } = new();

    /// <summary>
    ///     Authoritative NPC dialog/menu interaction state.
    /// </summary>
    public static NpcInteraction NpcInteraction { get; } = new();

    /// <summary>
    ///     Authoritative skill book state with cooldown timers.
    /// </summary>
    public static SkillBook SkillBook { get; } = new();

    /// <summary>
    ///     Authoritative slot machine state (current machine name, bet, jackpot, reels, paytable, last spin result).
    /// </summary>
    public static SlotMachine SlotMachine { get; } = new();

    /// <summary>
    ///     Authoritative Gilded Spindle wheel state (current machine name, tiers, selected stake, pot, last spin
    ///     result).
    /// </summary>
    public static GildedSpindle GildedSpindle { get; } = new();

    /// <summary>
    ///     Authoritative lockpick window state (lock difficulty, title, and rogue's pick count).
    /// </summary>
    public static LockpickState Lockpick { get; } = new();

    /// <summary>
    ///     Authoritative quest log state (list of active quests, selected quest, and GiveUp confirm).
    /// </summary>
    public static QuestLogState QuestLog { get; } = new();

    /// <summary>
    ///     The quest badge and single pinned quest, derived from the server-sent quest log list. Client-side and per
    ///     character: loaded from the character's store on world entry, cleared on logout alongside
    ///     <see cref="QuestLog" />.
    /// </summary>
    public static QuestWatchState QuestWatch { get; } = new();

    /// <summary>The crafting windows' state.</summary>
    public static CraftingWindowState Crafting { get; } = new();

    /// <summary>The commission board window's state. Server-owned like the quest log: survives map changes, cleared on logout.</summary>
    public static CommissionBoardState CommissionBoard { get; } = new();

    /// <summary>The card binder's last snapshot and what the card windows show. Cleared on logout.</summary>
    public static TcgCollectionState TcgCollection { get; } = new();

    /// <summary>The ranked queue's mode plus the last ranked info snapshot. Cleared on logout.</summary>
    public static TcgRankedState TcgRanked { get; } = new();

    /// <summary>The stable window's catalog, snapshot and selection. Server-owned: survives map changes, cleared on logout.</summary>
    public static TamerStableState TamerStable { get; } = new();

    /// <summary>The stable window's Ranked tab: the last Ranked display and the log selection. Cleared on logout.</summary>
    public static TamerRankedState TamerRanked { get; } = new();

    /// <summary>The battle window's part assembly. Server-owned: survives map changes, cleared on logout.</summary>
    public static TamerBattleAssembly TamerBattleAssembly { get; } = new();

    /// <summary>
    ///     The battle window's current playback, or null when no fight has been shown. Server-owned: a new fight
    ///     replaces it, it survives map changes, and it is cleared on logout.
    /// </summary>
    public static TamerBattlePlayback? TamerBattle { get; set; }

    /// <summary>
    ///     Authoritative poker table state (table properties, seat roster, board, pot, whose turn it is, legal
    ///     actions).
    /// </summary>
    public static PokerTable PokerTable { get; } = new();

    /// <summary>
    ///     The Theatre lighting setup and its animation. Not cleared by <see cref="Clear" />: a same-map refresh (which
    ///     happens whenever the director flips darkness) must keep the lights. WorldScreen clears it on a real map change;
    ///     <see cref="ResetAll" /> clears it on logout.
    /// </summary>
    public static StageLightAnimator StageLights { get; } = new();

    /// <summary>The Stage Lighting window's own state (selection, throttle, position). Reset on logout.</summary>
    public static StageLightingPanelState StageLightingPanel { get; } = new();

    /// <summary>
    ///     The current map's mirrors and the doubles now showing. Not cleared by <see cref="Clear" />: a same-map refresh
    ///     keeps them. WorldScreen clears it on a real map change; <see cref="ResetAll" /> clears it on logout.
    /// </summary>
    public static MirrorState Mirrors { get; } = new();

    public static TumbleTowerState TumbleTower { get; } = new();

    public static CannonFairSession CannonFair { get; } = new();

    /// <summary>
    ///     The Drowned Causeway schedule and drift. Not cleared by <see cref="Clear" />: a same-map refresh keeps it.
    ///     WorldScreen clears it on a real map change; <see cref="ResetAll" /> clears it on logout.
    /// </summary>
    public static CausewayState Causeway { get; } = new();

    /// <summary>
    ///     The Glass Way round, panes and falls. Not cleared by <see cref="Clear" />: a same-map refresh keeps it.
    ///     WorldScreen clears it on a real map change; <see cref="ResetAll" /> clears it on logout.
    /// </summary>
    public static GlassWayState GlassWay { get; } = new();

    public static KartRaceState KartRace { get; } = new();

    /// <summary>
    ///     The guild hall editor (sets, tool, selection). Not cleared by <see cref="Clear" />: a same-map refresh keeps it.
    ///     WorldScreen closes it on a real map change; <see cref="ResetAll" /> closes it on logout.
    /// </summary>
    public static GuildHallEditorState GuildHallEditor { get; } = new();

    /// <summary>
    ///     The town banner posts on the current map. Not cleared by <see cref="Clear" />: it clears itself on a change of
    ///     map id (<see cref="TownBannerPostsState.OnMapInfo" />), and <see cref="ResetAll" /> clears it on logout.
    /// </summary>
    public static TownBannerPostsState TownBannerPosts { get; } = new();

    /// <summary>
    ///     Which guild cloak design each player's cloak shows (0 = plain), from the server's GuildCloakLook. Kept across
    ///     DisplayAisling updates; cleared with the entities.
    /// </summary>
    public static Dictionary<uint, int> GuildCloakLooks { get; } = [];

    /// <summary>
    ///     The crane Plush each player holds, from the server's HeldPlushLook. Kept across DisplayAisling updates; cleared
    ///     with the entities.
    /// </summary>
    public static Dictionary<uint, HeldPlush> HeldPlushLooks { get; } = [];

    /// <summary>Pumpkin Carving looks by entity id; see <see cref="PumpkinLookStore" />.</summary>
    public static PumpkinLookStore PumpkinLooks { get; } = new();

    /// <summary>
    ///     Lights the server has given non-player entities, by entity id, from EntityLantern. Kept across display updates
    ///     so a redrawn lantern stays lit; cleared with the entities.
    /// </summary>
    public static Dictionary<uint, LanternSize> EntityLanterns { get; } = [];

    /// <summary>
    ///     How the server says one entity should be drawn (size and whether it floats), by entity id, from
    ///     EntityLook. A default look is not stored.
    /// </summary>
    public static Dictionary<uint, EntityLookArgs> EntityLooks { get; } = [];

    /// <summary>
    ///     Raised when an entity with a giant look (scale above 100%) walks. WorldScreen listens for the footstep shake.
    /// </summary>
    public static event Action<uint>? OnGiantStep;

    /// <summary>
    ///     Authoritative beauty shop state (catalog, prices, current look, and the look being tried on).
    /// </summary>
    public static BeautyShop BeautyShop { get; } = new();

    /// <summary>
    ///     Which Crane Arcade prize emotes the current character has won. Empty at login; cleared on logout.
    /// </summary>
    public static EmoteUnlockState EmoteUnlocks { get; } = new();

    /// <summary>
    ///     Authoritative dye shop state (items, colours, prices and the player's selection).
    /// </summary>
    public static DyeShop DyeShop { get; } = new();

    /// <summary>
    ///     Illustria's Closet: the catalog and the tried-on outfit. Not cleared by <see cref="Clear" />.
    /// </summary>
    public static FittingRoom FittingRoom { get; } = new();

    /// <summary>
    ///     Authoritative spell book state with cooldown timers.
    /// </summary>
    public static SpellBook SpellBook { get; } = new();

    /// <summary>
    ///     Authoritative bard song state with harmony, calls, and entered notes.
    /// </summary>
    public static SongState Song { get; } = new();

    /// <summary>
    ///     Authoritative class-resource state -- the Plague Doctor's Ichor or the Berserker's Rage, whichever the
    ///     server last reported.
    /// </summary>
    public static ClassResourceState ClassResource { get; } = new();

    /// <summary>
    ///     Authoritative oxygen state -- how much air the player has left in a water zone. Its own bar rather than a
    ///     fifth colour on the class one, since a character can carry both at once.
    /// </summary>
    public static OxygenState Oxygen { get; } = new();

    /// <summary>
    ///     The monster tamer's orb bind meter: the catch-chance preview while an orb is readied, and the shake steps
    ///     of a throw.
    /// </summary>
    public static BindState Bind { get; } = new();

    /// <summary>
    ///     Authoritative server-controlled user option toggles.
    /// </summary>
    public static UserOptions UserOptions { get; } = new();

    /// <summary>
    ///     Authoritative online players list state.
    /// </summary>
    public static WorldList WorldList { get; } = new();

    public static EmblemBook EmblemBook { get; } = new();

    /// <summary>
    ///     Adds or updates an aisling entity from a DisplayAisling packet.
    /// </summary>
    public static void AddOrUpdateAisling(DisplayAislingArgs args)
    {
        if (!Entities.TryGetValue(args.Id, out var entity))
        {
            entity = new WorldEntity
            {
                Id = args.Id,
                Type = ClientEntityType.Aisling
            };

            Entities[args.Id] = entity;
        }

        SortVersion++;

        ApplyAislingLook(entity, args);
    }

    /// <summary>
    ///     Applies an aisling's look (position, name, flags, appearance) from a DisplayAisling packet.
    /// </summary>
    public static void ApplyAislingLook(WorldEntity entity, DisplayAislingArgs args)
    {
        entity.Type = ClientEntityType.Aisling;
        entity.TileX = args.X;
        entity.TileY = args.Y;
        entity.Direction = args.Direction;
        entity.Name = args.Name;
        entity.IsHidden = args.IsHidden;
        entity.IsTransparent = args.IsTransparent;
        entity.IsDead = args.IsDead;
        entity.LanternSize = args.LanternSize;
        entity.NameTagStyle = args.NameTagStyle;
        entity.RestPosition = args.RestPosition;
        entity.GroupBoxText = args.GroupBoxText;

        //check for morph mode (creature form)
        if (args.Sprite.HasValue)
        {
            entity.SpriteId = args.Sprite.Value;
            entity.Appearance = null;
        } else
        {
            entity.SpriteId = 0;

            entity.Appearance = ToAppearance(
                                    new PlushLook
                                    {
                                        BodySprite = args.BodySprite,
                                        BodyColor = args.BodyColor,
                                        HeadSprite = args.HeadSprite,
                                        HeadColor = args.HeadColor,
                                        FaceSprite = args.FaceSprite,
                                        ArmorSprite = args.ArmorSprite1,
                                        OvercoatSprite = args.OvercoatSprite,
                                        OvercoatColor = args.OvercoatColor,
                                        BootsSprite = args.BootsSprite,
                                        BootsColor = args.BootsColor,
                                        ShieldSprite = args.ShieldSprite,
                                        AccessorySprite1 = args.AccessorySprite1,
                                        AccessoryColor1 = args.AccessoryColor1,
                                        AccessorySprite2 = args.AccessorySprite2,
                                        AccessoryColor2 = args.AccessoryColor2,
                                        AccessorySprite3 = args.AccessorySprite3,
                                        AccessoryColor3 = args.AccessoryColor3,
                                        OverHairSprite = args.OverHairSprite,
                                        OverHairColor = args.OverHairColor,
                                        PantsColor = args.PantsColor
                                    })
                                with
                                {
                                    WeaponSprite = args.WeaponSprite,
                                    GuildCloakDesignId = GuildCloakLooks.GetValueOrDefault(args.Id),
                                    HeldPlush = HeldPlushLooks.GetValueOrDefault(args.Id)
                                };
        }

        AnimationSystem.CancelAllAnimations(entity);
    }

    /// <summary>
    ///     An aisling appearance from a look's fields: the one mapping both DisplayAisling and a held Plush's look use.
    ///     Holds no weapon, guild cloak design or Plush.
    /// </summary>
    internal static AislingAppearance ToAppearance(PlushLook look)
        => new()
        {
            Gender = DataUtilities.DetermineGender(look.BodySprite),
            BodySpriteId = GetBodySpriteId(look.BodySprite),
            BodyColor = look.BodySprite is BodySprite.MaleGhost or BodySprite.FemaleGhost
                ? GHOST_BODY_COLOR
                : (int)look.BodyColor,
            HeadSprite = look.HeadSprite,
            HeadColor = look.HeadColor,
            FaceSprite = look.FaceSprite,
            ArmorSprite = look.ArmorSprite,
            ArmorColor = DisplayColor.Default,
            OvercoatSprite = look.OvercoatSprite,
            OvercoatColor = look.OvercoatColor,
            BootsSprite = look.BootsSprite,
            BootsColor = look.BootsColor,
            ShieldSprite = look.ShieldSprite,
            Accessory1Sprite = look.AccessorySprite1,
            Accessory1Color = look.AccessoryColor1,
            Accessory2Sprite = look.AccessorySprite2,
            Accessory2Color = look.AccessoryColor2,
            Accessory3Sprite = look.AccessorySprite3,
            Accessory3Color = look.AccessoryColor3,
            OverHairSprite = look.OverHairSprite,
            OverHairColor = look.OverHairColor,
            PantsColor = look.PantsColor
        };

    /// <summary>
    ///     Adds or updates visible entities (creatures + ground items) from a batch packet.
    /// </summary>
    public static void AddOrUpdateVisibleEntities(DisplayVisibleEntitiesArgs args)
    {
        foreach (var obj in args.VisibleObjects)
        {
            if (!Entities.TryGetValue(obj.Id, out var entity))
            {
                entity = new WorldEntity
                {
                    Id = obj.Id
                };
                Entities[obj.Id] = entity;
            }

            ApplyVisibleEntityLook(entity, obj);
        }

        SortVersion++;
    }

    /// <summary>
    ///     Applies a visible entity's look (position, sprite, type-specific fields) from a batch packet entry.
    /// </summary>
    public static void ApplyVisibleEntityLook(WorldEntity entity, VisibleEntityInfo info)
    {
        entity.TileX = info.X;
        entity.TileY = info.Y;
        entity.SpriteId = info.Sprite;
        entity.Appearance = null;

        switch (info)
        {
            case CreatureInfo creature:
                entity.Type = ClientEntityType.Creature;
                entity.CreatureType = creature.CreatureType;
                entity.Direction = creature.Direction;
                entity.Name = creature.Name ?? string.Empty;
                entity.LanternSize = LanternFor(info.Id);

                break;

            case GroundItemInfo groundItem:
                entity.Type = ClientEntityType.GroundItem;
                entity.ItemColor = (byte)groundItem.Color;

                break;
        }

        AnimationSystem.CancelAllAnimations(entity);
    }

    /// <summary>
    ///     Applies a server-sent sprite tint to an entity, creating a placeholder entry if it isn't tracked yet.
    /// </summary>
    public static void SetEntityTint(SetEntityTintArgs args)
    {
        if (!Entities.TryGetValue(args.Id, out var entity))
        {
            entity = new WorldEntity
            {
                Id = args.Id
            };
            Entities[args.Id] = entity;
        }

        entity.TintColor = args.TintColor;
    }

    /// <summary>
    ///     Applies a server-sent steps-per-second override to an entity, creating a placeholder entry if it
    ///     isn't tracked yet. Drives <see cref="Systems.AnimationSystem" />'s walk-timing override.
    /// </summary>
    public static void SetEntitySpeed(SetEntitySpeedArgs args)
    {
        if (!Entities.TryGetValue(args.Id, out var entity))
        {
            entity = new WorldEntity
            {
                Id = args.Id
            };
            Entities[args.Id] = entity;
        }

        entity.MoveSpeedOverride = args.Speed;
    }

    /// <summary>
    ///     Clears all tracked entities and active effects. Call on map change.
    /// </summary>
    public static void Clear()
    {
        Entities.Clear();
        GuildCloakLooks.Clear();
        HeldPlushLooks.Clear();
        PumpkinLooks.Clear();
        EntityLanterns.Clear();
        EntityLooks.Clear();
        ActiveEffects.Clear();
        ActiveProjectiles.Clear();

        foreach (var dying in DyingEffects)
            dying.Dispose();

        DyingEffects.Clear();
        SortVersion++;

        //NOTE: this resets the SlotMachine *ViewModel's* fields only -- it does NOT hide the slot panel.
        //SlotMachineControl caches its own copies of what it paints (TitleLabel.Text, BetLabel.Text, each
        //PaytableRows[].Text, ReelControl's strip) and repaints them only from RefreshFromViewModel(), which
        //runs on Show()/RefreshJackpot(), never from Clear(). A Clear() call with no matching Hide() leaves
        //Visible untouched and every one of those cached texts fully painted -- a panel surviving a map change
        //this way would look exactly as it did before the change, showing a stale machine. The actual fix for
        //that -- calling Slots.Hide() -- lives in WorldScreen.Map.cs's map-change path, mirroring how Bank.Hide()
        //is called there for the same reason. This call is just routine ViewModel hygiene, consistent with every
        //other ViewModel reset above; do not rely on it alone to close the panel. The same caveat applies to
        //GildedSpindle.Clear() below -- it resets the wheel ViewModel's fields only, not panel visibility.
        SlotMachine.Clear();
        GildedSpindle.Clear();

        Lockpick.Clear();

        //deliberately NOT QuestLog.Clear(): the quest log is server-owned and survives map changes/F5 refresh --
        //wiping it here would empty the open window while the server's last-sent list is unchanged, so it never
        //re-sends and the window just stays empty. ResetAll() below clears it on logout.

        //deliberately NOT PokerTable.Clear(): unlike the two above, the poker session is not transient to a
        //same-map refresh. The server still holds the seat and the pot, does not know the client refreshed, and
        //only re-sends a snapshot when the table's state changes -- so wiping the view model here would leave
        //the still-open panel reading "no gold at risk" from an empty roster and let Escape close it without
        //the forfeit confirmation, which is a real gold loss. The server's own Close display clears it
        //(WorldScreen.ServerHandlers), and ResetAll() below clears it on logout.
    }

    /// <summary>
    ///     Resets all character-specific state. Call on logout / character switch before any new character data arrives.
    /// </summary>
    public static void ResetAll()
    {
        Clear();
        InvalidateChantCache();
        PlayerEntityId = 0;
        PlayerName = string.Empty;
        Inventory.Clear();
        SkillBook.Clear();
        SpellBook.Clear();
        Song.Reset();
        StageLights.Clear();
        StageLightingPanel.Reset();
        Mirrors.Clear();
        TumbleTower.Clear();
        CannonFair.Clear();
        Causeway.Clear();
        GlassWay.Clear();
        KartRace.Clear();
        GuildHallEditor.Close();
        TownBannerPosts.Clear();
        ClassResource.Reset();
        Oxygen.Reset();
        Bind.Reset();
        Equipment.Clear();
        Attributes.Clear();
        Chat.Clear();
        Board.CloseSession();
        Group.ResetAll();
        GroupMembers.Reset();
        GroupPositions.Clear();
        GroupInvite.Clear();
        NpcInteraction.Close();
        Exchange.Close();
        Bank.Clear();
        EmoteUnlocks.Clear();
        WorldList.Clear();
        EmblemBook.Clear();
        UserOptions.ClearServerSettings();
        SlotMachine.Clear();
        GildedSpindle.Clear();
        Lockpick.Clear();
        QuestLog.Clear();
        QuestWatch.Reset();
        Crafting.Clear();
        CommissionBoard.Clear();
        TcgCollection.Clear();
        TcgRanked.Clear();
        TamerStable.Clear();
        TamerRanked.Clear();
        TamerBattleAssembly.Clear();
        TamerBattle = null;
        PokerTable.Clear();
        BeautyShop.Clear();
        DyeShop.Clear();
        Poll.Clear();
    }

    /// <summary>
    ///     Returns tile positions of all blocking entities (creatures except WalkThrough, and aislings excluding the player).
    /// </summary>
    public static List<IPoint> GetBlockedPoints()
    {
        var blocked = new List<IPoint>();

        foreach (var entity in Entities.Values)
        {
            if (entity.Id == PlayerEntityId)
                continue;

            if (!IsBlockingEntity(entity))
                continue;

            blocked.Add(new Point(entity.TileX, entity.TileY));
        }

        return blocked;
    }

    //a dead aisling renders its body via the 'b' wraith sprite, so the face overlay (the only palm[bodyColor]
    //layer still drawn) is what carries body color. the server zeroes the body-palette fields for the dead
    //packet, so bodyColor arrives as 0 (White) and the face renders skin-toned on the wraith. force the pale
    //ghost palette entry instead so the face matches the wraith body.
    internal const int GHOST_BODY_COLOR = (int)BodyColor.LightBlue;

    //khan body sprite number used by the 'b' (body) and 'm' (skin) layer file names.
    //0 means the form has no body sprite at all.
    //khan body sprite number used by the 'b' (body) and 'm' (skin) layer file names.
    //0 means the form has no body sprite at all.
    internal static int GetBodySpriteId(BodySprite bodySprite)
        => bodySprite switch
        {
            BodySprite.MaleGhost or BodySprite.FemaleGhost  => 2,
            BodySprite.MaleInvis or BodySprite.FemaleInvis  => 3,
            BodySprite.MaleJester                           => 4,
            //this fork's server also sends MaleHead/FemaleHead to mean "mounted" (MountEffect,
            //WolfHuntMountEffect) — the floating head is the rider, and AislingRenderer hides gear for it.
            BodySprite.MaleHead or BodySprite.FemaleHead    => 5,
            BodySprite.BlankMale or BodySprite.BlankFemale  => 0,
            _                                               => 1
        };

    /// <summary>
    ///     Returns an entity by ID, or null if not tracked.
    /// </summary>
    public static WorldEntity? GetEntity(uint id) => Entities.GetValueOrDefault(id);

    /// <summary>
    ///     Returns the first entity at the specified tile, prioritizing creatures/aislings over ground items.
    /// </summary>
    public static WorldEntity? GetEntityAt(int tileX, int tileY)
    {
        WorldEntity? groundItem = null;

        foreach (var entity in Entities.Values)
        {
            if ((entity.TileX != tileX) || (entity.TileY != tileY))
                continue;

            //prefer clickable entities over ground items
            if (entity.Type is ClientEntityType.Aisling or ClientEntityType.Creature)
                return entity;

            groundItem ??= entity;
        }

        return groundItem;
    }

    /// <summary>
    ///     Returns the first ground item at the specified tile, or null.
    /// </summary>
    public static WorldEntity? GetGroundItemAt(int tileX, int tileY)
    {
        foreach (var entity in Entities.Values)
            if ((entity.Type == ClientEntityType.GroundItem) && (entity.TileX == tileX) && (entity.TileY == tileY))
                return entity;

        return null;
    }

    /// <summary>
    ///     Returns the player entity, or null if not yet tracked.
    /// </summary>
    public static WorldEntity? GetPlayerEntity() => Entities.GetValueOrDefault(PlayerEntityId);

    /// <summary>
    ///     Returns all entities sorted by depth (TileX + TileY), then by TileX ascending. Reuses an internal buffer to avoid
    ///     per-frame allocation.
    /// </summary>
    public static IReadOnlyList<WorldEntity> GetSortedEntities()
    {
        if (SortVersion == LastSortedVersion)
            return SortBuffer;

        LastSortedVersion = SortVersion;

        SortBuffer.Clear();
        SortBuffer.AddRange(Entities.Values);

        SortBuffer.Sort(static (a, b) =>
        {
            var depthCmp = a.SortDepth.CompareTo(b.SortDepth);

            if (depthCmp != 0)
                return depthCmp;

            var tileCmp = a.TileX.CompareTo(b.TileX);

            if (tileCmp != 0)
                return tileCmp;

            //newer entities (higher id) sort later so they render on top
            return a.Id.CompareTo(b.Id);
        });

        return SortBuffer;
    }

    public static Dictionary<uint, WorldEntity>.ValueCollection GetEntities() => Entities.Values;

    /// <summary>
    ///     Updates a tracked entity's facing direction from a server CreatureTurn packet.
    /// </summary>
    public static void HandleCreatureTurn(uint id, Direction direction)
    {
        if (!Entities.TryGetValue(id, out var entity))
            return;

        // Only cancel animations when the direction actually changes. A turn to the same direction
        // the entity is already walking/facing is a no-op and must not snap the walk to its destination.
        if (entity.Direction == direction)
            return;

        entity.Direction = direction;
        AnimationSystem.CancelAllAnimations(entity);
    }

    /// <summary>
    ///     Updates a tracked entity's position and starts its walk animation from a server CreatureWalk packet.
    /// </summary>
    public static void HandleCreatureWalk(
        uint id,
        int oldX,
        int oldY,
        Direction direction,
        int? walkFrameCount = null)
    {
        if (!Entities.TryGetValue(id, out var entity))
            return;

        //compute new position from oldpoint + direction
        (var dx, var dy) = direction.ToTileOffset();
        entity.TileX = oldX + dx;
        entity.TileY = oldY + dy;
        entity.Direction = direction;

        SortVersion++;

        AnimationSystem.StartWalk(
            entity,
            direction,
            entity.UsesCreatureWalkTiming,
            walkFrameOverride: walkFrameCount);

        if (EntityLooks.TryGetValue(id, out var look) && look.ScalePercent > 100)
            OnGiantStep?.Invoke(id);
    }

    /// <summary>
    ///     A creature walk that is really a Drowned Causeway raft carrying a player: move them a tile without a walk
    ///     animation or a turn, and re-anchor their drift so the glide carries on. False for an ordinary walk.
    /// </summary>
    public static bool TryHandleRideStep(uint id, int oldX, int oldY, Direction direction)
    {
        if (!Causeway.IsActive || !Entities.TryGetValue(id, out var entity))
            return false;

        var playMs = Causeway.PlayMs(TumbleClock.Now);

        if (Causeway.RideLaneFor(oldX, oldY, direction, playMs) is not { } lane)
            return false;

        entity.TileX = oldX + lane.Direction;
        entity.TileY = oldY;
        SortVersion++;
        Causeway.Rides.Shifted(id, entity.TileX, entity.TileY, lane, playMs);

        return true;
    }

    /// <summary>
    ///     Updates the player entity's position and starts its walk animation after the server confirms the walk.
    /// </summary>
    public static void HandlePlayerWalk(Direction direction, int oldX, int oldY)
    {
        if (!Entities.TryGetValue(PlayerEntityId, out var entity))
            return;

        (var dx, var dy) = direction.ToTileOffset();
        entity.TileX = oldX + dx;
        entity.TileY = oldY + dy;
        entity.Direction = direction;
        SortVersion++;

        AnimationSystem.StartWalk(
            entity,
            direction,
            entity.UsesCreatureWalkTiming,
            true);
    }

    /// <summary>
    ///     Returns true if any blocking entity (aisling, non-WalkThrough creature) occupies the tile,
    ///     excluding the specified entity ID (typically the player).
    /// </summary>
    public static bool HasBlockingEntityAt(int tileX, int tileY, uint excludeId)
    {
        foreach (var entity in Entities.Values)
        {
            if ((entity.TileX != tileX) || (entity.TileY != tileY) || (entity.Id == excludeId))
                continue;

            if (IsBlockingEntity(entity))
                return true;
        }

        return false;
    }

    /// <summary>
    ///     Returns true if there is a ground item at the specified tile.
    /// </summary>
    public static bool HasGroundItemAt(int tileX, int tileY) => GetGroundItemAt(tileX, tileY) is not null;

    /// <summary>
    ///     Invalidates the cached chant data, forcing a reload on the next spell/skill addition. Call after chant editing is
    ///     saved.
    /// </summary>
    public static void InvalidateChantCache()
    {
        CachedSkillChants = null;
        CachedSpellChants = null;
    }

    private static bool IsBlockingEntity(WorldEntity entity)
        => (entity.Type == ClientEntityType.Aisling)
           || ((entity.Type == ClientEntityType.Creature) && (entity.CreatureType != CreatureType.WalkThrough));

    private static string? LookupSkillChant(string? name)
    {
        if (string.IsNullOrEmpty(name) || !DataContext.LocalPlayerSettings.IsInitialized)
            return null;

        CachedSkillChants ??= DataContext.LocalPlayerSettings.LoadSkillChants();

        foreach (var entry in CachedSkillChants)
            if (entry.Name.EqualsI(name))
                return entry.Chant;

        return null;
    }

    private static string[]? LookupSpellChants(string? name)
    {
        if (string.IsNullOrEmpty(name) || !DataContext.LocalPlayerSettings.IsInitialized)
            return null;

        CachedSpellChants ??= DataContext.LocalPlayerSettings.LoadSpellChants();

        foreach (var entry in CachedSpellChants)
            if (entry.Name.EqualsI(name))
                return entry.Chants;

        return null;
    }

    /// <summary>
    ///     Marks the entity sort buffer as dirty so the next <see cref="GetSortedEntities" /> call re-sorts. Call when entity
    ///     positions are modified outside of WorldState methods (e.g. client-side prediction).
    /// </summary>
    public static void MarkSortDirty() => SortVersion++;

    /// <summary>
    ///     Returns a copy of <paramref name="args" /> with UTC timestamps rewritten to local time for display.
    ///     Only the dialog text and option texts change; responses send indices, never option text.
    /// </summary>
    private static DisplayDialogArgs WithLocalTimes(DisplayDialogArgs args)
    {
        var now = DateTime.UtcNow;
        var zone = TimeZoneInfo.Local;
        var text = LocalTimeText.Rewrite(args.Text ?? string.Empty, now, zone);
        List<string>? options = null;
        var changed = !ReferenceEquals(text, args.Text);

        if (args.Options is not null)
        {
            options = new List<string>(args.Options.Count);

            foreach (var option in args.Options)
            {
                var rewritten = LocalTimeText.Rewrite(option, now, zone);
                changed |= !ReferenceEquals(rewritten, option);
                options.Add(rewritten);
            }
        }

        return changed ? args with { Text = text, Options = options ?? args.Options } : args;
    }

    /// <summary>
    ///     Returns a copy of <paramref name="args" /> with UTC timestamps rewritten to local time for display.
    ///     Only the menu text and option texts change; responses send pursuit ids, never option text.
    /// </summary>
    private static DisplayMenuArgs WithLocalTimes(DisplayMenuArgs args)
    {
        var now = DateTime.UtcNow;
        var zone = TimeZoneInfo.Local;
        var text = LocalTimeText.Rewrite(args.Text, now, zone);
        List<(string Text, ushort Pursuit)>? options = null;
        var changed = !ReferenceEquals(text, args.Text);

        if (args.Options is not null)
        {
            options = new List<(string Text, ushort Pursuit)>(args.Options.Count);

            foreach (var (optionText, pursuit) in args.Options)
            {
                var rewritten = LocalTimeText.Rewrite(optionText, now, zone);
                changed |= !ReferenceEquals(rewritten, optionText);
                options.Add((rewritten, pursuit));
            }
        }

        return changed ? args with { Text = text, Options = options ?? args.Options } : args;
    }

    /// <summary>
    ///     Re-applies chant data to all occupied skill/spell slots. Call after PlayerData becomes available (first
    ///     DisplayAisling for the player).
    /// </summary>
    public static void ReloadChants()
    {
        InvalidateChantCache();

        for (byte i = 1; i <= SpellBook.MAX_SLOTS; i++)
        {
            var spell = SpellBook.GetSlot(i);

            if (spell.IsOccupied)
            {
                var chants = LookupSpellChants(spell.AbilityName);

                SpellBook.SetSlot(
                    i,
                    spell.Sprite,
                    spell.Name,
                    spell.SpellType,
                    spell.Prompt,
                    spell.CastLines,
                    chants);
            }
        }

        for (byte i = 1; i <= SkillBook.MAX_SLOTS; i++)
        {
            var skill = SkillBook.GetSlot(i);

            if (skill.IsOccupied)
            {
                var chant = LookupSkillChant(skill.AbilityName);

                SkillBook.SetSlot(
                    i,
                    skill.Sprite,
                    skill.Name,
                    chant);
            }
        }
    }

    /// <summary>
    ///     Removes an entity from tracking.
    /// </summary>
    public static void RemoveEntity(uint id)
    {
        Entities.Remove(id);
        GuildCloakLooks.Remove(id);
        HeldPlushLooks.Remove(id);
        PumpkinLooks.Remove(id);
        EntityLanterns.Remove(id);
        EntityLooks.Remove(id);
        Causeway.Rides.Forget(id);
        SortVersion++;
    }


    /// <summary>Records which design a player's guild cloak shows, and updates their appearance so they are redrawn.</summary>
    public static void ApplyGuildCloakLook(uint entityId, int designId)
    {
        GuildCloakLooks[entityId] = designId;

        if (Entities.TryGetValue(entityId, out var entity)
            && entity.Appearance is { } appearance
            && (appearance.GuildCloakDesignId != designId))
            entity.Appearance = appearance with { GuildCloakDesignId = designId };
    }

    /// <summary>
    ///     Records the Plush a player holds (null = none), and updates their appearance so they are redrawn. The look is
    ///     drawn weaponless, so a Plush never holds another Plush.
    /// </summary>
    public static void ApplyHeldPlushLook(uint entityId, PlushLook? look)
    {
        HeldPlush? plush = null;

        if (look is null)
            HeldPlushLooks.Remove(entityId);
        else
            HeldPlushLooks[entityId] = plush = new HeldPlush(ToAppearance(look));

        if (Entities.TryGetValue(entityId, out var entity) && entity.Appearance is { } appearance)
            entity.Appearance = appearance with { HeldPlush = plush };
    }

    /// <summary>Records a pumpkin's look and gives a lit pumpkin its light.</summary>
    public static void ApplyPumpkinLook(uint entityId, PumpkinLookState state, byte[]? grid)
    {
        PumpkinLooks.Apply(entityId, state, grid);

        if (Entities.TryGetValue(entityId, out var entity))
            entity.LanternSize = LanternFor(entityId);
    }

    /// <summary>Records a light the server has given a non-player entity, and lights (or darkens) it.</summary>
    public static void ApplyEntityLantern(uint entityId, LanternSize lanternSize)
    {
        if (lanternSize == LanternSize.None)
            EntityLanterns.Remove(entityId);
        else
            EntityLanterns[entityId] = lanternSize;

        if (Entities.TryGetValue(entityId, out var entity) && (entity.Type == ClientEntityType.Creature))
            entity.LanternSize = LanternFor(entityId);
    }

    /// <summary>Records how the server says one entity should be drawn (size and whether it floats).</summary>
    public static void ApplyEntityLook(EntityLookArgs args)
    {
        if (args.IsDefault)
        {
            EntityLooks.Remove(args.EntityId);

            return;
        }

        //ignore looks for entities that are not tracked (stale packets for despawned or never-seen entities).
        //the local player's own id counts as known even before its display packet arrives.
        if (!Entities.ContainsKey(args.EntityId) && (args.EntityId != PlayerEntityId))
            return;

        EntityLooks[args.EntityId] = args;
    }

    /// <summary>
    ///     A creature's light: the larger of a lit pumpkin's and one the server set with EntityLantern.
    /// </summary>
    public static LanternSize LanternFor(uint entityId)
    {
        var pumpkin = PumpkinLookStore.LanternFor(PumpkinLooks.Get(entityId));
        var lantern = EntityLanterns.GetValueOrDefault(entityId, LanternSize.None);

        return (LanternSize)Math.Max((byte)pumpkin, (byte)lantern);
    }

    /// <summary>
    ///     Subscribes to ConnectionManager events and routes them to state mutations.
    ///     Call once at startup after ConnectionManager is constructed.
    /// </summary>
    public static void SubscribeTo(ConnectionManager connection)
    {
        connection.OnAddSkillToPane += args =>
        {
            var chant = LookupSkillChant(args.Skill.PanelName);

            SkillBook.SetSlot(
                args.Skill.Slot,
                args.Skill.Sprite,
                args.Skill.PanelName,
                chant);
        };

        connection.OnRemoveSkillFromPane += args => SkillBook.ClearSlot(args.Slot);

        connection.OnEntityLantern += args => ApplyEntityLantern(args.EntityId, args.LanternSize);
        connection.OnEntityLook += args => ApplyEntityLook(args);
        connection.OnHeldPlushLook += args => ApplyHeldPlushLook(args.Id, args.Look);

        connection.OnAddSpellToPane += args =>
        {
            var chants = LookupSpellChants(args.Spell.PanelName);

            SpellBook.SetSlot(
                args.Spell.Slot,
                args.Spell.Sprite,
                args.Spell.PanelName,
                args.Spell.SpellType,
                args.Spell.Prompt,
                args.Spell.CastLines,
                chants);
        };

        connection.OnSetSpellTargetFilter += args => SpellBook.SetTargetFilter(args.Slot, (SpellTargetFilter)args.Filter);

        connection.OnRemoveSpellFromPane += args => SpellBook.ClearSlot(args.Slot);

        connection.OnCooldown += args =>
        {
            if (args.IsSkill)
                SkillBook.SetCooldown(args.Slot, args.CooldownSecs);
            else
                SpellBook.SetCooldown(args.Slot, args.CooldownSecs);
        };

        //inventory
        connection.OnAddItemToPane += args => Inventory.SetSlot(
            args.Item.Slot,
            args.Item.Sprite,
            args.Item.Color,
            args.Item.Name,
            args.Item.Stackable,
            args.Item.Count ?? 0,
            args.Item.MaxDurability,
            args.Item.CurrentDurability,
            args.Item.PortraitHash,
            args.Item.PortraitPainter);

        connection.OnRemoveItemFromPane += args => Inventory.ClearSlot(args.Slot);

        //equipment
        connection.OnEquipment += args => Equipment.SetSlot(
            args.Slot,
            args.Item.Sprite,
            args.Item.Color,
            args.Item.Name,
            args.Item.MaxDurability,
            args.Item.CurrentDurability);

        connection.OnDisplayUnequip += args => Equipment.ClearSlot(args.EquipmentSlot);

        //attributes (stats, hp/mp, etc.) — gold also routed to inventory
        connection.OnAttributes += args =>
        {
            Attributes.Update(args);
            Inventory.SetGold(args.Gold);
        };

        //exchange
        connection.OnDisplayExchange += args =>
        {
            switch (args.ExchangeResponseType)
            {
                case ExchangeResponseType.StartExchange:
                    Exchange.Start(args.OtherUserId!.Value, args.OtherUserName);

                    break;

                case ExchangeResponseType.RequestAmount:
                    if (args.FromSlot.HasValue)
                        Exchange.RequestAmount(args.FromSlot.Value);

                    break;

                case ExchangeResponseType.AddItem:
                    if (args is { RightSide: not null, ExchangeIndex: not null, ItemSprite: not null })
                        Exchange.AddItem(
                            args.RightSide.Value,
                            args.ExchangeIndex.Value,
                            args.ItemSprite.Value,
                            args.ItemColor ?? DisplayColor.Default,
                            args.ItemName,
                            args.ItemPortraitHash,
                            args.ItemPortraitPainter);

                    break;

                case ExchangeResponseType.SetGold:
                    if (args is { RightSide: not null, GoldAmount: not null })
                        Exchange.SetGold(args.RightSide.Value, args.GoldAmount.Value);

                    break;

                case ExchangeResponseType.Accept:
                    if (args.PersistExchange == true)
                        Exchange.SetOtherAccepted();
                    else
                        Exchange.Close(args.Message);

                    break;

                case ExchangeResponseType.Cancel:
                    Exchange.Close(args.Message);

                    break;
            }
        };

        //npc dialog/menu (UTC timestamps become local time for display only; responses send indices/pursuits)
        connection.OnDisplayDialog += args => NpcInteraction.ShowDialog(WithLocalTimes(args));
        connection.OnDisplayMenu += args => NpcInteraction.ShowMenu(WithLocalTimes(args));

        //board/mail
        connection.OnDisplayBoard += args =>
        {
            switch (args.Type)
            {
                case BoardOrResponseType.BoardList:
                    if (args.Boards is not null)
                        Board.ShowBoardList(args.Boards);

                    break;

                case BoardOrResponseType.PublicBoard or BoardOrResponseType.MailBoard:
                    Board.IsBoardListPending = false;

                    if (args.Board is not null)
                    {
                        var isPublic = args.Type == BoardOrResponseType.PublicBoard;

                        var entries = args.Board
                                          .Posts
                                          .Select(p => new MailEntry(
                                              p.PostId,
                                              p.Author,
                                              p.MonthOfYear,
                                              p.DayOfMonth,
                                              p.Subject,
                                              p.IsHighlighted))
                                          .ToList();

                        if (args.StartPostId.HasValue)
                            Board.AppendPosts(entries);
                        else
                            Board.ShowPostList(args.Board.BoardId, entries, isPublic);
                    }

                    break;

                case BoardOrResponseType.PublicPost or BoardOrResponseType.MailPost:
                    if (args.Post is not null)
                    {
                        if (args.Post.PostId == 0)
                        {
                            Board.HandleResponse("No such post.", false);

                            break;
                        }

                        Board.ShowPost(
                            args.Post.PostId,
                            args.Post.Author,
                            args.Post.MonthOfYear,
                            args.Post.DayOfMonth,
                            args.Post.Subject,
                            args.Post.Message,
                            args.EnablePrevBtn);
                    }

                    break;

                case BoardOrResponseType.SubmitPostResponse
                     or BoardOrResponseType.DeletePostResponse
                     or BoardOrResponseType.HighlightPostResponse:
                    if (args.ResponseMessage is not null)
                        Board.HandleResponse(args.ResponseMessage, args.Success is true);

                    break;
            }
        };

        //group invite
        connection.OnDisplayGroupInvite += args => GroupInvite.Set(args);

        //world list (online players)
        connection.OnWorldList += args =>
        {
            var entries = args.CountryList
                              .Select(m => new WorldListEntry(
                                  m.Name,
                                  m.Title,
                                  m.BaseClass,
                                  m.IsMaster,
                                  m.IsGuilded,
                                  m.Color,
                                  m.SocialStatus,
                                  m.AdvClass,
                                  m.Continent,
                                  m.HasAbility,
                                  m.EmblemArt,
                                  m.EmblemName,
                                  m.GuildEmblemId))
                              .ToList();

            WorldList.Update(entries, args.WorldMemberCount);
        };

        connection.OnEmblemBook += args => EmblemBook.Apply(args, DateTime.UtcNow);

        //poll
        connection.OnPoll += args => Poll.Apply(args);

        //prize emotes — subscribed here rather than in WorldScreen so the login-time packet lands in
        //state even though WorldScreen does not exist yet during world entry (same reason entity
        //tracking is wired in ChaosGame). the Changed event redraws any open wheel or catalog.
        connection.OnEmoteUnlocks += args => EmoteUnlocks.Replace(args.BodyAnimations);
    }

    /// <summary>
    ///     Advances all active spell/effect animations and cooldown timers by the given elapsed time.
    /// </summary>
    public static void UpdateEffects(float elapsedMs)
    {
        SkillBook.Update(elapsedMs);
        SpellBook.Update(elapsedMs);

        EffectSpawner.Advance(ActiveEffects, ActiveProjectiles, elapsedMs, GetEntity);

        for (var i = DyingEffects.Count - 1; i >= 0; i--)
        {
            var dying = DyingEffects[i];
            dying.Update(elapsedMs);

            if (dying.IsComplete)
            {
                dying.Dispose();
                DyingEffects.RemoveAt(i);
            }
        }
    }
}
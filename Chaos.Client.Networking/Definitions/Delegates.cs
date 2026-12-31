#region
using Chaos.Geometry.Abstractions.Definitions;
using Chaos.Networking.Entities.Client;
using Chaos.Networking.Entities.Server;
#endregion

namespace Chaos.Client.Networking.Definitions;

#region GameClient Delegates
/// <summary>
///     Fired when the client is disconnected from the server.
/// </summary>
public delegate void DisconnectedHandler();

/// <summary>
///     Fired when a packet is received that is not handled internally (heartbeat/sync).
/// </summary>
public delegate void PacketReceivedHandler(ServerPacket packet);
#endregion

#region ConnectionManager Delegates
/// <summary>
///     Fired when the connection state changes.
/// </summary>
public delegate void ConnectionStateChangedHandler(ConnectionState oldState, ConnectionState newState);

/// <summary>
///     Fired when an error occurs during connection or handshake.
/// </summary>
public delegate void ConnectionErrorHandler(string message);

/// <summary>
///     Fired when a casting animation should be cancelled.
/// </summary>
public delegate void CancelCastingHandler();

/// <summary>
///     Fired when the server confirms the player's own walk.
/// </summary>
public delegate void ClientWalkResponseHandler(Direction direction, int oldX, int oldY);

/// <summary>
///     Fired when the server refuses the player's own walk, with the tile and facing it really has.
/// </summary>
public delegate void WalkRejectHandler(int x, int y, Direction direction);

/// <summary>
///     Fired when another entity changes facing direction.
/// </summary>
public delegate void CreatureTurnHandler(uint sourceId, Direction direction);

/// <summary>
///     Fired when another entity walks.
/// </summary>
public delegate void CreatureWalkHandler(uint sourceId, int oldX, int oldY, Direction direction);

/// <summary>
///     Fired when the player's location changes.
/// </summary>
public delegate void LocationChangedHandler(int x, int y);

/// <summary>
///     Fired when a map change is about to begin.
/// </summary>
public delegate void MapChangePendingHandler();

/// <summary>
///     Fired when the server signals that map loading is complete.
/// </summary>
public delegate void MapLoadCompleteHandler();

/// <summary>
///     Fired when a redirect is received and the client needs to connect to a new server.
/// </summary>
public delegate void RedirectReceivedHandler(RedirectInfo info);

/// <summary>
///     Fired when a viewport refresh response is received.
/// </summary>
public delegate void RefreshResponseHandler();

/// <summary>
///     Fired when an entity is removed from the viewport.
/// </summary>
public delegate void RemoveEntityHandler(uint entityId);

/// <summary>
///     Fired when the lobby handshake completes and the server table is received.
/// </summary>
public delegate void ServerTableReceivedHandler(ServerTableData data);

/// <summary>
///     Fired when the server assigns the local player's entity ID during world entry.
/// </summary>
public delegate void UserIdHandler(uint userId, Chaos.DarkAges.Definitions.BaseClass baseClass);

/// <summary>
///     Fired when world entry is complete and all essential data has been received.
/// </summary>
public delegate void WorldEntryCompleteHandler();

/// <summary>
///     Fired when the server requests the player's portrait and profile text.
/// </summary>
public delegate void EditableProfileRequestHandler();
#endregion

#region ConnectionManager Args-Based Delegates
/// <summary>
///     Fired when an item is added to the inventory pane.
/// </summary>
public delegate void AddItemToPaneHandler(AddItemToPaneArgs args);

/// <summary>
///     Fired when a skill is added to the skill pane.
/// </summary>
public delegate void AddSkillToPaneHandler(AddSkillToPaneArgs args);

/// <summary>
///     Fired when a spell is added to the spell pane.
/// </summary>
public delegate void AddSpellToPaneHandler(AddSpellToPaneArgs args);

/// <summary>
///     Fired when a spell/effect animation should play.
/// </summary>
public delegate void AnimationHandler(AnimationArgs args);

/// <summary>
///     Fired when player attributes are updated.
/// </summary>
public delegate void AttributesHandler(AttributesArgs args);

/// <summary>
///     Fired when a body animation is triggered on an entity.
/// </summary>
public delegate void BodyAnimationHandler(BodyAnimationArgs args);

/// <summary>
///     Fired when a skill or spell cooldown starts.
/// </summary>
public delegate void CooldownHandler(CooldownArgs args);

/// <summary>
///     Fired when a bulletin board should be displayed.
/// </summary>
public delegate void DisplayBoardHandler(DisplayBoardArgs args);

/// <summary>
///     Fired when an NPC dialog should be displayed.
/// </summary>
public delegate void DisplayDialogHandler(DisplayDialogArgs args);

/// <summary>
///     Fired when an editable notepad should be displayed.
/// </summary>
public delegate void DisplayEditableNotepadHandler(DisplayEditableNotepadArgs args);

/// <summary>
///     Fired when an exchange/trade window should be displayed.
/// </summary>
public delegate void DisplayExchangeHandler(DisplayExchangeArgs args);

/// <summary>
///     Fired when a group invite is received.
/// </summary>
public delegate void DisplayGroupInviteHandler(DisplayGroupInviteArgs args);

/// <summary>
///     Fired when an NPC menu should be displayed.
/// </summary>
public delegate void DisplayMenuHandler(DisplayMenuArgs args);

/// <summary>
///     Fired when a public chat message is displayed.
/// </summary>
public delegate void DisplayPublicMessageHandler(DisplayPublicMessageArgs args);

/// <summary>
///     Fired when a read-only notepad should be displayed.
/// </summary>
public delegate void DisplayReadonlyNotepadHandler(DisplayReadonlyNotepadArgs args);

/// <summary>
///     Fired when an aisling display is received.
/// </summary>
public delegate void DisplayAislingHandler(DisplayAislingArgs args);

/// <summary>
///     Fired when an equipment slot is cleared.
/// </summary>
public delegate void DisplayUnequipHandler(DisplayUnequipArgs args);

/// <summary>
///     Fired when a visible entity (non-aisling) is received.
/// </summary>
public delegate void DisplayVisibleEntitiesHandler(DisplayVisibleEntitiesArgs args);

/// <summary>
///     Fired when an entity's tint color is set.
/// </summary>
public delegate void SetEntityTintHandler(SetEntityTintArgs args);

/// <summary>
///     Fired when an entity's current steps-per-second override changes (mount tier, arena speed effects,
///     etc). Also fires whenever the entity becomes visible, so newly-visible entities get their current
///     speed immediately.
/// </summary>
public delegate void SetEntitySpeedHandler(SetEntitySpeedArgs args);

/// <summary>
///     Fired when an entity's remaining damage-absorption barrier changes, or when the entity becomes visible.
///     A <c>Remaining</c> of 0 means the entity has no barrier.
/// </summary>
public delegate void SetEntityBarrierHandler(SetEntityBarrierArgs args);

/// <summary>
///     Fired when the server reports which song is playing and its Harmony.
/// </summary>
public delegate void SetSongStateHandler(SetSongStateArgs args);

/// <summary>
///     Raised when the server reports the Plague Doctor's current Ichor.
/// </summary>
public delegate void SetIchorStateHandler(SetIchorStateArgs args);

/// <summary>
///     Raised when the server reports the Berserker's current Rage. Kept separate from
///     <see cref="SetIchorStateHandler" /> despite the identical shape so the client can tell the two class
///     resources apart on display.
/// </summary>
public delegate void SetRageStateHandler(SetRageStateArgs args);

/// <summary>
///     Raised when the server reports the Warlord's current Valor. Its own handler for the same reason
///     <see cref="SetRageStateHandler" /> is: the class resources share one bar and are told apart by which
///     packet arrived.
/// </summary>
public delegate void SetValorStateHandler(SetValorStateArgs args);

/// <summary>
///     Raised when the server reports the Assassin's current Malice. Its own handler for the same reason
///     <see cref="SetRageStateHandler" /> is: the class resources share one bar and are told apart by which
///     packet arrived.
/// </summary>
public delegate void SetMaliceStateHandler(SetMaliceStateArgs args);

/// <summary>
///     Raised when the server reports how much Oxygen the player has left underwater. Not a fifth class resource:
///     oxygen is orthogonal to the class bar and a player can carry both at once, so it drives a bar of its own.
///     Zero is a value to display, not a signal to hide -- an empty bar is the drowning warning.
/// </summary>
public delegate void SetOxygenStateHandler(SetOxygenStateArgs args);

/// <summary>
///     Raised when the server updates the monster tamer's orb bind meter: a catch-chance preview while an orb is
///     readied, each step of a throw, or the meter going away.
/// </summary>
public delegate void SetBindStateHandler(SetBindStateArgs args);

/// <summary>
///     Raised right after every map info with the map's ambient-effect flags -- the <c>MapFlags</c> bits above the
///     single byte map info has room for (blood moon, sandstorm, fireflies, ...).
/// </summary>
public delegate void SetMapEffectsHandler(SetMapEffectsArgs args);

/// <summary>
///     Raised right after every AddSpellToPane with the targets that spell can be cast on (the server's
///     <c>TargetFilter</c> flags).
/// </summary>
public delegate void SetSpellTargetFilterHandler(SetSpellTargetFilterArgs args);

/// <summary>
///     Raised when the server sends a fresh snapshot of the player's group -- every member's name, class, vitals,
///     look and the effects closest to expiring. A whole list every time, so a member who left is simply absent
///     from the next one; an empty list means the player is no longer grouped.
/// </summary>
public delegate void SetGroupStateHandler(SetGroupStateArgs args);

/// <summary>
///     Raised when the server sends where the other group members stand on the player's map instance. A whole list
///     every time; an empty list means no town map pins.
/// </summary>
public delegate void SetGroupPositionsHandler(SetGroupPositionsArgs args);

/// <summary>
///     Fired when the server issues a four-note song call.
/// </summary>
public delegate void SongCallHandler(SongCallArgs args);

/// <summary>
///     Fired when the server sends the player's user options.
/// </summary>
public delegate void UserOptionsHandler(UserOptionsArgs args);

/// <summary>
///     Fired when door states are updated.
/// </summary>
public delegate void DoorHandler(DoorArgs args);

/// <summary>
///     Fired when a status effect is applied or removed.
/// </summary>
public delegate void EffectHandler(EffectArgs args);

/// <summary>
///     Fired when an equipment slot is updated.
/// </summary>
public delegate void EquipmentHandler(EquipmentArgs args);

/// <summary>
///     Fired when a logout response is received.
/// </summary>
public delegate void ExitResponseHandler(ExitResponseArgs args);

/// <summary>
///     Fired after the server forced the client to echo a packet.
/// </summary>
public delegate void ForceClientPacketHandler(ForceClientPacketArgs args);

/// <summary>
///     Fired when an entity's health bar should be displayed.
/// </summary>
public delegate void HealthBarHandler(HealthBarArgs args);

/// <summary>
///     Fired when the ambient light level changes (time of day).
/// </summary>
public delegate void LightLevelHandler(LightLevelArgs args);

/// <summary>
///     Fired when a login control is received (e.g. homepage URL).
/// </summary>
public delegate void LoginControlHandler(LoginControlArgs args);

/// <summary>
///     Fired when a login message is received (success, failure, or informational).
/// </summary>
public delegate void LoginMessageHandler(LoginMessageArgs args);

/// <summary>
///     Fired when a login notice (EULA) is received.
/// </summary>
public delegate void LoginNoticeHandler(LoginNoticeArgs args);

/// <summary>
///     Fired for each row of map data received.
/// </summary>
public delegate void MapDataHandler(MapDataArgs args);

/// <summary>
///     Fired when map info is received, before map data arrives.
/// </summary>
public delegate void MapInfoHandler(MapInfoArgs args);

/// <summary>
///     Fired when metadata is received.
/// </summary>
public delegate void MetaDataHandler(MetaDataArgs args);

/// <summary>
///     Fired when another player's profile is received.
/// </summary>
public delegate void OtherProfileHandler(OtherProfileArgs args);

/// <summary>
///     Fired when a portrait picture is received.
/// </summary>
public delegate void PortraitPictureHandler(PortraitPictureArgs args);

/// <summary>
///     Fired when a painted portrait display is received.
/// </summary>
public delegate void PaintedPortraitDisplayHandler(PaintedPortraitDisplayArgs args);

/// <summary>
///     Fired when an item is removed from the inventory pane.
/// </summary>
public delegate void RemoveItemFromPaneHandler(RemoveItemFromPaneArgs args);

/// <summary>
///     Fired when a skill is removed from the skill pane.
/// </summary>
public delegate void RemoveSkillFromPaneHandler(RemoveSkillFromPaneArgs args);

/// <summary>
///     Fired when a spell is removed from the spell pane.
/// </summary>
public delegate void RemoveSpellFromPaneHandler(RemoveSpellFromPaneArgs args);

/// <summary>
///     Fired when the player's own profile is received.
/// </summary>
public delegate void SelfProfileHandler(SelfProfileArgs args);

/// <summary>
///     Fired when a system message is received (yellow text, overhead, etc.).
/// </summary>
public delegate void ServerMessageHandler(ServerMessageArgs args);

/// <summary>
///     Fired when a sound or music track should play.
/// </summary>
public delegate void SoundHandler(SoundArgs args);

/// <summary>
///     Fired when a world list (online players) is received.
/// </summary>
public delegate void WorldListHandler(WorldListArgs args);

/// <summary>
///     Fired when the world map should be displayed.
/// </summary>
public delegate void WorldMapHandler(WorldMapArgs args);

/// <summary>
///     Fired when a market display packet is received.
/// </summary>
public delegate void MarketDisplayHandler(MarketDisplayArgs args);

/// <summary>
///     Fired when a bank display packet is received.
/// </summary>
public delegate void BankDisplayHandler(BankDisplayArgs args);

/// <summary>
///     Fired when a slot machine display packet is received.
/// </summary>
public delegate void SlotMachineDisplayHandler(SlotMachineDisplayArgs args);

/// <summary>
///     Fired when a wheel (Gilded Spindle) display packet is received.
/// </summary>
public delegate void WheelDisplayHandler(WheelDisplayArgs args);

/// <summary>
///     Fired when a lockpick window display packet is received.
/// </summary>
public delegate void LockpickDisplayHandler(LockpickDisplayArgs args);

/// <summary>
///     Fired when a mount window display packet is received.
/// </summary>
public delegate void MountWindowDisplayHandler(MountWindowDisplayArgs args);

/// <summary>
///     Fired when an effects window display packet is received.
/// </summary>
public delegate void EffectWindowDisplayHandler(EffectWindowDisplayArgs args);

/// <summary>
///     Fired when a guild hall editor display packet is received.
/// </summary>
public delegate void GuildHallEditorDisplayHandler(GuildHallEditorDisplayArgs args);

public delegate void HallBattleDisplayHandler(HallBattleDisplayArgs args);

/// <summary>
///     Fired when a fishing window display packet is received.
/// </summary>
public delegate void FishingDisplayHandler(FishingDisplayArgs args);

/// <summary>
///     Fired when a carving rubbing display packet is received.
/// </summary>
public delegate void CarvingRubbingDisplayHandler(CarvingRubbingDisplayArgs args);

public delegate void TurkeyShootDisplayHandler(TurkeyShootDisplayArgs args);
public delegate void BrassRingDisplayHandler(BrassRingDisplayArgs args);

public delegate void CannonFairDisplayHandler(CannonFairDisplayArgs args);

/// <summary>
///     Fired when a Pumpkin Carving window display packet is received.
/// </summary>
public delegate void PumpkinCarvingDisplayHandler(PumpkinCarvingDisplayArgs args);

/// <summary>
///     Fired when a Pumpkin Carving pumpkin look is received.
/// </summary>
public delegate void PumpkinLookHandler(PumpkinLookArgs args);

public delegate void EntityLanternHandler(EntityLanternArgs args);
public delegate void EntityLookHandler(EntityLookArgs args);

/// <summary>
///     Fired when the quest log list is received.
/// </summary>
public delegate void QuestLogDisplayHandler(QuestLogDisplayArgs args);

/// <summary>
///     Fired when the server asks the client to open its hotkey help.
/// </summary>
public delegate void HotkeyHelpOpenHandler();

/// <summary>
///     Fired when a poker table display packet is received.
/// </summary>
public delegate void PokerTableDisplayHandler(PokerTableDisplayArgs args);

/// <summary>
///     Fired when a beauty shop display packet is received.
/// </summary>
public delegate void BeautyShopDisplayHandler(BeautyShopDisplayArgs args);

/// <summary>
///     Fired when a dye shop display packet is received.
/// </summary>
public delegate void DyeShopDisplayHandler(DyeShopDisplayArgs args);

/// <summary>
///     Fired when a fitting room display packet is received.
/// </summary>
public delegate void FittingRoomDisplayHandler(FittingRoomDisplayArgs args);


public delegate void BugReportOpenHandler(BugReportOpenArgs args);

/// <summary>
///     Fired when the Theatre's lighting setup arrives.
/// </summary>
public delegate void StageLightingStateHandler(StageLightingStateArgs args);
public delegate void CinemaStateHandler(CinemaStateArgs args);

public delegate void MirrorLayoutHandler(MirrorLayoutArgs args);

public delegate void TumbleTowerStateHandler(TumbleTowerStateArgs args);

public delegate void DrownedCausewayStateHandler(DrownedCausewayStateArgs args);

public delegate void GlassWayStateHandler(GlassWayStateArgs args);

public delegate void MirrorDoubleHandler(MirrorDoubleArgs args);

/// <summary>
///     Fired when the server opens, updates or closes the Stage Lighting window.
/// </summary>
public delegate void StageLightingBoardHandler(StageLightingBoardArgs args);


/// <summary>Handles the guild cloak editor opening or its status line changing.</summary>
public delegate void GuildCloakEditorHandler(GuildCloakEditorArgs args);

/// <summary>Handles which design one player's guild cloak shows.</summary>
public delegate void GuildCloakLookHandler(GuildCloakLookArgs args);

/// <summary>Handles one approved guild cloak design arriving.</summary>
public delegate void GuildCloakDesignHandler(GuildCloakDesignArgs args);

/// <summary>Handles the player's emblem book arriving.</summary>
public delegate void EmblemBookHandler(EmblemBookArgs args);

/// <summary>Handles the guild cloak review list opening or changing.</summary>
public delegate void GuildCloakReviewListHandler(GuildCloakReviewListArgs args);

public delegate void TownImportBoardHandler(TownImportBoardArgs args);

public delegate void TownImportAdminHandler(TownImportAdminArgs args);

/// <summary>Handles the ballot window opening or refreshing.</summary>
public delegate void TownBallotHandler(TownBallotArgs args);

/// <summary>Handles the Arena Host Panel opening, refreshing or closing.</summary>
public delegate void ArenaHostDisplayHandler(ArenaHostDisplayArgs args);

/// <summary>Handles the crafting windows opening, refreshing, showing progress or closing.</summary>
public delegate void CraftingDisplayHandler(CraftingDisplayArgs args);

/// <summary>Handles the commission board window opening or refreshing.</summary>
public delegate void CommissionBoardDisplayHandler(CommissionBoardDisplayArgs args);

/// <summary>Handles a native Battleworld lobby display packet: snapshot, open, close, notice, scoreboard or records.</summary>
public delegate void BattleworldDisplayHandler(BattleworldDisplayArgs args);

/// <summary>Handles a card binder snapshot, an opened pack, or the card windows closing.</summary>
public delegate void TcgCollectionDisplayHandler(TcgCollectionDisplayArgs args);

/// <summary>Handles a ranked queue update, a ready check, ranked info, or a ranked result.</summary>
public delegate void TcgRankedDisplayHandler(TcgRankedDisplayArgs args);

/// <summary>Handles a card challenge, an offer, or the challenge windows closing.</summary>
public delegate void TcgDisplayHandler(TcgDisplayArgs args);

/// <summary>Handles a stable catalog, a snapshot, or the stable window closing.</summary>
public delegate void TamerDisplayHandler(TamerDisplayArgs args);

/// <summary>Handles one battle part: a start, events, or end.</summary>
public delegate void TamerBattleDisplayHandler(TamerBattleDisplayArgs args);

/// <summary>
///     Fired when a tamer packet fails to decode, so the UI can warn that the client is out of date for the tamer feature.
/// </summary>
public delegate void TamerClientOutOfDateHandler();

/// <summary>Handles a Mileth College window opening, refreshing or getting an answer, or a picture part arriving.</summary>
public delegate void CollegeDisplayHandler(CollegeDisplayArgs args);

/// <summary>A town contest window or a town song to play.</summary>
public delegate void TownContestDisplayHandler(TownContestDisplayArgs args);

/// <summary>The town banner posts on the current map, replacing the ones the client has.</summary>
public delegate void TownBannerPostsHandler(TownBannerPostsArgs args);

/// <summary>The learn-ability popup for a skill or spell offered in the current NPC dialog.</summary>
public delegate void LearnAbilityDisplayHandler(LearnAbilityDisplayArgs args);

/// <summary>Handles one season of the Endless Tower leaderboard arriving.</summary>
public delegate void TowerLeaderboardHandler(TowerLeaderboardArgs args);

/// <summary>Handles the guild emblem editor opening or its status line changing.</summary>
public delegate void GuildEmblemEditorHandler(GuildEmblemEditorArgs args);

/// <summary>Handles one approved guild emblem design arriving.</summary>
public delegate void GuildEmblemDesignHandler(GuildEmblemDesignArgs args);

/// <summary>Handles when a chat translation is received.</summary>
public delegate void ChatTranslationHandler(ChatTranslationArgs args);
/// <summary>Fired when the kart track layout arrives.</summary>
public delegate void KartTrackLayoutReceivedHandler(KartTrackLayoutArgs args);

/// <summary>Fired when a kart race snapshot arrives.</summary>
public delegate void KartSnapshotReceivedHandler(KartSnapshotArgs args);

/// <summary>Fired when a kart race event arrives.</summary>
public delegate void KartRaceEventReceivedHandler(KartRaceEventArgs args);
#endregion

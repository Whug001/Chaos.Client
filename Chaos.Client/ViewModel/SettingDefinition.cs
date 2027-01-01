#region
using Chaos.Client.Collections;
using Chaos.Client.Networking;
using Chaos.Client.Systems;
using Chaos.DarkAges.Definitions;
#endregion

namespace Chaos.Client.ViewModel;

public enum SettingSection
{
    Display,
    MapEffects,
    DamageNumbers,
    Sound,
    Cinema,
    Interaction,
    Hotbars,
    Hotbar1,
    Hotbar2,
    Hotbar3,
    Hotbar4,
    Chat
}

/// <summary>
///     The F4 window's left-hand categories, in display order. Each category holds one or more
///     <see cref="SettingSection" />s; every section belongs to exactly one category.
/// </summary>
public enum SettingPanelCategory
{
    Display,
    MapEffects,
    DamageNumbers,
    SoundAndFilm,
    Controls,
    Hotbars,
    Chat
}

public enum SettingCategory
{
    /// <summary>Toggled on the server via opcode 0x1B; value updates when the server responds.</summary>
    ServerOption,

    /// <summary>Persisted locally to Darkages.cfg; flips immediately.</summary>
    ClientLocal,

    /// <summary>Server-authoritative via a dedicated opcode (group recruiting / ToggleGroup); value updates on server response.</summary>
    ServerAuthoritativeLocal
}

/// <summary>
///     How wide a setting renders in the F4 layout. <see cref="Half" /> cells pair into the two-column
///     grid; <see cref="Full" /> cells take a whole row (used by wide widgets and over-long labels).
/// </summary>
public enum SettingSpan
{
    /// <summary>Occupies one column; two Half cells share a row.</summary>
    Half,

    /// <summary>Occupies the full row width.</summary>
    Full
}

public enum SettingKey
{
    ShowBodyAnimations,
    PriorityAnimations,
    HideEnemyHealthBars,
    ShowFriendlyNametags,
    SmoothScrolling,
    MaxEffectAnimations,
    ListenToHitSounds,
    WhisperSound,
    LockGear,
    AllowExchanges,
    AutoAcceptGroupInvites,
    AllowGroupInvites,
    ClickCharacterProfile,
    DoubleTapForAltPanels,
    NpcRecordChat,
    Resolution,
    CooldownNumbers,
    ShowAbilityLevels,
    ShowQuestTracker,
    FlashQuestLightOnNewQuests,
    GroupPanel,
    TransparentGroupPanel,
    DamageNumbersEnabled,
    DamageNumbersOnAislings,
    HealNumbersOnAislings,
    DamageNumbersOnNpcs,
    HealNumbersOnNpcs,
    DamageNumberSize,
    DamageNumbersMyOutputOnly,
    GroundTargetSnapToEntity,
    ChatFilterMode,
    HasConfiguredChatFilter,
    ChatLanguage,
    HideLightning,
    HideRain,
    HideBloodMoon,
    HideSandstorm,
    HideFrost,
    HideBlizzard,
    HideConfetti,
    HideBalloons,
    HideBats,
    HideGhosts,
    HideHarvestMoon,
    HideFrostedEdges,
    HideTinselGlitter,
    ReduceTumbleMotion,
    ReduceZoneEffects,
    TabTargeting,
    ToggleGroupHighlight,
    HideOwnBodyAnimations,
    SolidHotbars,
    Hotbar1Visible,
    Hotbar1Vertical,
    Hotbar1Slots,
    Hotbar2Visible,
    Hotbar2Vertical,
    Hotbar2Slots,
    Hotbar3Visible,
    Hotbar3Vertical,
    Hotbar3Slots,
    Hotbar4Visible,
    Hotbar4Vertical,
    Hotbar4Slots,
    Hotbar1Locked,
    Hotbar1Dock,
    Hotbar2Locked,
    Hotbar2Dock,
    Hotbar3Locked,
    Hotbar3Dock,
    Hotbar4Locked,
    Hotbar4Dock,
    CinemaVolume,
    CinemaMute,
    CinemaHideVideo,
    CinemaLowerMusic,
    FrameRate,
    ShowCustomChatBubbles,
    PlainLooks,
    KeepTormentOrBlessing
}

/// <summary>
///     Declarative description of a single F4 setting. For <see cref="SettingCategory.ServerOption" /> the
///     <see cref="UserOption" /> is set; for client-local settings the <see cref="Get" />/<see cref="Set" /> hooks read/write
///     <see cref="ClientSettings" />; for <see cref="SettingCategory.ServerAuthoritativeLocal" /> the
///     <see cref="OnServerToggle" /> hook sends the setting's dedicated packet (the value still arrives via the server's
///     response, never flipped locally).
/// </summary>
public sealed record SettingDefinition(
    SettingKey Key,
    string Label,
    SettingSection Section,
    SettingCategory Category,
    UserOption? UserOption = null,
    Func<bool>? Get = null,
    Action<bool>? Set = null,
    Action<ConnectionManager>? OnServerToggle = null,
    SettingSpan Span = SettingSpan.Half,
    IReadOnlyList<string>? Choices = null, //non-null ⇒ rendered as a dropdown instead of a checkbox
    Func<int>? GetChoice = null,           //current selected index (dropdown only)
    Action<int>? SetChoice = null,         //called with the new index on selection (dropdown only)
    SettingKey? GatedBy = null,            //non-null ⇒ this setting is enabled only while GatedBy's value is true
    Func<int>? GetSliderValue = null,      //non-null ⇒ rendered as a 0–10 slider instead of a checkbox
    Action<int>? SetSliderValue = null,    //called with the new value on slider change (slider only)
    bool Hidden = false,                   //true ⇒ synced state with no control; F4 never draws a row for it
    IReadOnlyList<string>? Help = null);   //non-null ⇒ help paragraphs drawn (word-wrapped, dim) under the row

/// <summary>
///     The single ordered source of truth for the F4 settings, replacing the old fixed 20-slot magic-index model.
/// </summary>
public static class SettingDefinitions
{
    public static IReadOnlyList<SettingDefinition> All { get; } =
    [
        //── Display ──
        new(
            SettingKey.Resolution,
            "Resolution",
            SettingSection.Display,
            SettingCategory.ClientLocal,
            Span: SettingSpan.Full,
            Choices: DisplaySettings.OptionLabels,
            GetChoice: () => (int)ClientSettings.ScreenMode,
            SetChoice: DisplaySettings.Apply),
        new(
            SettingKey.FrameRate,
            "Frame rate",
            SettingSection.Display,
            SettingCategory.ClientLocal,
            Span: SettingSpan.Full,
            Choices: FrameRateSettings.OptionLabels,
            GetChoice: () => (int)ClientSettings.FrameRateMode,
            SetChoice: FrameRateSettings.Apply),
        new(SettingKey.ShowBodyAnimations, "Show body animations", SettingSection.Display, SettingCategory.ServerOption, UserOption.ShowBodyAnimations),
        new(
            SettingKey.HideOwnBodyAnimations,
            "Hide my own body animations",
            SettingSection.Display,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.HideOwnBodyAnimations,
            Set: v => ClientSettings.HideOwnBodyAnimations = v),
        new(SettingKey.PriorityAnimations, "Priority animations", SettingSection.Display, SettingCategory.ServerOption, UserOption.PriorityAnimations),
        new(SettingKey.HideEnemyHealthBars, "Hide enemy health bars", SettingSection.Display, SettingCategory.ServerOption, UserOption.HideEnemyHealthBars),
        new(SettingKey.ShowFriendlyNametags, "Always show friendly nametags", SettingSection.Display, SettingCategory.ServerOption, UserOption.AlwaysShowFriendlyNametags),
        new(SettingKey.PlainLooks, "Hide others' cosmetic gear", SettingSection.Display, SettingCategory.ServerOption, UserOption.PlainLooks),
        new(
            SettingKey.SmoothScrolling,
            "Smooth screen scrolling",
            SettingSection.Display,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.ScrollLevel > 0,
            Set: v => ClientSettings.ScrollLevel = v ? 1 : 0),
        new(
            SettingKey.CooldownNumbers,
            "Cooldown numbers",
            SettingSection.Display,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.CooldownNumbersEnabled,
            Set: v => ClientSettings.CooldownNumbersEnabled = v),
        new(
            SettingKey.ShowAbilityLevels,
            "Show skill and spell levels",
            SettingSection.Display,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.ShowAbilityLevels,
            Set: v => ClientSettings.ShowAbilityLevels = v),
        new(
            SettingKey.ShowQuestTracker,
            "Show quest tracker",
            SettingSection.Display,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.ShowQuestTracker,
            Set: v => ClientSettings.ShowQuestTracker = v),
        new(
            SettingKey.FlashQuestLightOnNewQuests,
            "Flash quest light on new quests",
            SettingSection.Display,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.FlashQuestLightOnNewQuests,
            Set: v => ClientSettings.FlashQuestLightOnNewQuests = v),
        new(
            SettingKey.GroupPanel,
            "Show group panels",
            SettingSection.Display,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.GroupPanelEnabled,
            Set: v => ClientSettings.GroupPanelEnabled = v),
        new(
            SettingKey.TransparentGroupPanel,
            "Transparent group panels",
            SettingSection.Display,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.TransparentGroupPanels,
            Set: v => ClientSettings.TransparentGroupPanels = v,
            GatedBy: SettingKey.GroupPanel),
        new(
            SettingKey.MaxEffectAnimations,
            "Max animations per entity",
            SettingSection.Display,
            SettingCategory.ClientLocal,
            Span: SettingSpan.Full,
            GetSliderValue: () => ClientSettings.MaxEffectAnimationsPerEntity,
            SetSliderValue: v =>
            {
                ClientSettings.MaxEffectAnimationsPerEntity = v;
                ClientSettings.Save();
            }),

        //── Triggering or Unsettling Map Effects ──
        //a ticked box hides the effect on every map, for players who get headaches or migraines from the flicker.
        //MapEffectFilter turns these into the map flags it strips before the weather and ambient renderers see them
        new(
            SettingKey.HideLightning,
            "Disable Lightning",
            SettingSection.MapEffects,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.HideLightning,
            Set: v => ClientSettings.HideLightning = v),
        new(
            SettingKey.HideRain,
            "Disable Rain",
            SettingSection.MapEffects,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.HideRain,
            Set: v => ClientSettings.HideRain = v),
        new(
            SettingKey.HideBloodMoon,
            "Disable Blood Moon",
            SettingSection.MapEffects,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.HideBloodMoon,
            Set: v => ClientSettings.HideBloodMoon = v),
        new(
            SettingKey.HideSandstorm,
            "Disable Sandstorm",
            SettingSection.MapEffects,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.HideSandstorm,
            Set: v => ClientSettings.HideSandstorm = v),
        new(
            SettingKey.HideFrost,
            "Disable Frost",
            SettingSection.MapEffects,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.HideFrost,
            Set: v => ClientSettings.HideFrost = v),
        new(
            SettingKey.HideBlizzard,
            "Disable Blizzard",
            SettingSection.MapEffects,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.HideBlizzard,
            Set: v => ClientSettings.HideBlizzard = v),
        new(
            SettingKey.HideFrostedEdges,
            "Disable Frosted Edges",
            SettingSection.MapEffects,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.HideFrostedEdges,
            Set: v => ClientSettings.HideFrostedEdges = v),
        new(
            SettingKey.HideTinselGlitter,
            "Disable Tinsel Glitter",
            SettingSection.MapEffects,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.HideTinselGlitter,
            Set: v => ClientSettings.HideTinselGlitter = v),
        new(
            SettingKey.HideConfetti,
            "Disable Confetti",
            SettingSection.MapEffects,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.HideConfetti,
            Set: v => ClientSettings.HideConfetti = v),
        new(
            SettingKey.HideBalloons,
            "Disable Balloons",
            SettingSection.MapEffects,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.HideBalloons,
            Set: v => ClientSettings.HideBalloons = v),
        new(
            SettingKey.HideBats,
            "Disable Bats",
            SettingSection.MapEffects,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.HideBats,
            Set: v => ClientSettings.HideBats = v),
        new(
            SettingKey.HideGhosts,
            "Disable Ghosts",
            SettingSection.MapEffects,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.HideGhosts,
            Set: v => ClientSettings.HideGhosts = v),
        new(
            SettingKey.HideHarvestMoon,
            "Disable Harvest Moon",
            SettingSection.MapEffects,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.HideHarvestMoon,
            Set: v => ClientSettings.HideHarvestMoon = v),
        new(
            SettingKey.ReduceTumbleMotion,
            "Reduce Arena Fall Motion",
            SettingSection.MapEffects,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.ReduceTumbleMotion,
            Set: v => ClientSettings.ReduceTumbleMotion = v),

        new(
            SettingKey.ReduceZoneEffects,
            "Reduce Battle Royale Effects",
            SettingSection.MapEffects,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.ReduceZoneEffects,
            Set: v => ClientSettings.ReduceZoneEffects = v),

        //── Damage Numbers ──
        new(
            SettingKey.DamageNumbersEnabled,
            "Enable damage numbers",
            SettingSection.DamageNumbers,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.DamageNumbersEnabled,
            Set: v => ClientSettings.DamageNumbersEnabled = v,
            Span: SettingSpan.Full),
        new(
            SettingKey.DamageNumberSize,
            "Damage number size",
            SettingSection.DamageNumbers,
            SettingCategory.ClientLocal,
            Span: SettingSpan.Full,
            Choices: ["Compact", "Normal", "Large"],
            GetChoice: () => (int)ClientSettings.DamageNumberSize,
            SetChoice: i =>
            {
                ClientSettings.DamageNumberSize = (DamageNumberSize)i;
                ClientSettings.Save();
            },
            GatedBy: SettingKey.DamageNumbersEnabled),
        new(
            SettingKey.DamageNumbersMyOutputOnly,
            "Only show my output",
            SettingSection.DamageNumbers,
            SettingCategory.ServerOption,
            UserOption.DamageNumbersMyOutputOnly,
            Span: SettingSpan.Full,
            GatedBy: SettingKey.DamageNumbersEnabled),
        new(
            SettingKey.DamageNumbersOnAislings,
            "Show Damage on Aislings",
            SettingSection.DamageNumbers,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.ShowDamageNumbersOnAislings,
            Set: v => ClientSettings.ShowDamageNumbersOnAislings = v,
            GatedBy: SettingKey.DamageNumbersEnabled),
        new(
            SettingKey.HealNumbersOnAislings,
            "Show Heals on Aislings",
            SettingSection.DamageNumbers,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.ShowHealNumbersOnAislings,
            Set: v => ClientSettings.ShowHealNumbersOnAislings = v,
            GatedBy: SettingKey.DamageNumbersEnabled),
        new(
            SettingKey.DamageNumbersOnNpcs,
            "Show Damage on NPCs",
            SettingSection.DamageNumbers,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.ShowDamageNumbersOnNpcs,
            Set: v => ClientSettings.ShowDamageNumbersOnNpcs = v,
            GatedBy: SettingKey.DamageNumbersEnabled),
        new(
            SettingKey.HealNumbersOnNpcs,
            "Show Heals on NPCs",
            SettingSection.DamageNumbers,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.ShowHealNumbersOnNpcs,
            Set: v => ClientSettings.ShowHealNumbersOnNpcs = v,
            GatedBy: SettingKey.DamageNumbersEnabled),

        //── Sound ──
        new(SettingKey.ListenToHitSounds, "Listen to hit sounds", SettingSection.Sound, SettingCategory.ServerOption, UserOption.ListenToHitSounds),
        new(SettingKey.WhisperSound, "Sound on whisper", SettingSection.Sound, SettingCategory.ServerOption, UserOption.WhisperSound),

        //── Cinema ──
        new(
            SettingKey.CinemaVolume,
            "Film volume",
            SettingSection.Cinema,
            SettingCategory.ClientLocal,
            Span: SettingSpan.Full,
            GetSliderValue: () => ClientSettings.CinemaVolume / 10,
            SetSliderValue: v =>
            {
                ClientSettings.CinemaVolume = v * 10;
                ClientSettings.Save();
            }),
        new(
            SettingKey.CinemaMute,
            "Mute film sound",
            SettingSection.Cinema,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.CinemaMute,
            Set: v => ClientSettings.CinemaMute = v),
        new(
            SettingKey.CinemaHideVideo,
            "Don't show video",
            SettingSection.Cinema,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.CinemaHideVideo,
            Set: v => ClientSettings.CinemaHideVideo = v),
        new(
            SettingKey.CinemaLowerMusic,
            "Lower game music during films",
            SettingSection.Cinema,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.CinemaLowerMusic,
            Set: v => ClientSettings.CinemaLowerMusic = v,
            Span: SettingSpan.Full),

        //── Interaction ──
        new(SettingKey.LockGear, "Lock gear", SettingSection.Interaction, SettingCategory.ServerOption, UserOption.LockGear),
        new(SettingKey.AllowExchanges, "Allow exchanges", SettingSection.Interaction, SettingCategory.ServerOption, UserOption.AllowExchange),
        new(
            SettingKey.AutoAcceptGroupInvites,
            "Auto accept group invites",
            SettingSection.Interaction,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.AutoAcceptGroupInvites,
            Set: v => ClientSettings.AutoAcceptGroupInvites = v),
        new(
            SettingKey.AllowGroupInvites,
            "Allow group invites",
            SettingSection.Interaction,
            SettingCategory.ServerAuthoritativeLocal,
            Get: () => ClientSettings.AllowGroupInvites,
            OnServerToggle: static c => c.ToggleGroup()),
        new(
            SettingKey.ClickCharacterProfile,
            "Click to open profile",
            SettingSection.Interaction,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.ClickToOpenProfile,
            Set: v => ClientSettings.ClickToOpenProfile = v),
        new(
            SettingKey.DoubleTapForAltPanels,
            "Double-tap for alt panels",
            SettingSection.Interaction,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.DoubleTapForAltPanels,
            Set: v => ClientSettings.DoubleTapForAltPanels = v),
        new(
            SettingKey.NpcRecordChat,
            "Show NPC messages in chat",
            SettingSection.Interaction,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.NpcRecordChat,
            Set: v => ClientSettings.NpcRecordChat = v),
        new(
            SettingKey.ShowCustomChatBubbles,
            "Show custom chat bubbles",
            SettingSection.Interaction,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.ShowCustomChatBubbles,
            Set: v => ClientSettings.ShowCustomChatBubbles = v),
        new(
            SettingKey.GroundTargetSnapToEntity,
            "Ground targeting snaps to entity",
            SettingSection.Interaction,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.GroundTargetSnapToEntity,
            Set: v => ClientSettings.GroundTargetSnapToEntity = v,
            Span: SettingSpan.Full),
        new(
            SettingKey.TabTargeting,
            "Tab targeting",
            SettingSection.Interaction,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.TabTargeting,
            Set: v => ClientSettings.TabTargeting = v,
            Span: SettingSpan.Full),
        new(
            SettingKey.ToggleGroupHighlight,
            "J key toggles group highlight",
            SettingSection.Interaction,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.ToggleGroupHighlight,
            Set: v => ClientSettings.ToggleGroupHighlight = v,
            Span: SettingSpan.Full),
        //same round-trip as the chat dropdowns: the index travels in OptionToggleArgs.Value on
        //UserOption.KeepTormentOrBlessing (34) and comes back in UserOptionsArgs.KeepTormentOrBlessing.
        //Choices order MUST match KeepTormentOrBlessing (Either, Torment, Blessing).
        new(
            SettingKey.KeepTormentOrBlessing,
            "Keep Torment or Blessing",
            SettingSection.Interaction,
            SettingCategory.ServerOption,
            UserOption.KeepTormentOrBlessing,
            Span: SettingSpan.Full,
            Choices: ["Either", "Torment", "Blessing"],
            GetChoice: () => WorldState.UserOptions.ChoiceValue(SettingKey.KeepTormentOrBlessing),
            SetChoice: i => WorldState.UserOptions.SelectChoice(SettingKey.KeepTormentOrBlessing, i),
            Help: ["Stops the other buff from replacing the one you pick."]),

        //── Hotbars ──
        //four bars, each shown, turned on its side and sized on its own; one switch for all their backings, like the
        //group panels. What each slot holds is set by dragging onto the bar, and its keys are in F12
        new(
            SettingKey.SolidHotbars,
            "Solid hotbars",
            SettingSection.Hotbars,
            SettingCategory.ClientLocal,
            Get: () => ClientSettings.SolidHotbars,
            Set: v => ClientSettings.SolidHotbars = v,
            Span: SettingSpan.Full),
        ..HotbarRows(0),
        ..HotbarRows(1),
        ..HotbarRows(2),
        ..HotbarRows(3),

        //── Chat filter ──
        //Rides the 0x1B/UserOption options round-trip, no dedicated packet: the 4-state mode travels in
        //OptionToggleArgs.Value as an index, and the server appends both prefs to the UserOptions response.
        //Keys: SettingKey.ChatFilterMode (UserOption 7 = mode index 0-3) + SettingKey.HasConfiguredChatFilter
        //(UserOption 9 = flag). Client sends via ConnectionManager.SendSetUserOption(option, byte); the
        //server echoes the pair in UserOptionsArgs and persists them on the aisling save. Choices order
        //MUST match ChatFilterMode declaration order (index IS the mode value). The mode is a dropdown in
        //F4's Chat section and in the first-run dialog; the flag is Hidden (dialog-driven, server-synced).
        new(
            SettingKey.ChatFilterMode,
            "Chat filter",
            SettingSection.Chat,
            SettingCategory.ServerOption,
            UserOption.ChatFilterMode,
            Span: SettingSpan.Full,
            Choices: ["Unfiltered", "Fantasy", "Censored", "Hide"],
            GetChoice: () => WorldState.UserOptions.ChoiceValue(SettingKey.ChatFilterMode),
            SetChoice: i => WorldState.UserOptions.SelectChoice(SettingKey.ChatFilterMode, i)),
        new(
            SettingKey.HasConfiguredChatFilter,
            "Chat filter configured",
            SettingSection.Chat,
            SettingCategory.ServerOption,
            UserOption.HasConfiguredChatFilter,
            Hidden: true),

        //── Chat translation ──
        //Same round-trip as the chat filter mode: the index travels in OptionToggleArgs.Value on UserOption.ChatLanguage
        //(31) and comes back in UserOptionsArgs.ChatLanguage. Choices order MUST match ChatLanguage (Off, English, Korean).
        new(
            SettingKey.ChatLanguage,
            "Chat translation",
            SettingSection.Chat,
            SettingCategory.ServerOption,
            UserOption.ChatLanguage,
            Span: SettingSpan.Full,
            Choices: ["Off", "English", "Korean (한국어)"],
            GetChoice: () => WorldState.UserOptions.ChoiceValue(SettingKey.ChatLanguage),
            SetChoice: i => WorldState.UserOptions.SelectChoice(SettingKey.ChatLanguage, i),
            Help:
            [
                "Pick English to read Korean chat in English, or Korean to read English chat in Korean. Translations can be wrong.",
                "영어를 고르면 한국어 채팅을 영어로, 한국어를 고르면 영어 채팅을 한국어로 봅니다. 번역은 틀릴 수 있습니다."
            ])
    ];

    /// <summary>The sections the F4 settings panel draws, top to bottom.</summary>
    public static IReadOnlyList<SettingSection> PanelSections { get; } =
    [
        SettingSection.Display,
        SettingSection.MapEffects,
        SettingSection.DamageNumbers,
        SettingSection.Sound,
        SettingSection.Cinema,
        SettingSection.Interaction,
        SettingSection.Hotbars,
        SettingSection.Hotbar1,
        SettingSection.Hotbar2,
        SettingSection.Hotbar3,
        SettingSection.Hotbar4,
        SettingSection.Chat
    ];

    /// <summary>
    ///     One hotbar's F4 section, three rows of two: shown and vertical; how many slots and whether they are locked;
    ///     whether the position is locked and the edge it locks to. Everything but Show only applies while the bar is
    ///     shown, and the edge only while the position is locked. The section header names the bar, so the labels don't.
    /// </summary>
    /// <remarks>
    ///     A method rather than a static list because <see cref="All" /> is built first: a static field below it would
    ///     still be null when this runs.
    /// </remarks>
    private static SettingDefinition[] HotbarRows(int bar)
    {
        SettingSection[] sections = [SettingSection.Hotbar1, SettingSection.Hotbar2, SettingSection.Hotbar3, SettingSection.Hotbar4];
        SettingKey[] visible = [SettingKey.Hotbar1Visible, SettingKey.Hotbar2Visible, SettingKey.Hotbar3Visible, SettingKey.Hotbar4Visible];
        SettingKey[] vertical = [SettingKey.Hotbar1Vertical, SettingKey.Hotbar2Vertical, SettingKey.Hotbar3Vertical, SettingKey.Hotbar4Vertical];
        SettingKey[] slots = [SettingKey.Hotbar1Slots, SettingKey.Hotbar2Slots, SettingKey.Hotbar3Slots, SettingKey.Hotbar4Slots];

        SettingKey[] locked = [SettingKey.Hotbar1Locked, SettingKey.Hotbar2Locked, SettingKey.Hotbar3Locked, SettingKey.Hotbar4Locked];
        SettingKey[] dock = [SettingKey.Hotbar1Dock, SettingKey.Hotbar2Dock, SettingKey.Hotbar3Dock, SettingKey.Hotbar4Dock];

        var section = sections[bar];

        return
        [
            new(
                visible[bar],
                "Show",
                section,
                SettingCategory.ClientLocal,
                Get: () => ClientSettings.HotbarVisible[bar],
                Set: v => ClientSettings.HotbarVisible[bar] = v),
            new(
                vertical[bar],
                "Vertical",
                section,
                SettingCategory.ClientLocal,
                Get: () => ClientSettings.HotbarVertical[bar],
                Set: v => ClientSettings.HotbarVertical[bar] = v,
                GatedBy: visible[bar]),
            new(
                slots[bar],
                "Slots",
                section,
                SettingCategory.ClientLocal,
                Choices: [..Enumerable.Range(1, HotbarSet.MAX_SLOTS).Select(count => count.ToString())],
                GetChoice: () => ClientSettings.HotbarSlotCount[bar] - 1,
                SetChoice: i =>
                {
                    ClientSettings.HotbarSlotCount[bar] = Math.Clamp(i + 1, 1, HotbarSet.MAX_SLOTS);
                    ClientSettings.Save();
                },
                GatedBy: visible[bar]),

            //one lock for the whole bar, the same as the padlock on it: the bar stays where it is (only picking an edge
            //below moves it), and its slots are kept
            new(
                locked[bar],
                "Lock hotbar",
                section,
                SettingCategory.ClientLocal,
                Get: () => ClientSettings.HotbarLocked[bar],
                Set: v => ClientSettings.HotbarLocked[bar] = v,
                GatedBy: visible[bar]),
            new(
                dock[bar],
                "Position",
                section,
                SettingCategory.ClientLocal,
                Choices: HotbarDockNames,
                GetChoice: () => (int)ClientSettings.HotbarDockEdge[bar],
                SetChoice: i =>
                {
                    ClientSettings.HotbarDockEdge[bar] = Enum.IsDefined((HotbarDock)i) ? (HotbarDock)i : HotbarDock.None;
                    ClientSettings.Save();
                },
                GatedBy: visible[bar])
        ];
    }

    /// <summary>
    ///     The position dropdown's choices, in <see cref="HotbarDock" /> order -- the index is the edge. "Free" is a bar
    ///     docked nowhere: where it was dragged to, or where it was when it was taken off its edge.
    /// </summary>
    public static string[] HotbarDockNames => ["Free", "Bottom", "Top", "Left", "Right"];

    /// <summary>The settings F4 draws a row for in <paramref name="section" />, in order. Hidden settings are left out.</summary>
    public static IEnumerable<SettingDefinition> PanelRows(SettingSection section)
        => All.Where(d => (d.Section == section) && !d.Hidden);

    private static readonly Dictionary<SettingKey, SettingDefinition> ByKeyLookup =
        All.ToDictionary(d => d.Key);

    private static readonly Dictionary<UserOption, SettingDefinition> ByUserOptionLookup =
        All.Where(d => d.UserOption is not null)
           .ToDictionary(d => d.UserOption!.Value);


    /// <summary>The F4 categories in left-list order.</summary>
    public static IReadOnlyList<SettingPanelCategory> PanelCategories { get; } =
    [
        SettingPanelCategory.Display,
        SettingPanelCategory.MapEffects,
        SettingPanelCategory.DamageNumbers,
        SettingPanelCategory.SoundAndFilm,
        SettingPanelCategory.Controls,
        SettingPanelCategory.Hotbars,
        SettingPanelCategory.Chat
    ];

    /// <summary>The name F4 shows in the left list for <paramref name="category" />.</summary>
    public static string CategoryDisplayName(SettingPanelCategory category)
        => category switch
        {
            SettingPanelCategory.Display => "Display",
            SettingPanelCategory.MapEffects => "Map Effects",
            SettingPanelCategory.DamageNumbers => "Damage Numbers",
            SettingPanelCategory.SoundAndFilm => "Sound and Film",
            SettingPanelCategory.Controls => "Controls",
            SettingPanelCategory.Hotbars => "Hotbars",
            SettingPanelCategory.Chat => "Chat",
            _ => string.Empty
        };

    /// <summary>The sections F4 draws under <paramref name="category" />, in order.</summary>
    public static IReadOnlyList<SettingSection> CategorySections(SettingPanelCategory category)
        => category switch
        {
            SettingPanelCategory.Display => [SettingSection.Display],
            SettingPanelCategory.MapEffects => [SettingSection.MapEffects],
            SettingPanelCategory.DamageNumbers => [SettingSection.DamageNumbers],
            SettingPanelCategory.SoundAndFilm => [SettingSection.Sound, SettingSection.Cinema],
            SettingPanelCategory.Controls => [SettingSection.Interaction],
            SettingPanelCategory.Hotbars =>
            [
                SettingSection.Hotbars,
                SettingSection.Hotbar1,
                SettingSection.Hotbar2,
                SettingSection.Hotbar3,
                SettingSection.Hotbar4
            ],
            SettingPanelCategory.Chat => [SettingSection.Chat],
            _ => []
        };

    /// <summary>
    ///     The settings F4 draws a row for under <paramref name="category" />, in order. The Hotbars category
    ///     shows its own row plus only the picked bar section.
    /// </summary>
    public static IEnumerable<SettingDefinition> CategoryRows(SettingPanelCategory category, int hotbar = 0)
    {
        if (category == SettingPanelCategory.Hotbars)
        {
            var section = Math.Clamp(hotbar, 0, 3) switch
            {
                0 => SettingSection.Hotbar1,
                1 => SettingSection.Hotbar2,
                2 => SettingSection.Hotbar3,
                _ => SettingSection.Hotbar4
            };

            return PanelRows(SettingSection.Hotbars).Concat(PanelRows(section));
        }

        return CategorySections(category).SelectMany(PanelRows);
    }
    public static SettingDefinition ByKey(SettingKey key) => ByKeyLookup[key];

    public static SettingDefinition? ByUserOption(UserOption opt)
        => ByUserOptionLookup.GetValueOrDefault(opt);
}

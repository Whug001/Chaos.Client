#region
using Chaos.Client.Definitions;
using Chaos.Client.Systems.KeyBinds;
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
#endregion

namespace Chaos.Client.Systems;

/// <summary>
///     Reads and writes the client settings file. Line-delimited key-value format: "Key : Value" or
///     "Key: Value". Only the settings the client actually consumes are persisted; original-client
///     compatibility lines were removed.
/// </summary>
/// <remarks>
///     There are two files, and which one is in play depends on whether a character is logged in.
///     <para />
///     Before login there is only <c>Darkages.cfg</c> next to the executable. Once a character enters the world,
///     <see cref="LoadForCharacter" /> switches to that character's own <c>Settings.cfg</c>, and every
///     <see cref="Save" /> from then on writes there. Two characters on one machine each keep their own F4
///     settings, which is the point; the install-wide file stays as the starting point a brand new character
///     inherits.
///     <para />
///     Settings the F4 screen does not own -- the emote wheel, for instance -- ride along in the same file and so
///     become per-character too. That is the same answer for the same reason, not an accident.
/// </remarks>
public static class ClientSettings
{
    private const string FILE_NAME = "Darkages.cfg";

    /// <summary>The per-character file's name, inside that character's folder.</summary>
    private const string CHARACTER_FILE_NAME = "Settings.cfg";

    /// <summary>Who is logged in, or null before anyone is. Decides which file <see cref="FilePath" /> names.</summary>
    private static string? ActiveCharacter;
    private static bool AwaitingCharacter;

    internal static void BeginWorld() => AwaitingCharacter = true;
    /// <summary>
    ///     Off unless the player turns it on. Saved under its own key: the old GroupObjectOption value was read the
    ///     wrong way round, so it is ignored rather than trusted.
    /// </summary>
    public static bool AutoAcceptGroupInvites { get; set; }
    public static bool ClickToOpenProfile { get; set; }
    public static bool AllowGroupInvites { get; set; }
    public static int MusicVolume { get; set; } = 5;
    public static bool NpcRecordChat { get; set; } = true;
    public static bool ShowCustomChatBubbles { get; set; } = true;
    public static bool FlashQuestLightOnNewQuests { get; set; } = true;

    public static int ScrollLevel { get; set; }
    public static ScreenMode ScreenMode { get; set; } = ScreenMode.Windowed1x;
    public static FrameRateMode FrameRateMode { get; set; } = FrameRateMode.Fixed60;

    // --- Manually resized window (client-local; written by ChaosGame.OnClientSizeChanged) ---
    // The size the player dragged the window to, or 0x0 when they have not -- in which case the window takes
    // whatever ScreenMode says. Kept apart from ScreenMode rather than folded into it because it is not a
    // choice from the dropdown: the dropdown's own modes are exact multiples of 640x480 and this is whatever
    // the player stopped dragging at. Picking any entry from the dropdown clears it.
    public static int WindowWidth { get; set; }
    public static int WindowHeight { get; set; }

    /// <summary>True while the player has a window size of their own that outranks <see cref="ScreenMode" />.</summary>
    public static bool HasCustomWindowSize => (WindowWidth > 0) && (WindowHeight > 0);

    /// <summary>Forgets the manual size, so the window goes back to following <see cref="ScreenMode" />.</summary>
    public static void ClearCustomWindowSize()
    {
        WindowWidth = 0;
        WindowHeight = 0;
    }

    //defaults match the original client
    public static int SoundVolume { get; set; } = 5;
    public static bool DoubleTapForAltPanels { get; set; } = true;

    // --- Effect animation cap (client-local; enforced in WorldScreen effect handling) ---
    public static int MaxEffectAnimationsPerEntity { get; set; } = 2;

    // --- Floating damage / heal numbers (client-local; gated in EntityOverlayManager) ---
    public static bool DamageNumbersEnabled { get; set; } = true;
    public static bool ShowDamageNumbersOnAislings { get; set; } = true;
    public static bool ShowHealNumbersOnAislings { get; set; } = true;
    public static bool ShowDamageNumbersOnNpcs { get; set; } = true;
    public static bool ShowHealNumbersOnNpcs { get; set; } = true;
    public static DamageNumberSize DamageNumberSize { get; set; } = DamageNumberSize.Compact;

    // --- Numeric cooldown readout on skill/spell slots (client-local; gated in PanelSlot) ---
    public static bool CooldownNumbersEnabled { get; set; } = true;

    // --- Ability level suffix on skill/spell slots (client-local; read by AbilitySlotControl's hover text) ---
    // Off by default: every ability sits at level 100, so the suffix is noise until the player opts in.
    public static bool ShowAbilityLevels { get; set; }

    // --- Pinned quest tracker (client-local; read by QuestTrackerControl and QuestWatchState's auto-pin) ---
    // On by default: a new player always has their current step on screen until they turn it off in F4.
    public static bool ShowQuestTracker { get; set; } = true;

    // --- Group member panels down the side of the viewport (client-local; gated in GroupPanelStack) ---
    public static bool GroupPanelEnabled { get; set; } = true;

    // --- Group panel backing (client-local; read by GroupPanelStack) ---
    // Off by default: the column is a readout to be glanced at mid-fight, and a solid plate behind it is what
    // keeps it legible over whatever map art it happens to be sitting on. Players who would rather read it
    // against the world turn this on.
    public static bool TransparentGroupPanels { get; set; }

    // --- Raid view (client-local; Shift+Y). On: the raid grid. Off: your own party's panels. ---
    public static bool RaidGridView { get; set; } = true;

    // --- Hotbars (client-local; read by HotbarControl). Indexed by bar, 0-3. Off until the player turns one on in F4,
    // twelve slots across. Every one of these is per character: reset as each character loads (ResetHotbarSettings),
    // and never read from or written to the install-wide Darkages.cfg. What each slot holds is in Hotbars.cfg ---
    public static bool[] HotbarVisible { get; } = new bool[HotbarSet.BAR_COUNT];
    public static int[] HotbarSlotCount { get; } = [..Enumerable.Repeat(HotbarSet.DEFAULT_SLOTS, HotbarSet.BAR_COUNT)];
    public static bool[] HotbarVertical { get; } = new bool[HotbarSet.BAR_COUNT];

    // Locked (the padlock on the bar, or F4's Lock hotbar): the bar stays where it is and cannot be dragged, nothing
    // can be put on or taken off it, and dragging a slot out uses it -- an item given or dropped, a spell cast where it
    // lands -- instead of emptying it. Separately, a bar with an edge (picked from F4's Position dropdown) is docked
    // against it until dragged away, which sets it back to None
    public static bool[] HotbarLocked { get; } = new bool[HotbarSet.BAR_COUNT];
    public static HotbarDock[] HotbarDockEdge { get; } = new HotbarDock[HotbarSet.BAR_COUNT];

    // Off by default: the bars sit over the world, so they are drawn see-through like the group panels' look, and a
    // player who wants them easier to read turns the solid backing on
    public static bool SolidHotbars { get; set; }

    // --- Ground-target aim snapping (client-local; applied in WorldScreen.GroundTargetTileAt) ---
    public static bool GroundTargetSnapToEntity { get; set; } = true;

    // --- Tab targeting (client-local; read by WorldScreen's cast-mode keys). Off by default: while it is on, Tab, the
    // arrows, Enter and F1-F8 pick and cast spell targets instead of doing their usual jobs. ---
    public static bool TabTargeting { get; set; }

    public static int CinemaVolume { get; set; } = 80;
    public static bool CinemaMute { get; set; }
    public static bool CinemaHideVideo { get; set; }
    public static bool CinemaLowerMusic { get; set; } = true;

    //J keeps group members highlighted until pressed again, instead of the one-second flash
    public static bool ToggleGroupHighlight { get; set; }

    //draws your own attack and cast body animations as your standing pose; emotes still play. Others' are unaffected
    public static bool HideOwnBodyAnimations { get; set; }

    // --- Map effects a player can hide, for flicker and flashing that bothers them (client-local; read by
    // MapEffectFilter). Off by default: every effect shows until the player opts out. ---
    public static bool HideLightning { get; set; }
    public static bool HideRain { get; set; }
    public static bool HideBloodMoon { get; set; }
    public static bool HideSandstorm { get; set; }
    public static bool HideFrost { get; set; }
    public static bool HideBlizzard { get; set; }
    public static bool HideConfetti { get; set; }
    public static bool HideBalloons { get; set; }
    public static bool HideBats { get; set; }
    public static bool HideGhosts { get; set; }
    public static bool HideHarvestMoon { get; set; }
    public static bool HideFrostedEdges { get; set; }
    public static bool HideTinselGlitter { get; set; }

    //swaps the Tumble Tower and Glass Way dives for a fade through black; not a map flag, so MapEffectFilter ignores it
    public static bool ReduceTumbleMotion { get; set; }

    // Keep the battle royale line/haze/preview; omit its decorative curtain and sparks.
    public static bool ReduceZoneEffects { get; set; }

    // --- Emote wheel slot assignments (client-local; middle-mouse radial wheel) ---
    public static BodyAnimation[] EmoteWheelSlots { get; set; } = (BodyAnimation[])EmoteCatalog.DefaultWheelSlots.Clone();

    private static string FilePath
        => ActiveCharacter is null
            ? Path.Combine(GlobalSettings.DataPath, FILE_NAME)
            : Path.Combine(GlobalSettings.DataPath, ActiveCharacter, CHARACTER_FILE_NAME);

    /// <summary>
    ///     Switches to <paramref name="characterName" />'s own settings file and reads it. Call this when a
    ///     character enters the world; callers must re-apply anything with a live effect afterwards, since this
    ///     only changes the values.
    /// </summary>
    /// <remarks>
    ///     A character who has no file of their own yet keeps whatever is already loaded -- which is the
    ///     install-wide <c>Darkages.cfg</c>, or the previous character on a character switch -- and it is written
    ///     out under their name immediately. So an existing player's settings follow them onto their first login
    ///     rather than resetting to defaults, and every login after that reads their own file.
    /// </remarks>
    public static void LoadForCharacter(string characterName)
    {
        if (string.IsNullOrWhiteSpace(characterName))
            return;

        ActiveCharacter = characterName;
        AwaitingCharacter = false;

        //unlike the rest, hotbars never carry over: not from the last character, not into a brand new one
        ResetHotbarSettings();

        if (File.Exists(FilePath))
        {
            Load();

            return;
        }

        //Load() only overwrites the keys a file actually contains, so seeding by saving what is in memory loses
        //nothing and gives the new file every key at once
        Save();
    }

    /// <summary>
    ///     Loads settings from Darkages.cfg into static properties. Uses defaults if the file doesn't exist or is corrupt.
    ///     Unknown keys (including removed legacy keys) are ignored.
    /// </summary>
    public static void Load()
    {
        if (!File.Exists(FilePath))
            return;

        //note: keys absent from the file keep whatever value they already hold, rather than reverting to the
        //property initializer. That is what lets LoadForCharacter seed a new character from the old values

        try
        {
            foreach (var line in File.ReadLines(FilePath))
            {
                var colonIndex = line.IndexOf(':');

                if (colonIndex < 0)
                    continue;

                var key = line[..colonIndex]
                    .Trim();

                var value = line[(colonIndex + 1)..]
                    .Trim();

                if (KeyBindings.Current.TryLoadSetting(key, value))
                    continue;

                //hotbar lines are only read from a character's own file; any left in Darkages.cfg by an older build
                //are skipped, or they would carry over to every character who logs in
                if (IsHotbarSetting(key))
                {
                    if (ActiveCharacter is not null)
                        TryLoadHotbarSetting(key, value);

                    continue;
                }

                switch (key)
                {
                    case "Sound Volume":
                        if (int.TryParse(value, out var sv))
                            SoundVolume = Math.Clamp(sv, 0, 10);

                        break;

                    case "Music Volume":
                        if (int.TryParse(value, out var mv))
                            MusicVolume = Math.Clamp(mv, 0, 10);

                        break;

                    case "SkillSpellSelectByToggle":
                        DoubleTapForAltPanels = value == "1";

                        break;

                    case "GroupAnswer":
                        AllowGroupInvites = value == "1";

                        break;

                    case "ScrollLevel":
                        if (int.TryParse(value, out var sl))
                            ScrollLevel = sl;

                        break;

                    case "UserClickMode":
                        ClickToOpenProfile = value != "1";

                        break;

                    case "MonsterSayRecordMode":
                        NpcRecordChat = value == "1";

                        break;

                    case "ShowCustomChatBubbles":
                        ShowCustomChatBubbles = value == "1";

                        break;

                    //the old F4 "Chat timestamps" option: chat times now show on hover, so a saved value is read and ignored
                    case "ShowChatTimestamps":
                        break;

                    case "AutoAcceptGroupInvites":
                        AutoAcceptGroupInvites = value == "1";

                        break;

                    case "ScreenMode":
                        if (int.TryParse(value, out var sm) && Enum.IsDefined((ScreenMode)sm))
                            ScreenMode = (ScreenMode)sm;

                        break;

                    case "FrameRateMode":
                        if (FrameRateSettings.TryParse(value, out var frameRate))
                            FrameRateMode = frameRate;

                        break;

                    case "DamageNumbersEnabled":
                        DamageNumbersEnabled = value == "1";

                        break;

                    case "ShowDamageNumbersOnAislings":
                        ShowDamageNumbersOnAislings = value == "1";

                        break;

                    case "ShowHealNumbersOnAislings":
                        ShowHealNumbersOnAislings = value == "1";

                        break;

                    case "ShowDamageNumbersOnNpcs":
                        ShowDamageNumbersOnNpcs = value == "1";

                        break;

                    case "ShowHealNumbersOnNpcs":
                        ShowHealNumbersOnNpcs = value == "1";

                        break;

                    case "DamageNumberSize":
                        if (int.TryParse(value, out var dnsz) && Enum.IsDefined((DamageNumberSize)dnsz))
                            DamageNumberSize = (DamageNumberSize)dnsz;

                        break;

                    case "CooldownNumbersEnabled":
                        CooldownNumbersEnabled = value == "1";

                        break;

                    case "ShowAbilityLevels":
                        ShowAbilityLevels = value == "1";

                        break;

                    case "ShowQuestTracker":
                        ShowQuestTracker = value == "1";

                        break;

                    case "FlashQuestLightOnNewQuests":
                        FlashQuestLightOnNewQuests = value == "1";

                        break;

                    case "HideLightning":
                        HideLightning = value == "1";

                        break;

                    case "ReduceTumbleMotion":
                        ReduceTumbleMotion = value == "1";

                        break;

                    case "ReduceZoneEffects":
                        ReduceZoneEffects = value == "1";

                        break;

                    case "HideRain":
                        HideRain = value == "1";

                        break;

                    case "HideBloodMoon":
                        HideBloodMoon = value == "1";

                        break;

                    case "HideSandstorm":
                        HideSandstorm = value == "1";

                        break;

                    case "HideFrost":
                        HideFrost = value == "1";

                        break;

                    case "HideBlizzard":
                        HideBlizzard = value == "1";

                        break;

                    case "HideFrostedEdges":
                        HideFrostedEdges = value == "1";

                        break;

                    case "HideTinselGlitter":
                        HideTinselGlitter = value == "1";

                        break;

                    case "HideConfetti":
                        HideConfetti = value == "1";

                        break;

                    case "HideBalloons":
                        HideBalloons = value == "1";

                        break;

                    case "HideBats":
                        HideBats = value == "1";
                        break;
                    case "HideGhosts":
                        HideGhosts = value == "1";
                        break;
                    case "HideHarvestMoon":
                        HideHarvestMoon = value == "1";
                        break;
                    case "WindowWidth":
                        if (int.TryParse(value, out var ww))
                            WindowWidth = Math.Max(ww, 0);

                        break;

                    case "WindowHeight":
                        if (int.TryParse(value, out var wh))
                            WindowHeight = Math.Max(wh, 0);

                        break;

                    case "GroupPanelEnabled":
                        GroupPanelEnabled = value == "1";

                        break;

                    case "TransparentGroupPanels":
                        TransparentGroupPanels = value == "1";

                        break;

                    case "RaidGridView":
                        RaidGridView = value == "1";

                        break;

                    case "GroundTargetSnapToEntity":
                        GroundTargetSnapToEntity = value == "1";

                        break;

                    case "TabTargeting":
                        TabTargeting = value == "1";

                        break;

                    case "CinemaVolume":
                        if (int.TryParse(value, out var cinemaVolume))
                            CinemaVolume = Math.Clamp(cinemaVolume, 0, 100);

                        break;

                    case "CinemaMute":
                        CinemaMute = value == "1";

                        break;

                    case "CinemaHideVideo":
                        CinemaHideVideo = value == "1";

                        break;

                    case "CinemaLowerMusic":
                        CinemaLowerMusic = value == "1";

                        break;

                    case "ToggleGroupHighlight":
                        ToggleGroupHighlight = value == "1";

                        break;

                    case "HideOwnBodyAnimations":
                        HideOwnBodyAnimations = value == "1";

                        break;

                    case "MaxEffectAnimations":
                        if (int.TryParse(value, out var mea))
                            MaxEffectAnimationsPerEntity = Math.Clamp(mea, 0, 10);

                        break;

                    case "EmoteWheel0":
                    case "EmoteWheel1":
                    case "EmoteWheel2":
                    case "EmoteWheel3":
                    case "EmoteWheel4":
                    case "EmoteWheel5":
                        //the catalog is the authority on what a slot may hold — it includes the client-side
                        //sunglasses emote, whose byte is deliberately not a defined BodyAnimation member, so
                        //an Enum.IsDefined check here would silently drop that slot on every restart.
                        if (int.TryParse(value, out var ew) && EmoteCatalog.TryGet((BodyAnimation)ew, out _))
                        {
                            var idx = key[^1] - '0';
                            EmoteWheelSlots[idx] = (BodyAnimation)ew;
                        }

                        break;
                }
            }
        } catch
        {
            //corrupted file — use whatever defaults/partial state was already set
        }
    }

    /// <summary>
    ///     Reads one "Hotbar{n}Visible", "Hotbar{n}Slots", "Hotbar{n}Vertical", "Hotbar{n}Locked" or "Hotbar{n}Edge"
    ///     line, n being 1-4. False when the line is not one of those; a slot count out of range is pulled back into 1-15,
    ///     and an unknown edge is ignored.
    /// </summary>
    public static bool TryLoadHotbarSetting(string key, string value)
    {
        if (key == "SolidHotbars")
        {
            SolidHotbars = value == "1";

            return true;
        }

        if (!TryParseHotbarKey(key, out var bar, out var setting))
            return false;

        switch (setting)
        {
            case "Visible":
                HotbarVisible[bar] = value == "1";

                return true;

            case "Vertical":
                HotbarVertical[bar] = value == "1";

                return true;

            case "Slots":
                if (int.TryParse(value, out var slots))
                    HotbarSlotCount[bar] = Math.Clamp(slots, 1, HotbarSet.MAX_SLOTS);

                return true;

            case "Locked":
                HotbarLocked[bar] = value == "1";

                return true;

//"Edge", not the older "Dock": a Dock line meant an edge used only while locked, so it is left unread rather
            //than docking a bar its player had moved
            case "Edge":
                if (int.TryParse(value, out var dock) && Enum.IsDefined((HotbarDock)dock))
                    HotbarDockEdge[bar] = (HotbarDock)dock;

                return true;

            default:
                return false;
        }
    }

    /// <summary>
    ///     True for any key that belongs to the hotbars ("SolidHotbars", or "Hotbar{n}..." for a bar 1-4), whether or not
    ///     the rest of it is one this build knows.
    /// </summary>
    public static bool IsHotbarSetting(string key) => (key == "SolidHotbars") || TryParseHotbarKey(key, out _, out _);

    private static bool TryParseHotbarKey(string key, out int bar, out string setting)
    {
        const string PREFIX = "Hotbar";

        bar = -1;
        setting = string.Empty;

        if (!key.StartsWith(PREFIX, StringComparison.Ordinal)
            || (key.Length < PREFIX.Length + 2)
            || !char.IsAsciiDigit(key[PREFIX.Length]))
            return false;

        bar = key[PREFIX.Length] - '1';
        setting = key[(PREFIX.Length + 1)..];

        return bar is >= 0 and < HotbarSet.BAR_COUNT;
    }

    /// <summary>
    ///     Puts every hotbar setting back to its default: all four bars hidden, twelve slots across, unlocked and free,
    ///     backing see-through. Run as each character's settings load, so a character only ever has the hotbars
    ///     they set up themselves -- a character with no hotbar lines in their file yet starts from these, not from
    ///     whoever was logged in before.
    /// </summary>
    public static void ResetHotbarSettings()
    {
        SolidHotbars = false;
        Array.Fill(HotbarVisible, false);
        Array.Fill(HotbarSlotCount, HotbarSet.DEFAULT_SLOTS);
        Array.Fill(HotbarVertical, false);
        Array.Fill(HotbarLocked, false);
        Array.Fill(HotbarDockEdge, HotbarDock.None);
    }

    /// <summary>
    ///     Saves the current settings to Darkages.cfg. Only client-used keys are written.
    /// </summary>
    public static void Save()
    {
        if (AwaitingCharacter)
            return;

        try
        {
            var directory = Path.GetDirectoryName(FilePath);

            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            using var writer = new StreamWriter(FilePath, false);
            writer.WriteLine($"Sound Volume : {SoundVolume}");
            writer.WriteLine($"Music Volume : {MusicVolume}");
            writer.WriteLine($"SkillSpellSelectByToggle : {(DoubleTapForAltPanels ? 1 : 0)}");
            writer.WriteLine($"GroupAnswer : {(AllowGroupInvites ? 1 : 0)}");
            writer.WriteLine($"ScrollLevel : {ScrollLevel}");
            writer.WriteLine($"UserClickMode : {(ClickToOpenProfile ? 0 : 1)}");
            writer.WriteLine($"MonsterSayRecordMode : {(NpcRecordChat ? 1 : 0)}");
            writer.WriteLine($"ShowCustomChatBubbles : {(ShowCustomChatBubbles ? 1 : 0)}");
            writer.WriteLine($"AutoAcceptGroupInvites : {(AutoAcceptGroupInvites ? 1 : 0)}");
            writer.WriteLine($"ScreenMode : {(int)ScreenMode}");
            writer.WriteLine($"FrameRateMode : {(int)FrameRateMode}");
            writer.WriteLine($"DamageNumbersEnabled : {(DamageNumbersEnabled ? 1 : 0)}");
            writer.WriteLine($"ShowDamageNumbersOnAislings : {(ShowDamageNumbersOnAislings ? 1 : 0)}");
            writer.WriteLine($"ShowHealNumbersOnAislings : {(ShowHealNumbersOnAislings ? 1 : 0)}");
            writer.WriteLine($"ShowDamageNumbersOnNpcs : {(ShowDamageNumbersOnNpcs ? 1 : 0)}");
            writer.WriteLine($"ShowHealNumbersOnNpcs : {(ShowHealNumbersOnNpcs ? 1 : 0)}");
            writer.WriteLine($"DamageNumberSize : {(int)DamageNumberSize}");
            writer.WriteLine($"CooldownNumbersEnabled : {(CooldownNumbersEnabled ? 1 : 0)}");
            writer.WriteLine($"ShowAbilityLevels : {(ShowAbilityLevels ? 1 : 0)}");
            writer.WriteLine($"ShowQuestTracker : {(ShowQuestTracker ? 1 : 0)}");
            writer.WriteLine($"FlashQuestLightOnNewQuests : {(FlashQuestLightOnNewQuests ? 1 : 0)}");
            writer.WriteLine($"WindowWidth : {WindowWidth}");
            writer.WriteLine($"WindowHeight : {WindowHeight}");
            writer.WriteLine($"GroupPanelEnabled : {(GroupPanelEnabled ? 1 : 0)}");
            writer.WriteLine($"TransparentGroupPanels : {(TransparentGroupPanels ? 1 : 0)}");
            writer.WriteLine($"RaidGridView : {(RaidGridView ? 1 : 0)}");
            //hotbars belong to a character, never to the install-wide file (see ResetHotbarSettings)
            if (ActiveCharacter is not null)
            {
                writer.WriteLine($"SolidHotbars : {(SolidHotbars ? 1 : 0)}");

                for (var bar = 0; bar < HotbarSet.BAR_COUNT; bar++)
                {
                    writer.WriteLine($"Hotbar{bar + 1}Visible : {(HotbarVisible[bar] ? 1 : 0)}");
                    writer.WriteLine($"Hotbar{bar + 1}Slots : {HotbarSlotCount[bar]}");
                    writer.WriteLine($"Hotbar{bar + 1}Vertical : {(HotbarVertical[bar] ? 1 : 0)}");
                    writer.WriteLine($"Hotbar{bar + 1}Locked : {(HotbarLocked[bar] ? 1 : 0)}");
                    writer.WriteLine($"Hotbar{bar + 1}Edge : {(int)HotbarDockEdge[bar]}");
                }
            }

            writer.WriteLine($"GroundTargetSnapToEntity : {(GroundTargetSnapToEntity ? 1 : 0)}");
            writer.WriteLine($"TabTargeting : {(TabTargeting ? 1 : 0)}");
            writer.WriteLine($"CinemaVolume : {CinemaVolume}");
            writer.WriteLine($"CinemaMute : {(CinemaMute ? 1 : 0)}");
            writer.WriteLine($"CinemaHideVideo : {(CinemaHideVideo ? 1 : 0)}");
            writer.WriteLine($"CinemaLowerMusic : {(CinemaLowerMusic ? 1 : 0)}");
            writer.WriteLine($"ToggleGroupHighlight : {(ToggleGroupHighlight ? 1 : 0)}");
            writer.WriteLine($"HideOwnBodyAnimations : {(HideOwnBodyAnimations ? 1 : 0)}");
            writer.WriteLine($"MaxEffectAnimations : {MaxEffectAnimationsPerEntity}");
            writer.WriteLine($"HideLightning : {(HideLightning ? 1 : 0)}");
            writer.WriteLine($"HideRain : {(HideRain ? 1 : 0)}");
            writer.WriteLine($"HideBloodMoon : {(HideBloodMoon ? 1 : 0)}");
            writer.WriteLine($"HideSandstorm : {(HideSandstorm ? 1 : 0)}");
            writer.WriteLine($"HideFrost : {(HideFrost ? 1 : 0)}");
            writer.WriteLine($"HideBlizzard : {(HideBlizzard ? 1 : 0)}");
            writer.WriteLine($"HideConfetti : {(HideConfetti ? 1 : 0)}");
            writer.WriteLine($"HideBalloons : {(HideBalloons ? 1 : 0)}");
            writer.WriteLine($"HideBats : {(HideBats ? 1 : 0)}");
            writer.WriteLine($"HideGhosts : {(HideGhosts ? 1 : 0)}");
            writer.WriteLine($"HideHarvestMoon : {(HideHarvestMoon ? 1 : 0)}");
            writer.WriteLine($"HideFrostedEdges : {(HideFrostedEdges ? 1 : 0)}");
            writer.WriteLine($"HideTinselGlitter : {(HideTinselGlitter ? 1 : 0)}");
            writer.WriteLine($"ReduceTumbleMotion : {(ReduceTumbleMotion ? 1 : 0)}");
            writer.WriteLine($"ReduceZoneEffects : {(ReduceZoneEffects ? 1 : 0)}");

            for (var i = 0; i < EmoteCatalog.SLOT_COUNT; i++)
                writer.WriteLine($"EmoteWheel{i} : {(int)EmoteWheelSlots[i]}");

            foreach (var line in KeyBindings.Current.ToSettingsLines())
                writer.WriteLine(line);
        } catch
        {
            //best effort — don't crash on save failure
        }
    }
}

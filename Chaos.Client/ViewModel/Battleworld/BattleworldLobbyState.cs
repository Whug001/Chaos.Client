#region
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Client;
using Chaos.Networking.Entities.Server;
#endregion

namespace Chaos.Client.ViewModel.Battleworld;

/// <summary>The lobby window's tabs. <see cref="Rooms" /> shows the player's own room while they are in one.</summary>
public enum BattleworldTab
{
    Play,
    Rooms,
    Party,
    Watch,
    Results,
    Records
}

/// <summary>How the shown records list is doing: not asked for yet, still loading, held, or refused/expired.</summary>
public enum BattleworldRecordsLoadState
{
    NotAsked,
    Loading,
    Ready,
    Failed
}

/// <summary>The one obvious action for the current activity, shown in the status bar.</summary>
public enum BattleworldActivityAction
{
    None,
    LeaveQueue,
    LeaveRoom,
    Ready,
    LeaveMatch,
    LeaveWatching
}

/// <summary>One sent action still waiting for its Notice, by sequence.</summary>
public readonly record struct BattleworldPendingAction(BattleworldActionType Type, long SentMs);

/// <summary>
///     The Battleworld lobby window's state: the latest snapshot, the viewer's tab, selections (by id), scroll
///     offsets, half-typed drafts and the actions still waiting for a Notice. Pure and graphics-free so tests can
///     reach every decision. A snapshot replaces the lobby data but keeps the viewer's own place in it: selections
///     are kept by id while they still exist, scroll offsets are only clamped, and drafts are untouched. Two
///     snapshot changes alone move the tab: entering a room shows the room page, and a result not yet shown
///     shows the results tab once back in the lobby. A notice from before an activity change is cleared with it.
///     Passwords are never stored here; the window owns its password boxes and clears them itself.
///     Clocks count locally from the snapshot's arrival time (<c>nowMs</c> arguments) between snapshots.
/// </summary>
public sealed class BattleworldLobbyState
{
    /// <summary>How long a sent action may wait for its Notice before the window says so and frees its button.</summary>
    public const long PENDING_TIMEOUT_MS = 5000;

    /// <summary>The notice shown when a pending action times out.</summary>
    public const string TIMEOUT_NOTICE = "No answer from Battleworld. Try again.";

    /// <summary>Shown on the records page when a list was refused without a message of its own.</summary>
    public const string RECORDS_REFUSED_TEXT = "Battleworld could not show these records. Try again.";

    private readonly Dictionary<uint, BattleworldPendingAction> Pending = new();
    private readonly Dictionary<string, string> SettingDrafts = new(StringComparer.Ordinal);
    private readonly Dictionary<BattleworldRecordsType, BattleworldRecords> RecordsByType = new();
    private readonly Dictionary<BattleworldRecordsType, RecordsRequest> RecordsRequests = new();
    private readonly Dictionary<BattleworldRecordsType, string> RecordsFailures = new();

    private uint NextSequenceValue = 1;

    /// <summary>The latest accepted snapshot, or null before the first one.</summary>
    public BattleworldSnapshot? Snapshot { get; private set; }

    /// <summary>When the latest snapshot arrived, on the caller's clock.</summary>
    public long SnapshotAtMs { get; private set; }

    /// <summary>The viewer's own player name, as of the latest snapshot.</summary>
    public string ViewerName { get; private set; } = string.Empty;

    /// <summary>The last accepted snapshot serial; <see cref="HasSnapshotSequence" /> says whether one was accepted.</summary>
    public uint LastSnapshotSequence { get; private set; }
    public bool HasSnapshotSequence { get; private set; }

    /// <summary>The notice line: empty with <see cref="NoticeSuccess" /> null when nothing was said yet.</summary>
    public string NoticeText { get; private set; } = string.Empty;
    public bool? NoticeSuccess { get; private set; }
    public bool HasNotice => NoticeSuccess.HasValue;

    //which accepted snapshot the current notice arrived after; an activity change clears notices from before the previous snapshot
    private uint NoticeSnapshotSequence;

    //the last result the viewer was shown, and one that arrived while they were in a match and is still to be shown
    private Guid? SeenResultMatchId;
    private Guid? PendingResultMatchId;

    public BattleworldTab SelectedTab { get; private set; } = BattleworldTab.Play;

    //selections, kept by id across snapshots
    public string? SelectedGameKey { get; private set; }
    public Guid? SelectedRoomId { get; private set; }
    public Guid? SelectedWatchId { get; private set; }
    public string? SelectedRoomMember { get; private set; }
    public string? SelectedPartyMember { get; private set; }

    //scroll offsets: index of the first shown row in each list
    public int GameFirst { get; private set; }
    public int RoomFirst { get; private set; }
    public int WatchFirst { get; private set; }
    public int MemberFirst { get; private set; }
    public int PartyFirst { get; private set; }
    public int ResultFirst { get; private set; }
    public int SettingFirst { get; private set; }
    public int RecordsFilterFirst { get; private set; }

    /// <summary>Half-typed text that is not a password. Snapshots never touch these; sending clears the one it used.</summary>
    public string DraftRoomInvite { get; set; } = string.Empty;
    public string DraftPartyInvite { get; set; } = string.Empty;
    public string DraftJoinCode { get; set; } = string.Empty;

    /// <summary>The access chosen for a new room, cycled by its button.</summary>
    public BattleworldRoomAccess CreateAccess { get; set; } = BattleworldRoomAccess.Public;

    /// <summary>The viewer's own room roster row, found by name.</summary>
    public BattleworldRoomMember? MyRoomMember
        => (Snapshot?.MyRoom?.Members.Items ?? [])
            .FirstOrDefault(m => m.Name.Equals(ViewerName, StringComparison.OrdinalIgnoreCase));

    public BattleworldGame? SelectedGame
        => Snapshot?.Games.Items.FirstOrDefault(g => g.Key.Equals(SelectedGameKey, StringComparison.Ordinal));

    public BattleworldOpenRoom? SelectedRoom
        => Snapshot?.OpenRooms.Items.FirstOrDefault(r => r.Id == SelectedRoomId);

    public BattleworldWatchableMatch? SelectedWatch
        => Snapshot?.WatchableMatches.Items.FirstOrDefault(m => m.Id == SelectedWatchId);

    public BattleworldRoomMember? SelectedMember
        => Snapshot?.MyRoom?.Members.Items.FirstOrDefault(m => m.Name.Equals(SelectedRoomMember, StringComparison.OrdinalIgnoreCase));

    public BattleworldPartyMember? SelectedParty
        => Snapshot?.MyParty?.Members.Items.FirstOrDefault(m => m.Name.Equals(SelectedPartyMember, StringComparison.OrdinalIgnoreCase));

    public bool InRoom => Snapshot?.MyRoom is not null;

    /// <summary>Forgets everything: snapshot, pending actions, notices, drafts, selections and records. The action sequence restarts.</summary>
    public void Reset()
    {
        Snapshot = null;
        SnapshotAtMs = 0;
        ViewerName = string.Empty;
        HasSnapshotSequence = false;
        LastSnapshotSequence = 0;
        NoticeText = string.Empty;
        NoticeSuccess = null;
        NoticeSnapshotSequence = 0;
        SeenResultMatchId = null;
        PendingResultMatchId = null;
        Pending.Clear();
        SettingDrafts.Clear();
        RecordsByType.Clear();
        RecordsRequests.Clear();
        RecordsFailures.Clear();
        RecordsAsked = null;
        RecordsTab = BattleworldRecordsType.MyStatistics;
        NextSequenceValue = 1;
        SelectedTab = BattleworldTab.Play;
        SelectedGameKey = null;
        SelectedRoomId = null;
        SelectedWatchId = null;
        SelectedRoomMember = null;
        SelectedPartyMember = null;
        GameFirst = RoomFirst = WatchFirst = MemberFirst = PartyFirst = ResultFirst = SettingFirst = RecordsFilterFirst = 0;
        DraftRoomInvite = string.Empty;
        DraftPartyInvite = string.Empty;
        DraftJoinCode = string.Empty;
        CreateAccess = BattleworldRoomAccess.Public;
    }

    /// <summary>
    ///     Applies a complete snapshot replacement. A serial that is not newer than the last accepted one (signed
    ///     modular comparison, so the wrap past uint.MaxValue counts as newer) is stale and changes nothing.
    ///     Selections survive by id while their row still exists; scroll offsets are clamped, never reset.
    /// </summary>
    public bool ApplySnapshot(BattleworldSnapshot snapshot, string viewerName, long nowMs)
    {
        if (HasSnapshotSequence && ((int)(snapshot.Sequence - LastSnapshotSequence) <= 0))
            return false;

        var hadPrev = HasSnapshotSequence;
        var prevSequence = LastSnapshotSequence;
        var prevActivity = Snapshot?.Activity.Type;
        var wasInRoom = Snapshot?.MyRoom is not null;

        LastSnapshotSequence = snapshot.Sequence;
        HasSnapshotSequence = true;
        Snapshot = snapshot;
        SnapshotAtMs = nowMs;
        ViewerName = viewerName ?? string.Empty;

        SelectedGameKey = KeepOrFirst(SelectedGameKey, snapshot.Games.Items, g => g.Key, StringComparison.Ordinal);
        SelectedRoomId = KeepOrFirst(SelectedRoomId, snapshot.OpenRooms.Items, r => r.Id);
        SelectedWatchId = KeepOrFirstWatch(SelectedWatchId, snapshot.WatchableMatches.Items);

        var members = snapshot.MyRoom?.Members.Items ?? [];
        SelectedRoomMember = members.Any(m => m.Name.Equals(SelectedRoomMember, StringComparison.OrdinalIgnoreCase))
            ? SelectedRoomMember
            : members.FirstOrDefault()?.Name;

        var party = snapshot.MyParty?.Members.Items ?? [];
        SelectedPartyMember = party.Any(m => m.Name.Equals(SelectedPartyMember, StringComparison.OrdinalIgnoreCase))
            ? SelectedPartyMember
            : party.FirstOrDefault()?.Name;

        if (CurrentRecords is { } heldRecords)
            ClampRecordsFilterFirst(heldRecords.Filters.Items.Count);

        GameFirst = ClampFirst(GameFirst, snapshot.Games.Items.Count);
        RoomFirst = ClampFirst(RoomFirst, snapshot.OpenRooms.Items.Count);
        WatchFirst = ClampFirst(WatchFirst, snapshot.WatchableMatches.Items.Count);
        MemberFirst = ClampFirst(MemberFirst, members.Count);
        PartyFirst = ClampFirst(PartyFirst, party.Count);
        ResultFirst = ClampFirst(ResultFirst, snapshot.LastResult?.Rows.Items.Count ?? 0);
        SettingFirst = ClampFirst(SettingFirst, snapshot.MyRoom?.Settings.Items.Count ?? 0);

        //drafts for settings the room no longer has are dropped; the rest belong to the viewer, not the snapshot
        var settingKeys = new HashSet<string>(snapshot.MyRoom?.Settings.Items.Select(s => s.Key) ?? [], StringComparer.Ordinal);

        foreach (var key in SettingDrafts.Keys.Where(k => !settingKeys.Contains(k)).ToList())
            SettingDrafts.Remove(key);

        //a notice from before the activity change belongs to what the viewer was doing then; one that
        //arrived with or after the change (after the previous snapshot) answers for the new activity
        //("ready", "admission is being processed" and "departure is being processed" are over once it happened)
        var activity = snapshot.Activity.Type;
        var settled = activity is BattleworldActivityType.Match or BattleworldActivityType.Watching || (prevActivity == BattleworldActivityType.Match);

        if (hadPrev && (prevActivity != activity) && NoticeSuccess.HasValue
            && (settled || ((int)(NoticeSnapshotSequence - prevSequence) < 0)))
        {
            NoticeText = string.Empty;
            NoticeSuccess = null;
            NoticeSnapshotSequence = 0;
        }

        //entering a room (create, join, join by code, accepted invitation) shows the room page;
        //a room the viewer was already in never moves them
        if (hadPrev && !wasInRoom && (snapshot.MyRoom is not null))
            SelectedTab = BattleworldTab.Rooms;

        //a result the viewer has not been shown yet opens on the results tab, once, when they are
        //back in the lobby; choosing any tab afterwards is left alone until the next result
        if ((snapshot.LastResult is { } result) && (result.MatchId != SeenResultMatchId) && (result.MatchId != PendingResultMatchId))
            PendingResultMatchId = result.MatchId;

        if ((PendingResultMatchId is { } pending) && (snapshot.Activity.Type is not (BattleworldActivityType.Match or BattleworldActivityType.Watching)))
        {
            SeenResultMatchId = pending;
            PendingResultMatchId = null;
            SelectedTab = BattleworldTab.Results;
        }

        return true;
    }

    /// <summary>Shows a notice. A nonzero action sequence frees only its own pending action; a wrong or old one is ignored entirely. Zero is unsolicited and always shows. A refused records request marks its list failed, so the page says so instead of asking forever.</summary>
    public bool ApplyNotice(BattleworldNotice notice)
    {
        if (notice.ActionSequence != 0)
        {
            if (!Pending.TryGetValue(notice.ActionSequence, out var pending))
                return false;

            Pending.Remove(notice.ActionSequence);

            if (!notice.Success && (pending.Type == BattleworldActionType.RecordsPage) && (RecordsAsked is { } asked))
                RecordsFailures[asked] = string.IsNullOrWhiteSpace(notice.Text) ? RECORDS_REFUSED_TEXT : notice.Text;
        }

        NoticeText = notice.Text ?? string.Empty;
        NoticeSuccess = notice.Success;
        NoticeSnapshotSequence = LastSnapshotSequence;

        return true;
    }

    /// <summary>Expires pending actions older than <see cref="PENDING_TIMEOUT_MS" />. Returns true when anything expired (the notice line changed). An expired records request also marks its list failed, so the page stops saying it is asking.</summary>
    public bool Tick(long nowMs)
    {
        if (Pending.Count == 0)
            return false;

        var expired = Pending.Where(p => (nowMs - p.Value.SentMs) > PENDING_TIMEOUT_MS).ToList();

        if (expired.Count == 0)
            return false;

        foreach (var (sequence, action) in expired)
        {
            Pending.Remove(sequence);

            if ((action.Type == BattleworldActionType.RecordsPage) && (RecordsAsked is { } asked))
                RecordsFailures[asked] = TIMEOUT_NOTICE;
        }

        NoticeText = TIMEOUT_NOTICE;
        NoticeSuccess = false;
        NoticeSnapshotSequence = LastSnapshotSequence;

        return true;
    }

    public bool IsPending(BattleworldActionType type) => Pending.Values.Any(p => p.Type == type);

    public IReadOnlyCollection<uint> PendingSequences => Pending.Keys;

    /// <summary>The next per-connection action sequence: starts at 1, increments modulo 2^32, skipping 0.</summary>
    internal uint NextSequence()
    {
        var sequence = NextSequenceValue;
        NextSequenceValue++;

        if (NextSequenceValue == 0)
            NextSequenceValue = 1;

        return sequence;
    }

    /// <summary>Test hook: places the sequence near the wrap so skipping 0 can be exercised.</summary>
    internal void SetNextSequenceForTests(uint value) => NextSequenceValue = value == 0 ? 1u : value;

    private BattleworldActionArgs Begin(BattleworldActionType type, long nowMs, Action<BattleworldActionArgs> fill)
    {
        var args = new BattleworldActionArgs { Type = type, Sequence = NextSequence() };
        fill(args);
        Pending[args.Sequence] = new BattleworldPendingAction(type, nowMs);

        return args;
    }

    /// <summary>Open/Close carry no button to free, so they are built without a pending entry: a Snapshot, not a Notice, answers Open.</summary>
    private BattleworldActionArgs FireAndForget(BattleworldActionType type)
        => new() { Type = type, Sequence = NextSequence() };

    public BattleworldActionArgs BuildOpen() => FireAndForget(BattleworldActionType.Open);

    /// <summary>Join or leave a queue from the lobby panel, which works before any snapshot and shows the outcome itself.</summary>
    public BattleworldActionArgs BuildQueueAction(BattleworldActionType type, string? gameKey)
    {
        var args = FireAndForget(type);
        args.Name = gameKey;

        return args;
    }

    public BattleworldActionArgs BuildClose() => FireAndForget(BattleworldActionType.Close);

    //--- viewer choices (tab, selections, scroll) ---

    public void SelectTab(BattleworldTab tab)
    {
        SelectedTab = tab;

        //choosing the results tab by hand counts as having seen the result waiting there
        if ((tab == BattleworldTab.Results) && (PendingResultMatchId is { } pending))
        {
            SeenResultMatchId = pending;
            PendingResultMatchId = null;
        }
    }

    public void SelectGame(string? key)
    {
        SelectedGameKey = key;
        GameFirst = EnsureVisible(GameFirst, Snapshot?.Games.Items.Select(g => g.Key).ToList() ?? [], BattleworldLobbyLayout.PlayRows(0), v => v.Equals(key, StringComparison.Ordinal));
    }

    public void SelectRoom(Guid? id)
    {
        SelectedRoomId = id;
        RoomFirst = EnsureVisible(RoomFirst, Snapshot?.OpenRooms.Items.Select(r => (object)r.Id).ToList() ?? [], BattleworldLobbyLayout.RoomsRows(0), v => v.Equals(id));
    }

    public void SelectWatch(Guid? id)
    {
        SelectedWatchId = id;
        WatchFirst = EnsureVisible(WatchFirst, Snapshot?.WatchableMatches.Items.Select(m => (object)m.Id).ToList() ?? [], BattleworldLobbyLayout.WatchRows(0), v => v.Equals(id));
    }

    public void SelectRoomMember(string? name)
    {
        SelectedRoomMember = name;
        MemberFirst = EnsureVisible(MemberFirst, Snapshot?.MyRoom?.Members.Items.Select(m => (object)m.Name).ToList() ?? [], BattleworldLobbyLayout.MEMBER_ROWS, v => (v as string)?.Equals(name, StringComparison.OrdinalIgnoreCase) == true);
    }

    public void SelectPartyMember(string? name)
    {
        SelectedPartyMember = name;
        PartyFirst = EnsureVisible(PartyFirst, Snapshot?.MyParty?.Members.Items.Select(m => (object)m.Name).ToList() ?? [], BattleworldLobbyLayout.MEMBER_ROWS, v => (v as string)?.Equals(name, StringComparison.OrdinalIgnoreCase) == true);
    }

    /// <summary>Moves a list's first shown row by whole pages, clamped to the last page.</summary>
    public void Page(string list, int direction, int count, int pageSize)
    {
        var first = list switch
        {
            "game" => GameFirst,
            "room" => RoomFirst,
            "watch" => WatchFirst,
            "member" => MemberFirst,
            "party" => PartyFirst,
            "result" => ResultFirst,
            "setting" => SettingFirst,
            "filter" => RecordsFilterFirst,
            _ => 0
        };

        var maxFirst = Math.Max(0, count - pageSize);
        var next = Math.Clamp(first + (direction * pageSize), 0, maxFirst);

        switch (list)
        {
            case "game": GameFirst = next; break;
            case "room": RoomFirst = next; break;
            case "watch": WatchFirst = next; break;
            case "member": MemberFirst = next; break;
            case "party": PartyFirst = next; break;
            case "result": ResultFirst = next; break;
            case "setting": SettingFirst = next; break;
            case "filter": RecordsFilterFirst = next; break;
        }
    }

    /// <summary>Keeps the setting scroll inside the page actually shown (fewer rows show when invitations are up).</summary>
    public void ClampSettingFirst(int count, int pageSize)
    {
        var maxFirst = Math.Max(0, count - Math.Max(1, pageSize));
        SettingFirst = Math.Clamp(SettingFirst, 0, maxFirst);
    }

    /// <summary>The first shown row adjusted so <paramref name="first" /> still shows the selection after a snapshot.</summary>
    public static int ClampFirst(int first, int count)
        => count == 0 ? 0 : Math.Clamp(first, 0, count - 1);

    private static int EnsureVisible<T>(int first, IReadOnlyList<T> ids, int pageSize, Func<T, bool> matches)
    {
        //the selection itself was just set by the caller; matches() finds it in the list

        var index = -1;

        for (var i = 0; i < ids.Count; i++)
            if (matches(ids[i]))
            {
                index = i;
                break;
            }

        if (index < 0)
            return first;

        if (index < first)
            return index;

        return index >= (first + pageSize) ? index - pageSize + 1 : first;
    }

    private static string? KeepOrFirst<T>(string? selected, IReadOnlyList<T> items, Func<T, string> keyOf, StringComparison comparison)
        => (selected is not null && items.Any(i => keyOf(i).Equals(selected, comparison)))
            ? selected
            : items.FirstOrDefault() is { } first ? keyOf(first) : null;

    private static Guid? KeepOrFirst(Guid? selected, IReadOnlyList<BattleworldOpenRoom> items, Func<BattleworldOpenRoom, Guid> keyOf)
        => (selected.HasValue && items.Any(i => keyOf(i) == selected.Value))
            ? selected
            : items.FirstOrDefault() is { } first ? keyOf(first) : null;

    private static Guid? KeepOrFirstWatch(Guid? selected, IReadOnlyList<BattleworldWatchableMatch> items)
        => (selected.HasValue && items.Any(i => i.Id == selected.Value))
            ? selected
            : items.FirstOrDefault()?.Id;

    //--- setting drafts ---

    /// <summary>The viewer's draft for a setting, or its current value while nothing was typed.</summary>
    public string SettingDraft(BattleworldSetting setting)
        => SettingDrafts.TryGetValue(setting.Key, out var draft) ? draft : setting.CurrentValue;

    /// <summary>Records half-typed setting text. Typing back to the current value drops the draft.</summary>
    public void SetSettingDraft(BattleworldSetting setting, string text)
    {
        if (text.Equals(setting.CurrentValue, StringComparison.Ordinal))
            SettingDrafts.Remove(setting.Key);
        else
            SettingDrafts[setting.Key] = text;
    }

    public void ClearSettingDraft(string key) => SettingDrafts.Remove(key);

    public bool HasSettingDraft(string key) => SettingDrafts.ContainsKey(key);

    //--- clocks (local, between snapshots) ---

    private long ElapsedWholeSeconds(long nowMs)
    {
        var elapsed = (nowMs - SnapshotAtMs) / 1000;

        return elapsed < 0 ? 0 : elapsed;
    }

    private static uint SaturatingAdd(uint value, long extraSeconds)
    {
        if (extraSeconds <= 0)
            return value;

        var sum = value + (ulong)extraSeconds;

        return sum > uint.MaxValue ? uint.MaxValue : (uint)sum;
    }

    /// <summary>Seconds since the current activity began, counted locally since the snapshot.</summary>
    public uint ActivitySecondsNow(long nowMs)
        => Snapshot is null ? 0 : SaturatingAdd(Snapshot.Activity.SecondsElapsed, ElapsedWholeSeconds(nowMs));

    /// <summary>Ready-check seconds left, counted down locally; zero stays zero.</summary>
    public uint? ReadySecondsLeftNow(long nowMs)
    {
        var left = Snapshot?.MyRoom?.ReadyCheckSecondsLeft;

        if (left is null)
            return null;

        var decremented = left.Value - ElapsedWholeSeconds(nowMs);

        return decremented < 0 ? 0u : (uint)decremented;
    }

    /// <summary>An invitation's seconds left, counted down locally.</summary>
    public uint InvitationSecondsLeftNow(BattleworldInvitation invitation, long nowMs)
    {
        var left = invitation.SecondsLeft - ElapsedWholeSeconds(nowMs);

        return left < 0 ? 0u : (uint)left;
    }

    public uint WatchSecondsNow(BattleworldWatchableMatch match, long nowMs)
        => SaturatingAdd(match.SecondsRunning, ElapsedWholeSeconds(nowMs));

    public uint ResultSecondsAgoNow(long nowMs)
        => Snapshot?.LastResult is { } result ? SaturatingAdd(result.SecondsAgo, ElapsedWholeSeconds(nowMs)) : 0;

    /// <summary><c>m:ss</c>, or <c>h:mm:ss</c> from an hour up.</summary>
    public static string FormatClock(uint seconds)
    {
        if (seconds >= 3600)
            return $"{seconds / 3600}:{(seconds % 3600) / 60:00}:{seconds % 60:00}";

        return $"{seconds / 60}:{seconds % 60:00}";
    }

    /// <summary>The status bar line: what the viewer is doing now, with its running clock.</summary>
    public string ActivityText(long nowMs)
    {
        if (Snapshot is null)
            return "Battleworld";

        var activity = Snapshot.Activity;

        return activity.Type switch
        {
            BattleworldActivityType.Queued => $"Queued for {GameName(activity.GameKey)} - {FormatClock(ActivitySecondsNow(nowMs))}",
            BattleworldActivityType.Room => $"In a room: {GameName(activity.GameKey)}",
            BattleworldActivityType.ReadyCheck => $"Ready check - {ReadySecondsLeftNow(nowMs) ?? 0} seconds left",
            BattleworldActivityType.Match => $"In a match: {GameName(activity.GameKey)} - {FormatClock(ActivitySecondsNow(nowMs))}",
            BattleworldActivityType.Watching => $"Watching: {GameName(activity.GameKey)} - {FormatClock(ActivitySecondsNow(nowMs))}",
            _ => "Battleworld lobby"
        };
    }

    public string GameName(string gameKey)
    {
        if (string.IsNullOrEmpty(gameKey))
            return "a game";

        var game = Snapshot?.Games.Items.FirstOrDefault(g => g.Key.Equals(gameKey, StringComparison.Ordinal));

        return game is null ? gameKey : game.Name;
    }

    /// <summary>"+N more" for a list the snapshot cut, or empty when the list is complete.</summary>
    public static string OmittedNote<T>(BattleworldList<T> list)
        => list.Omitted > 0 ? $" (+{list.Omitted} more)" : string.Empty;

    //--- which buttons are possible ---

    /// <summary>The status bar's one obvious button for the current activity.</summary>
    public BattleworldActivityAction PrimaryAction => Snapshot?.Activity.Type switch
    {
        BattleworldActivityType.Queued => BattleworldActivityAction.LeaveQueue,
        BattleworldActivityType.Room => BattleworldActivityAction.LeaveRoom,
        BattleworldActivityType.ReadyCheck => BattleworldActivityAction.Ready,
        BattleworldActivityType.Match => BattleworldActivityAction.LeaveMatch,
        BattleworldActivityType.Watching => BattleworldActivityAction.LeaveWatching,
        _ => BattleworldActivityAction.None
    };

    public string PrimaryActionLabel => PrimaryAction switch
    {
        BattleworldActivityAction.LeaveQueue => "Leave queue",
        BattleworldActivityAction.LeaveRoom => "Leave room",
        BattleworldActivityAction.Ready => "Ready",
        BattleworldActivityAction.LeaveMatch => "Leave match",
        BattleworldActivityAction.LeaveWatching => "Stop watching",
        _ => string.Empty
    };

    /// <summary>Idle in the lobby: free to queue, create or join a room.</summary>
    public bool IsIdle => Snapshot?.Activity.Type == BattleworldActivityType.None;

    public bool CanQuickMatch => IsIdle && (SelectedGame is not null);
    public bool CanCreateRoom => IsIdle && (SelectedGame is not null);
    public bool CanJoinSelectedRoom => IsIdle && (SelectedRoom is not null);
    public bool CanWatchSelected => (SelectedWatch is not null)
        && (Snapshot?.Activity.Type is not (BattleworldActivityType.Match or BattleworldActivityType.Watching));

    public bool CanReturnToUnora => Snapshot?.CanReturnToUnora == true;
    public string ReturnReason => Snapshot?.ReturnReason ?? string.Empty;

    public bool IsHost => Snapshot?.MyRoom?.IsHost == true;

    /// <summary>Settings are the host's alone; everyone else reads them.</summary>
    public bool CanChangeSettings => IsHost;

    public bool CanStartReadyCheck => IsHost && (Snapshot?.MyRoom?.ReadyCheckSecondsLeft is null);

    /// <summary>Ready while a ready check runs and the viewer has not agreed yet. The host is in the check too.</summary>
    public bool CanReady => (Snapshot?.MyRoom?.ReadyCheckSecondsLeft is not null) && (MyRoomMember?.Ready != true);

    public bool CanCancelRoom => IsHost;

    public bool CanLeaveRoom => InRoom;

    public bool CanInviteToRoom(string name) => InRoom && !string.IsNullOrWhiteSpace(name);

    public bool CanRemoveSelectedMember => IsHost && (SelectedMember is { } member)
        && !member.Name.Equals(ViewerName, StringComparison.OrdinalIgnoreCase);

    public bool CanChooseTeam => (Snapshot?.MyRoom?.TeamCount ?? 0) > 0;

    /// <summary>The viewer's current team, or -1 for automatic/unassigned.</summary>
    public int MyTeam => MyRoomMember?.Team is { } team ? team : -1;

    public bool CanRematch => Snapshot?.LastResult?.CanRematch == true;

    public bool IsPartyLeader => Snapshot?.MyParty is { } party
        && party.LeaderName.Equals(ViewerName, StringComparison.OrdinalIgnoreCase);

    public bool CanPartyInvite(string name) => !string.IsNullOrWhiteSpace(name);

    public bool CanKickSelectedPartyMember => IsPartyLeader && (SelectedParty is { } member)
        && !member.Name.Equals(ViewerName, StringComparison.OrdinalIgnoreCase);

    public bool CanMakeSelectedLeader => CanKickSelectedPartyMember;

    public bool CanLeaveParty => Snapshot?.MyParty is not null;

    //--- actions: each checks its own possibility, assigns the sequence and waits for its Notice ---

    public bool TryQuickMatch(string gameKey, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!CanQuickMatch || string.IsNullOrEmpty(gameKey))
            return false;

        args = Begin(BattleworldActionType.QuickMatch, nowMs, a => a.Name = gameKey);
        return true;
    }

    public bool TryLeaveQueue(long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (Snapshot?.Activity.Type != BattleworldActivityType.Queued)
            return false;

        args = Begin(BattleworldActionType.LeaveQueue, nowMs, _ => { });
        return true;
    }

    public bool TryLeaveRoom(long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (Snapshot?.MyRoom is not { } room)
            return false;

        args = Begin(BattleworldActionType.LeaveRoom, nowMs, a => a.Id = room.Id);
        return true;
    }

    public bool TryLeaveMatch(long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if ((Snapshot?.Activity.Type != BattleworldActivityType.Match) || (Snapshot.Activity.Id is not { } id))
            return false;

        args = Begin(BattleworldActionType.LeaveMatch, nowMs, a => a.Id = id);
        return true;
    }

    public bool TryLeaveWatching(long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if ((Snapshot?.Activity.Type != BattleworldActivityType.Watching) || (Snapshot.Activity.Id is not { } id))
            return false;

        args = Begin(BattleworldActionType.LeaveWatching, nowMs, a => a.Id = id);
        return true;
    }

    /// <summary>Password text is sent only for Password access; other accesses leave Text absent.</summary>
    public bool TryCreateRoom(string gameKey, BattleworldRoomAccess access, string? password, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!CanCreateRoom || string.IsNullOrEmpty(gameKey))
            return false;

        if ((access == BattleworldRoomAccess.Password) && string.IsNullOrEmpty(password))
            return false;

        args = Begin(BattleworldActionType.CreateRoom, nowMs, a =>
        {
            a.Name = gameKey;
            a.Number = (int)access;
            a.Text = access == BattleworldRoomAccess.Password ? password : null;
        });
        return true;
    }

    /// <summary>Password text is sent only when the room requires one.</summary>
    public bool TryJoinRoom(BattleworldOpenRoom room, string? password, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!CanJoinSelectedRoom || (room.Id != SelectedRoomId))
            return false;

        if ((room.Access == BattleworldRoomAccess.Password) && string.IsNullOrEmpty(password))
            return false;

        args = Begin(BattleworldActionType.JoinRoom, nowMs, a =>
        {
            a.Id = room.Id;
            a.Text = room.Access == BattleworldRoomAccess.Password ? password : null;
        });
        return true;
    }

    /// <summary>Code goes in Name and the optional password in Text, so both fit. Sending clears the code draft.</summary>
    public bool TryJoinByCode(string code, string? password, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!IsIdle || string.IsNullOrWhiteSpace(code))
            return false;

        args = Begin(BattleworldActionType.JoinByCode, nowMs, a =>
        {
            a.Name = code.Trim();
            a.Text = string.IsNullOrEmpty(password) ? null : password;
        });
        DraftJoinCode = string.Empty;
        return true;
    }

    public bool TryInviteToRoom(string name, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!CanInviteToRoom(name) || (Snapshot?.MyRoom is not { } room))
            return false;

        var invited = name.Trim();
        args = Begin(BattleworldActionType.InviteToRoom, nowMs, a =>
        {
            a.Id = room.Id;
            a.Name = invited;
        });
        DraftRoomInvite = string.Empty;
        return true;
    }

    public bool TryRemoveFromRoom(string memberName, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!IsHost || (Snapshot?.MyRoom is not { } room)
            || memberName.Equals(ViewerName, StringComparison.OrdinalIgnoreCase))
            return false;

        args = Begin(BattleworldActionType.RemoveFromRoom, nowMs, a =>
        {
            a.Id = room.Id;
            a.Name = memberName;
        });
        return true;
    }

    /// <summary>Zero-based team, or -1 for automatic assignment.</summary>
    public bool TryChooseTeam(int team, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!CanChooseTeam || (Snapshot?.MyRoom is not { } room) || (team < -1) || (team >= room.TeamCount))
            return false;

        args = Begin(BattleworldActionType.ChooseTeam, nowMs, a =>
        {
            a.Id = room.Id;
            a.Number = team;
        });
        return true;
    }

    public bool TryChangeSetting(string settingKey, string value, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!CanChangeSettings || (Snapshot?.MyRoom is not { } room))
            return false;

        args = Begin(BattleworldActionType.ChangeSetting, nowMs, a =>
        {
            a.Id = room.Id;
            a.Name = settingKey;
            a.Text = value;
        });
        ClearSettingDraft(settingKey);
        return true;
    }

    public bool TryStartReadyCheck(long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!CanStartReadyCheck || (Snapshot?.MyRoom is not { } room))
            return false;

        args = Begin(BattleworldActionType.StartReadyCheck, nowMs, a => a.Id = room.Id);
        return true;
    }

    public bool TryReady(long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!CanReady || (Snapshot?.MyRoom is not { } room))
            return false;

        args = Begin(BattleworldActionType.Ready, nowMs, a => a.Id = room.Id);
        return true;
    }

    public bool TryCancelRoom(long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!CanCancelRoom || (Snapshot?.MyRoom is not { } room))
            return false;

        args = Begin(BattleworldActionType.Cancel, nowMs, a => a.Id = room.Id);
        return true;
    }

    public bool TryWatch(Guid matchId, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!CanWatchSelected || (matchId != SelectedWatchId))
            return false;

        args = Begin(BattleworldActionType.Watch, nowMs, a => a.Id = matchId);
        return true;
    }

    public bool TryRematch(long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (Snapshot?.LastResult is not { } result || !result.CanRematch)
            return false;

        args = Begin(BattleworldActionType.Rematch, nowMs, a => a.Id = result.MatchId);
        return true;
    }

    public bool TryPartyInvite(string name, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!CanPartyInvite(name))
            return false;

        args = Begin(BattleworldActionType.PartyInvite, nowMs, a => a.Name = name.Trim());
        DraftPartyInvite = string.Empty;
        return true;
    }

    /// <summary>Party acceptances also carry the inviting leader's name; room acceptances carry only the room id.</summary>
    public bool TryAccept(BattleworldInvitation invitation, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        args = Begin(BattleworldActionType.Accept, nowMs, a =>
        {
            a.Id = invitation.Id;
            a.Number = (int)invitation.Type;
            a.Name = invitation.Type == BattleworldInvitationType.Party ? invitation.From : null;
        });
        return true;
    }

    public bool TryDecline(BattleworldInvitation invitation, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        args = Begin(BattleworldActionType.Decline, nowMs, a =>
        {
            a.Id = invitation.Id;
            a.Number = (int)invitation.Type;
        });
        return true;
    }

    public bool TryPartyKick(string memberName, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!CanKickSelectedPartyMember)
            return false;

        args = Begin(BattleworldActionType.PartyKick, nowMs, a => a.Name = memberName);
        return true;
    }

    public bool TryPartyLeave(long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!CanLeaveParty)
            return false;

        args = Begin(BattleworldActionType.PartyLeave, nowMs, _ => { });
        return true;
    }

    public bool TryPartyMakeLeader(string memberName, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!CanMakeSelectedLeader)
            return false;

        args = Begin(BattleworldActionType.PartyMakeLeader, nowMs, a => a.Name = memberName);
        return true;
    }

    public bool TryReturnToUnora(long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        if (!CanReturnToUnora)
            return false;

        args = Begin(BattleworldActionType.ReturnToUnora, nowMs, _ => { });
        return true;
    }

    /// <summary>Runs the status bar's obvious action for the current activity.</summary>
    public bool TryPrimaryAction(long nowMs, out BattleworldActionArgs args)
    {
        switch (PrimaryAction)
        {
            case BattleworldActivityAction.LeaveQueue:
                return TryLeaveQueue(nowMs, out args);
            case BattleworldActivityAction.LeaveRoom:
                return TryLeaveRoom(nowMs, out args);
            case BattleworldActivityAction.Ready:
                return TryReady(nowMs, out args);
            case BattleworldActivityAction.LeaveMatch:
                return TryLeaveMatch(nowMs, out args);
            case BattleworldActivityAction.LeaveWatching:
                return TryLeaveWatching(nowMs, out args);
            default:
                args = null!;
                return false;
        }
    }

    //--- records ---

    private readonly record struct RecordsRequest(string? GameKey, string? SeasonKey, bool HasData);

    public BattleworldRecordsType RecordsTab { get; private set; } = BattleworldRecordsType.MyStatistics;

    public BattleworldRecords? CurrentRecords
        => RecordsByType.TryGetValue(RecordsTab, out var records) ? records : null;

    /// <summary>How the shown records list is doing. A refused or expired list is Failed, never still Loading.</summary>
    public BattleworldRecordsLoadState CurrentRecordsLoadState
    {
        get
        {
            if (CurrentRecords is not null)
                return BattleworldRecordsLoadState.Ready;

            if (IsPending(BattleworldActionType.RecordsPage))
                return BattleworldRecordsLoadState.Loading;

            return RecordsFailures.ContainsKey(RecordsTab) ? BattleworldRecordsLoadState.Failed : BattleworldRecordsLoadState.NotAsked;
        }
    }

    /// <summary>The records page line for the shown list: asking, the refusal in plain words, or nothing recorded yet.</summary>
    public string CurrentRecordsStatusText
    {
        get
        {
            if (CurrentRecords is { } records)
                return records.Rows.Items.Count == 0 ? "Nothing recorded here yet." : string.Empty;

            if (RecordsFailures.TryGetValue(RecordsTab, out var failure))
                return failure;

            return "Asking Battleworld...";
        }
    }

    /// <summary>Only the loading list's own tab button waits; the other tabs stay usable so the player can switch instead of waiting.</summary>
    public bool IsRecordsTabButtonEnabled(BattleworldRecordsType type)
        => !(IsPending(BattleworldActionType.RecordsPage) && (type == RecordsTab));

    public BattleworldRecords? RecordsFor(BattleworldRecordsType type)
        => RecordsByType.TryGetValue(type, out var records) ? records : null;

    /// <summary>Packs a records request: page in the high bits, the list in the low byte. Page is clamped to 0..65535.</summary>
    public static int PackRecordsPage(int page, BattleworldRecordsType type)
        => (Math.Clamp(page, 0, 65535) << 8) | (byte)type;

    public static (int Page, BattleworldRecordsType Type) UnpackRecordsPage(int number)
        => ((number >> 8) & 0xFFFF, (BattleworldRecordsType)(number & 0xFF));

    /// <summary>Replaces one records list; other lists and the viewer's filters are kept. Pages never merge.</summary>
    public void ApplyRecords(BattleworldRecords records)
    {
        RecordsByType[records.Type] = records;
        RecordsFailures.Remove(records.Type);

        if (records.Type == RecordsTab)
            ClampRecordsFilterFirst(records.Filters.Items.Count);

        if (RecordsRequests.TryGetValue(records.Type, out var request))
            RecordsRequests[records.Type] = request with { HasData = true };
        else
            RecordsRequests[records.Type] = new RecordsRequest(null, null, true);
    }

    /// <summary>The filter pair next requested for a list, as last chosen (null game / null season by default).</summary>
    public (string? GameKey, string? SeasonKey) RecordsFilterFor(BattleworldRecordsType type)
        => RecordsRequests.TryGetValue(type, out var request)
            ? (request.GameKey, request.SeasonKey)
            : (null, null);

    /// <summary>Asks for the current records tab's first page when nothing for its filter is held or in flight from a filter change.</summary>
    public bool TryEnsureRecords(long nowMs, out BattleworldActionArgs args)
    {
        args = null!;

        if (IsPending(BattleworldActionType.RecordsPage))
            return false;

        if (RecordsRequests.TryGetValue(RecordsTab, out var request) && request.HasData)
            return false;

        //my statistics and the leaderboard are always about one game; the other lists start with all of them
        var firstGame = RecordsTab is BattleworldRecordsType.MyStatistics or BattleworldRecordsType.Leaderboard
            ? SelectedGameKey ?? Snapshot?.Games.Items.FirstOrDefault()?.Key
            : null;

        return TryRecordsPage(RecordsTab, 0,
                              RecordsRequests.TryGetValue(RecordsTab, out var r) ? r.GameKey ?? firstGame : firstGame,
                              RecordsRequests.TryGetValue(RecordsTab, out var r2) ? r2.SeasonKey : null,
                              nowMs, out args);
    }

    /// <summary>Asks for the shown list when the player switched to it while another list was still loading. Never repeats a request for the same list, so a refusal cannot start a loop.</summary>
    public bool TryContinueRecords(long nowMs, out BattleworldActionArgs args)
        => TryContinueRecords(true, nowMs, out args);

    /// <summary>The continuation decision, including whether the window is showing: a hidden window asks for nothing.</summary>
    public bool TryContinueRecords(bool windowVisible, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        return windowVisible && (SelectedTab == BattleworldTab.Records) && (RecordsAsked != RecordsTab) && CurrentRecords is null && TryEnsureRecords(nowMs, out args);
    }

    private BattleworldRecordsType? RecordsAsked;

    /// <summary>Switches the records tab, asking for its first page when it holds nothing yet.</summary>
    public bool TrySelectRecordsTab(BattleworldRecordsType type, long nowMs, out BattleworldActionArgs args)
    {
        RecordsTab = type;
        RecordsFilterFirst = 0;
        return TryEnsureRecords(nowMs, out args);
    }

    /// <summary>Chooses a filter from the current page's filters and asks for that combination's first page.</summary>
    public bool TrySelectRecordsFilter(BattleworldRecordsFilter filter, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        RecordsFilterFirst = 0;
        RecordsRequests[RecordsTab] = new RecordsRequest(filter.GameKey, filter.SeasonKey, false);
        return TryRecordsPage(RecordsTab, 0, filter.GameKey, filter.SeasonKey, nowMs, out args);
    }

    public bool TryRecordsPage(BattleworldRecordsType type, int page, string? gameKey, string? seasonKey, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;
        var packed = PackRecordsPage(page, type);
        RecordsAsked = type;
        RecordsFailures.Remove(type);

        args = Begin(BattleworldActionType.RecordsPage, nowMs, a =>
        {
            a.Number = packed;
            a.Name = gameKey;
            a.Text = seasonKey;
        });

        if (!RecordsRequests.ContainsKey(type) || (RecordsRequests[type].GameKey != gameKey) || (RecordsRequests[type].SeasonKey != seasonKey))
            RecordsRequests[type] = new RecordsRequest(gameKey, seasonKey, false);

        return true;
    }

    /// <summary>The next page button's request, clamped server-side; null at the ends.</summary>
    public bool TryRecordsTurn(int direction, long nowMs, out BattleworldActionArgs args)
    {
        args = null!;

        if (CurrentRecords is not { } records || (records.PageCount == 0))
            return false;

        var page = records.Page + direction;

        if ((page < 0) || (page >= records.PageCount))
            return false;

        var (gameKey, seasonKey) = RecordsFilterFor(RecordsTab);
        return TryRecordsPage(RecordsTab, page, gameKey, seasonKey, nowMs, out args);
    }

    /// <summary>Which filter button is lit: the held request's pair matched against the current filters.</summary>
    public bool IsFilterSelected(BattleworldRecordsFilter filter)
    {
        var (gameKey, seasonKey) = RecordsFilterFor(RecordsTab);
        return gameKey == filter.GameKey && seasonKey == filter.SeasonKey;
    }

    /// <summary>The next selectable value after <paramref name="current" /> in a setting's allowed values, wrapping around.</summary>
    public static string? NextAllowedValue(BattleworldSetting setting, int direction)
    {
        var values = setting.AllowedValues.Items;

        if (values.Count == 0)
            return null;

        var index = -1;

        for (var i = 0; i < values.Count; i++)
            if (values[i].Equals(setting.CurrentValue, StringComparison.Ordinal))
            {
                index = i;
                break;
            }

        var next = index < 0
            ? (direction > 0 ? 0 : values.Count - 1)
            : ((index + direction) % values.Count + values.Count) % values.Count;

        return values[next];
    }

    private void ClampRecordsFilterFirst(int filterCount)
    {
        var pageSize = BattleworldLobbyLayout.RECORD_FILTER_BUTTONS;
        RecordsFilterFirst = Math.Clamp(RecordsFilterFirst, 0, Math.Max(0, filterCount - pageSize));
    }

    /// <summary>True for the invariant boolean spelling the contract uses.</summary>
    public static string FlipBoolean(string current)
        => current.Equals("true", StringComparison.OrdinalIgnoreCase) ? "false" : "true";

    /// <summary>How a boolean setting reads in the window.</summary>
    public static string BooleanCaption(string current)
        => current.Equals("true", StringComparison.OrdinalIgnoreCase) ? "On" : "Off";
}





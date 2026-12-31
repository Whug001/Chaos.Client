#region
using Chaos.Client.ViewModel.Battleworld;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Client;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
#endregion

namespace Chaos.Client.Tests.Battleworld;

public class BattleworldLobbyStateTests
{
    private static readonly Guid RoomId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid MatchId = Guid.Parse("aaaaaaaa-1111-2222-3333-444444444444");
    private static readonly Guid WatchId = Guid.Parse("bbbbbbbb-1111-2222-3333-444444444444");

    private static BattleworldList<T> List<T>(params T[] items) => new() { Items = items };

    private static BattleworldGame Game(string key, string name = "Game") => new() { Key = key, Name = name, Description = "Desc", MinimumPlayers = 2, MaximumPlayers = 8 };

    private static BattleworldRoom Room(bool isHost = true, uint? readyLeft = null, bool meReady = false, byte teams = 2)
        => new()
        {
            Id = RoomId,
            Code = "ABC123",
            Access = BattleworldRoomAccess.Public,
            IsHost = isHost,
            Members = List(
                new BattleworldRoomMember { Name = "You", Team = 0, Ready = meReady, IsHost = isHost },
                new BattleworldRoomMember { Name = "Mara", Team = 1, Ready = false, IsHost = !isHost }),
            Settings = List(new BattleworldSetting { Key = "rounds", Label = "Rounds", Kind = BattleworldSettingKind.Integer, CurrentValue = "3" }),
            ReadyCheckSecondsLeft = readyLeft,
            TeamCount = teams
        };

    private static BattleworldSnapshot Snapshot(
        uint sequence = 1,
        BattleworldActivityType activity = BattleworldActivityType.None,
        BattleworldRoom? room = null,
        BattleworldParty? party = null)
        => new()
        {
            Sequence = sequence,
            Games = List(Game("br", "Battle Royale"), Game("ft", "Freeze Tag")),
            OpenRooms = List(new BattleworldOpenRoom { Id = RoomId, GameKey = "br", HostName = "Mara", Players = 1, MaximumPlayers = 8, Access = BattleworldRoomAccess.Password }),
            Activity = new BattleworldActivity { Type = activity, GameKey = "br", SecondsElapsed = 65, Id = activity is BattleworldActivityType.Match or BattleworldActivityType.Watching ? MatchId : null },
            MyRoom = room,
            MyParty = party,
            Invitations = List(new BattleworldInvitation { Type = BattleworldInvitationType.Party, Id = MatchId, From = "Mara", SecondsLeft = 30 }),
            WatchableMatches = List(new BattleworldWatchableMatch { Id = WatchId, GameKey = "br", Players = 5, SecondsRunning = 125 }),
            LastResult = new BattleworldLastResult { MatchId = MatchId, GameName = "Battle Royale", SecondsAgo = 10, CanRematch = true, Rows = List(new BattleworldResultRow { Place = 1, Name = "You", Mine = true, Winner = true, Score = 9 }) },
            CanReturnToUnora = true
        };

    private static BattleworldLobbyState StateWith(BattleworldSnapshot snapshot, long nowMs = 1000)
    {
        var state = new BattleworldLobbyState();
        state.ApplySnapshot(snapshot, "You", nowMs);
        return state;
    }

    [Test]
    public async Task Snapshot_keeps_selection_drafts_and_scroll_by_id()
    {
        var state = StateWith(Snapshot(room: Room()));
        state.SelectGame("ft");
        state.Page("game", 0, 2, 7);
        state.DraftRoomInvite = "Mara";
        state.SetSettingDraft(state.Snapshot!.MyRoom!.Settings.Items[0], "7");

        var next = Snapshot(sequence: 2, room: Room());
        next.Games = List(Game("ft", "Freeze Tag"), Game("br", "Battle Royale"));

        state.ApplySnapshot(next, "You", 2000).Should().BeTrue();
        state.SelectedGameKey.Should().Be("ft");
        state.DraftRoomInvite.Should().Be("Mara");
        state.SettingDraft(next.MyRoom!.Settings.Items[0]).Should().Be("7");
        state.SelectedRoomMember.Should().Be("You");

        await Task.CompletedTask;
    }

    [Test]
    public async Task Snapshot_missing_selection_falls_back_to_first()
    {
        var state = StateWith(Snapshot());
        state.SelectGame("ft");

        var next = Snapshot(sequence: 2);
        next.Games = List(Game("br", "Battle Royale"));

        state.ApplySnapshot(next, "You", 2000).Should().BeTrue();
        state.SelectedGameKey.Should().Be("br");

        await Task.CompletedTask;
    }

    [Test]
    public async Task Snapshot_rejects_stale_and_duplicate_serials_but_accepts_wrap()
    {
        var state = StateWith(Snapshot(sequence: uint.MaxValue - 1));

        state.ApplySnapshot(Snapshot(sequence: uint.MaxValue - 1), "You", 2000).Should().BeFalse();
        state.ApplySnapshot(Snapshot(sequence: uint.MaxValue - 2), "You", 2000).Should().BeFalse();
        state.ApplySnapshot(Snapshot(sequence: uint.MaxValue), "You", 2000).Should().BeTrue();
        state.ApplySnapshot(Snapshot(sequence: 0), "You", 2000).Should().BeTrue("wrap past max is newer");
        state.ApplySnapshot(Snapshot(sequence: uint.MaxValue), "You", 2000).Should().BeFalse("older after wrap");

        await Task.CompletedTask;
    }

    [Test]
    public async Task Action_sequence_starts_at_one_and_skips_zero_at_wrap()
    {
        var state = new BattleworldLobbyState();
        state.SetNextSequenceForTests(uint.MaxValue);

        state.BuildOpen().Sequence.Should().Be(uint.MaxValue);
        state.BuildOpen().Sequence.Should().Be(1);

        await Task.CompletedTask;
    }

    [Test]
    public async Task Notice_frees_only_its_pending_action_and_wrong_or_old_notices_are_ignored()
    {
        var state = StateWith(Snapshot());
        state.TryQuickMatch("br", 1000, out var args).Should().BeTrue();
        state.IsPending(BattleworldActionType.QuickMatch).Should().BeTrue();

        state.ApplyNotice(new BattleworldNotice { Success = true, ActionSequence = args.Sequence + 9, Text = "wrong" }).Should().BeFalse();
        state.IsPending(BattleworldActionType.QuickMatch).Should().BeTrue();
        state.HasNotice.Should().BeFalse();

        state.ApplyNotice(new BattleworldNotice { Success = false, ActionSequence = args.Sequence, Text = "Full" }).Should().BeTrue();
        state.IsPending(BattleworldActionType.QuickMatch).Should().BeFalse();
        state.NoticeText.Should().Be("Full");
        state.NoticeSuccess.Should().BeFalse();

        //the same notice again is old now
        state.ApplyNotice(new BattleworldNotice { Success = true, ActionSequence = args.Sequence, Text = "again" }).Should().BeFalse();
        state.NoticeText.Should().Be("Full");

        //unsolicited (zero) always shows
        state.ApplyNotice(new BattleworldNotice { Success = true, ActionSequence = 0, Text = "Hello" }).Should().BeTrue();
        state.NoticeText.Should().Be("Hello");
        state.NoticeSuccess.Should().BeTrue();

        await Task.CompletedTask;
    }

    [Test]
    public async Task Pending_action_times_out_after_five_seconds()
    {
        var state = StateWith(Snapshot());
        state.TryQuickMatch("br", 1000, out _).Should().BeTrue();

        state.Tick(5999).Should().BeFalse();
        state.IsPending(BattleworldActionType.QuickMatch).Should().BeTrue();

        state.Tick(6001).Should().BeTrue();
        state.IsPending(BattleworldActionType.QuickMatch).Should().BeFalse();
        state.NoticeText.Should().Be(BattleworldLobbyState.TIMEOUT_NOTICE);
        state.NoticeSuccess.Should().BeFalse();

        await Task.CompletedTask;
    }

    [Test]
    public async Task Every_room_action_carries_the_contract_fields()
    {
        var state = StateWith(Snapshot(room: Room(readyLeft: 20)));

        state.TryInviteToRoom("Mara", 1000, out var invite).Should().BeTrue();
        invite.Type.Should().Be(BattleworldActionType.InviteToRoom);
        invite.Id.Should().Be(RoomId);
        invite.Name.Should().Be("Mara");
        invite.Text.Should().BeNull();
        invite.Number.Should().BeNull();
        state.DraftRoomInvite.Should().BeEmpty();

        state.TryChooseTeam(-1, 1000, out var team).Should().BeTrue();
        team.Type.Should().Be(BattleworldActionType.ChooseTeam);
        team.Id.Should().Be(RoomId);
        team.Number.Should().Be(-1);

        state.TryChangeSetting("rounds", "5", 1000, out var setting).Should().BeTrue();
        setting.Type.Should().Be(BattleworldActionType.ChangeSetting);
        setting.Id.Should().Be(RoomId);
        setting.Name.Should().Be("rounds");
        setting.Text.Should().Be("5");

        state.TryReady(1000, out var ready).Should().BeTrue();
        ready.Type.Should().Be(BattleworldActionType.Ready);
        ready.Id.Should().Be(RoomId);

        state.TryRemoveFromRoom("Mara", 1000, out var remove).Should().BeTrue();
        remove.Type.Should().Be(BattleworldActionType.RemoveFromRoom);
        remove.Name.Should().Be("Mara");

        state.TryCancelRoom(1000, out var cancel).Should().BeTrue();
        cancel.Type.Should().Be(BattleworldActionType.Cancel);
        cancel.Id.Should().Be(RoomId);

        state.TryLeaveRoom(1000, out var leave).Should().BeTrue();
        leave.Type.Should().Be(BattleworldActionType.LeaveRoom);
        leave.Id.Should().Be(RoomId);

        await Task.CompletedTask;
    }

    [Test]
    public async Task Create_and_join_send_password_only_when_needed()
    {
        var state = StateWith(Snapshot());

        state.TryCreateRoom("br", BattleworldRoomAccess.Public, "ignored", 1000, out var created).Should().BeTrue();
        created.Type.Should().Be(BattleworldActionType.CreateRoom);
        created.Name.Should().Be("br");
        created.Number.Should().Be((int)BattleworldRoomAccess.Public);
        created.Text.Should().BeNull();

        state.TryCreateRoom("br", BattleworldRoomAccess.Password, "secret", 1000, out var locked).Should().BeTrue();
        locked.Text.Should().Be("secret");

        state.TryCreateRoom("br", BattleworldRoomAccess.Password, "", 1000, out _).Should().BeFalse();

        var room = state.SelectedRoom!;
        state.TryJoinRoom(room, "pw", 1000, out var joined).Should().BeTrue();
        joined.Type.Should().Be(BattleworldActionType.JoinRoom);
        joined.Id.Should().Be(RoomId);
        joined.Text.Should().Be("pw");

        state.DraftJoinCode = "ABC123";
        state.TryJoinByCode("ABC123", null, 1000, out var byCode).Should().BeTrue();
        byCode.Type.Should().Be(BattleworldActionType.JoinByCode);
        byCode.Name.Should().Be("ABC123");
        byCode.Text.Should().BeNull();
        state.DraftJoinCode.Should().BeEmpty("the code draft clears after sending");

        await Task.CompletedTask;
    }

    [Test]
    public async Task Party_and_invitation_actions_carry_the_contract_fields()
    {
        var party = new BattleworldParty { LeaderName = "You", Members = List(new BattleworldPartyMember { Name = "You", IsHere = true }, new BattleworldPartyMember { Name = "Mara", IsHere = true }) };
        var state = StateWith(Snapshot(party: party));
        state.SelectPartyMember("Mara");

        state.TryPartyInvite("Tom", 1000, out var invite).Should().BeTrue();
        invite.Type.Should().Be(BattleworldActionType.PartyInvite);
        invite.Name.Should().Be("Tom");

        state.TryPartyKick("Mara", 1000, out var kick).Should().BeTrue();
        kick.Type.Should().Be(BattleworldActionType.PartyKick);
        kick.Name.Should().Be("Mara");

        state.TryPartyMakeLeader("Mara", 1000, out var leader).Should().BeTrue();
        leader.Type.Should().Be(BattleworldActionType.PartyMakeLeader);
        leader.Name.Should().Be("Mara");

        state.TryPartyLeave(1000, out var leave).Should().BeTrue();
        leave.Type.Should().Be(BattleworldActionType.PartyLeave);
        leave.Id.Should().BeNull();

        var invitation = state.Snapshot!.Invitations.Items[0];
        state.TryAccept(invitation, 1000, out var accept).Should().BeTrue();
        accept.Type.Should().Be(BattleworldActionType.Accept);
        accept.Id.Should().Be(invitation.Id);
        accept.Number.Should().Be((int)BattleworldInvitationType.Party);
        accept.Name.Should().Be("Mara", "party acceptances carry the inviting leader");

        state.TryDecline(invitation, 1000, out var decline).Should().BeTrue();
        decline.Type.Should().Be(BattleworldActionType.Decline);
        decline.Number.Should().Be((int)BattleworldInvitationType.Party);
        decline.Name.Should().BeNull();

        await Task.CompletedTask;
    }

    [Test]
    public async Task Activity_actions_follow_the_current_activity()
    {
        var queued = StateWith(Snapshot(activity: BattleworldActivityType.Queued));
        queued.PrimaryAction.Should().Be(BattleworldActivityAction.LeaveQueue);
        queued.TryLeaveQueue(1000, out var leaveQueue).Should().BeTrue();
        leaveQueue.Type.Should().Be(BattleworldActionType.LeaveQueue);

        var inMatch = StateWith(Snapshot(activity: BattleworldActivityType.Match));
        inMatch.TryLeaveMatch(1000, out var leaveMatch).Should().BeTrue();
        leaveMatch.Id.Should().Be(MatchId);

        var watching = StateWith(Snapshot(activity: BattleworldActivityType.Watching));
        watching.TryLeaveWatching(1000, out var leaveWatching).Should().BeTrue();
        leaveWatching.Id.Should().Be(MatchId);

        var idle = StateWith(Snapshot());
        idle.TryLeaveQueue(1000, out _).Should().BeFalse();
        idle.TryReturnToUnora(1000, out var back).Should().BeTrue();
        back.Type.Should().Be(BattleworldActionType.ReturnToUnora);

        await Task.CompletedTask;
    }

    [Test]
    public async Task Watch_and_rematch_carry_their_ids()
    {
        var state = StateWith(Snapshot());
        state.SelectWatch(WatchId);

        state.TryWatch(WatchId, 1000, out var watch).Should().BeTrue();
        watch.Type.Should().Be(BattleworldActionType.Watch);
        watch.Id.Should().Be(WatchId);

        state.TryRematch(1000, out var rematch).Should().BeTrue();
        rematch.Type.Should().Be(BattleworldActionType.Rematch);
        rematch.Id.Should().Be(MatchId);

        await Task.CompletedTask;
    }

    [Test]
    public async Task Records_page_packs_page_and_type_and_keeps_filters()
    {
        BattleworldLobbyState.PackRecordsPage(3, BattleworldRecordsType.Leaderboard).Should().Be((3 << 8) | 2);
        BattleworldLobbyState.PackRecordsPage(70000, BattleworldRecordsType.Seasons).Should().Be((65535 << 8) | 3);
        BattleworldLobbyState.UnpackRecordsPage((3 << 8) | 2).Should().Be((3, BattleworldRecordsType.Leaderboard));

        var state = StateWith(Snapshot());
        state.TryRecordsPage(BattleworldRecordsType.Leaderboard, 2, "br", "season-1", 1000, out var request).Should().BeTrue();
        request.Type.Should().Be(BattleworldActionType.RecordsPage);
        request.Number.Should().Be((2 << 8) | 2);
        request.Name.Should().Be("br");
        request.Text.Should().Be("season-1");
        state.RecordsFilterFor(BattleworldRecordsType.Leaderboard).Should().Be(("br", "season-1"));

        state.ApplyRecords(new BattleworldRecords
        {
            Type = BattleworldRecordsType.Leaderboard,
            Page = 2,
            PageCount = 4,
            Title = "Leaders",
            Headers = List("Rank"),
            Rows = List(new BattleworldRecordRow { Cells = List("1") }),
            Filters = List(new BattleworldRecordsFilter { GameKey = "br", SeasonKey = "season-1", Label = "BR S1" })
        });

        state.CurrentRecords.Should().BeNull("records are held per tab");
        state.TrySelectRecordsTab(BattleworldRecordsType.Leaderboard, 1000, out _).Should().BeFalse("page already held for this filter");
        state.CurrentRecords!.Title.Should().Be("Leaders");
        state.IsFilterSelected(new BattleworldRecordsFilter { GameKey = "br", SeasonKey = "season-1" }).Should().BeTrue();

        await Task.CompletedTask;
    }

    [Test]
    public void Statistics_and_leaderboard_start_with_a_game_and_the_other_lists_with_all()
    {
        foreach (var (type, key) in new (BattleworldRecordsType, string?)[]
                 {
                     (BattleworldRecordsType.MyStatistics, "ft"), (BattleworldRecordsType.Leaderboard, "ft"),
                     (BattleworldRecordsType.MatchHistory, null), (BattleworldRecordsType.Seasons, null)
                 })
        {
            var state = StateWith(Snapshot());
            state.SelectGame("ft");
            state.TrySelectRecordsTab(type, 1000, out var args).Should().BeTrue();
            args.Name.Should().Be(key, type.ToString());
        }
    }

    [Test]
    public void A_list_chosen_while_another_loads_is_asked_for_once_after_the_answer()
    {
        var state = StateWith(Snapshot());
        state.SelectTab(BattleworldTab.Records);
        state.TrySelectRecordsTab(BattleworldRecordsType.MyStatistics, 1000, out var first).Should().BeTrue();
        state.TrySelectRecordsTab(BattleworldRecordsType.Seasons, 1100, out _).Should().BeFalse("the first list is still loading");
        state.TryContinueRecords(1200, out _).Should().BeFalse("still loading");

        state.ApplyNotice(new BattleworldNotice { Success = true, ActionSequence = first.Sequence, Text = "" });
        state.TryContinueRecords(1300, out var second).Should().BeTrue();
        BattleworldLobbyState.UnpackRecordsPage(second.Number!.Value).Type.Should().Be(BattleworldRecordsType.Seasons);

        state.ApplyNotice(new BattleworldNotice { Success = false, ActionSequence = second.Sequence, Text = "No." });
        state.TryContinueRecords(1400, out _).Should().BeFalse("a refusal is not asked again");
    }

    [Test]
    public void A_refused_list_says_so_and_allows_another_try_without_asking_in_a_loop()
    {
        var state = StateWith(Snapshot());
        state.SelectTab(BattleworldTab.Records);
        state.TrySelectRecordsTab(BattleworldRecordsType.MyStatistics, 1000, out var first).Should().BeTrue();
        state.CurrentRecordsLoadState.Should().Be(BattleworldRecordsLoadState.Loading);
        state.CurrentRecordsStatusText.Should().Be("Asking Battleworld...");
        state.IsRecordsTabButtonEnabled(BattleworldRecordsType.MyStatistics).Should().BeFalse("its own list is loading");
        state.IsRecordsTabButtonEnabled(BattleworldRecordsType.Leaderboard).Should().BeTrue("the other tabs stay usable while one list loads");

        state.ApplyNotice(new BattleworldNotice { Success = false, ActionSequence = first.Sequence, Text = "No records are ready yet." });

        state.CurrentRecordsLoadState.Should().Be(BattleworldRecordsLoadState.Failed);
        state.CurrentRecordsStatusText.Should().Be("No records are ready yet.");
        state.TryContinueRecords(1300, out _).Should().BeFalse("a refusal is not asked again on its own");
        state.IsRecordsTabButtonEnabled(BattleworldRecordsType.MyStatistics).Should().BeTrue("choosing the tab again tries again");

        state.TrySelectRecordsTab(BattleworldRecordsType.MyStatistics, 1400, out _).Should().BeTrue("the player can try again");
        state.CurrentRecordsLoadState.Should().Be(BattleworldRecordsLoadState.Loading);
        state.CurrentRecordsStatusText.Should().Be("Asking Battleworld...");
    }

    [Test]
    public void An_expired_list_says_so_and_allows_another_try()
    {
        var state = StateWith(Snapshot());
        state.SelectTab(BattleworldTab.Records);
        state.TrySelectRecordsTab(BattleworldRecordsType.Seasons, 1000, out _).Should().BeTrue();

        state.Tick(1000 + BattleworldLobbyState.PENDING_TIMEOUT_MS + 1).Should().BeTrue();

        state.CurrentRecordsLoadState.Should().Be(BattleworldRecordsLoadState.Failed);
        state.CurrentRecordsStatusText.Should().Be(BattleworldLobbyState.TIMEOUT_NOTICE);
        state.CurrentRecordsStatusText.Should().NotBe("Asking Battleworld...");
        state.TryContinueRecords(7000, out _).Should().BeFalse("an expired request is not retried on its own");
        state.TrySelectRecordsTab(BattleworldRecordsType.Seasons, 7100, out _).Should().BeTrue("the player can try again");
    }

    [Test]
    public void A_list_chosen_while_another_loads_is_asked_for_after_a_refusal_too()
    {
        var state = StateWith(Snapshot());
        state.SelectTab(BattleworldTab.Records);
        state.TrySelectRecordsTab(BattleworldRecordsType.MyStatistics, 1000, out var first).Should().BeTrue();
        state.TrySelectRecordsTab(BattleworldRecordsType.Leaderboard, 1100, out _).Should().BeFalse("still loading the first list");

        state.ApplyNotice(new BattleworldNotice { Success = false, ActionSequence = first.Sequence, Text = "No." });

        state.TryContinueRecords(1200, out var second).Should().BeTrue("the chosen list is still asked for once");
        BattleworldLobbyState.UnpackRecordsPage(second.Number!.Value).Type.Should().Be(BattleworldRecordsType.Leaderboard);
        state.TryContinueRecords(1300, out _).Should().BeFalse("and not again while that one loads");
    }

    [Test]
    public void The_continuation_decision_needs_a_visible_window()
    {
        var state = StateWith(Snapshot());
        state.SelectTab(BattleworldTab.Records);
        state.TrySelectRecordsTab(BattleworldRecordsType.MyStatistics, 1000, out var first).Should().BeTrue();
        state.TrySelectRecordsTab(BattleworldRecordsType.Seasons, 1100, out _).Should().BeFalse();
        state.ApplyNotice(new BattleworldNotice { Success = true, ActionSequence = first.Sequence, Text = "" });

        state.TryContinueRecords(false, 1200, out _).Should().BeFalse("a hidden window asks for nothing");
        state.TryContinueRecords(true, 1200, out var second).Should().BeTrue();
        BattleworldLobbyState.UnpackRecordsPage(second.Number!.Value).Type.Should().Be(BattleworldRecordsType.Seasons);
    }

    [Test]
    public void An_empty_ready_list_says_nothing_is_recorded_yet()
    {
        var state = StateWith(Snapshot());
        state.SelectTab(BattleworldTab.Records);
        state.TrySelectRecordsTab(BattleworldRecordsType.MyStatistics, 1000, out _).Should().BeTrue();
        state.ApplyRecords(new BattleworldRecords
        {
            Type = BattleworldRecordsType.MyStatistics,
            Page = 0,
            PageCount = 1,
            Title = "My statistics",
            Headers = List("Statistic", "Value"),
            Rows = List<BattleworldRecordRow>(),
            Filters = List<BattleworldRecordsFilter>()
        });

        state.CurrentRecordsLoadState.Should().Be(BattleworldRecordsLoadState.Ready);
        state.CurrentRecordsStatusText.Should().Be("Nothing recorded here yet.");
    }

    [Test]
    public void Reset_forgets_the_records_tab_and_the_asked_list()
    {
        var state = StateWith(Snapshot());
        state.SelectTab(BattleworldTab.Records);
        state.TrySelectRecordsTab(BattleworldRecordsType.Seasons, 1000, out var asked).Should().BeTrue();
        state.RecordsTab.Should().Be(BattleworldRecordsType.Seasons);

        state.Reset();

        state.RecordsTab.Should().Be(BattleworldRecordsType.MyStatistics);
        state.CurrentRecordsLoadState.Should().Be(BattleworldRecordsLoadState.NotAsked);
        var askedField = typeof(BattleworldLobbyState).GetField("RecordsAsked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        askedField!.GetValue(state).Should().BeNull("the asked-for list is forgotten with the session");
        _ = asked;
    }

    [Test]
    public async Task Clocks_count_locally_between_snapshots()
    {
        var state = StateWith(Snapshot(activity: BattleworldActivityType.Queued, room: Room(readyLeft: 20)), nowMs: 1000);

        state.ActivitySecondsNow(1000).Should().Be(65);
        state.ActivitySecondsNow(61000).Should().Be(125);
        state.ReadySecondsLeftNow(6000).Should().Be(15);
        state.ReadySecondsLeftNow(999000).Should().Be(0);
        state.ActivityText(61000).Should().Contain("2:05");
        state.WatchSecondsNow(state.Snapshot!.WatchableMatches.Items[0], 61000).Should().Be(185);
        state.InvitationSecondsLeftNow(state.Snapshot.Invitations.Items[0], 61000).Should().Be(0);
        BattleworldLobbyState.FormatClock(3725).Should().Be("1:02:05");
        BattleworldLobbyState.FormatClock(65).Should().Be("1:05");

        await Task.CompletedTask;
    }

    [Test]
    public async Task Host_only_controls_follow_the_host_flag()
    {
        var guest = StateWith(Snapshot(room: Room(isHost: false, readyLeft: 20)));
        guest.CanChangeSettings.Should().BeFalse();
        guest.CanStartReadyCheck.Should().BeFalse();
        guest.CanCancelRoom.Should().BeFalse();
        guest.CanRemoveSelectedMember.Should().BeFalse();
        guest.CanReady.Should().BeTrue("guests ready up too");
        guest.TryChangeSetting("rounds", "5", 1000, out _).Should().BeFalse();

        var host = StateWith(Snapshot(room: Room(isHost: true)));
        host.CanChangeSettings.Should().BeTrue();
        host.CanStartReadyCheck.Should().BeTrue();
        host.CanReady.Should().BeFalse("no ready check running");
        host.SelectRoomMember("Mara");
        host.CanRemoveSelectedMember.Should().BeTrue();
        host.SelectRoomMember("You");
        host.CanRemoveSelectedMember.Should().BeFalse("cannot remove yourself");

        var alreadyReady = StateWith(Snapshot(room: Room(readyLeft: 5, meReady: true)));
        alreadyReady.CanReady.Should().BeFalse();

        await Task.CompletedTask;
    }

    [Test]
    public async Task Empty_snapshot_disables_everything_and_keeps_the_reason()
    {
        var state = new BattleworldLobbyState();
        state.ApplySnapshot(new BattleworldSnapshot { Sequence = 1, Activity = new BattleworldActivity { Type = BattleworldActivityType.Match, GameKey = "br", SecondsElapsed = 9 }, CanReturnToUnora = false, ReturnReason = "You are still in a match." }, "You", 0);

        state.CanQuickMatch.Should().BeFalse();
        state.CanCreateRoom.Should().BeFalse();
        state.CanJoinSelectedRoom.Should().BeFalse();
        state.CanWatchSelected.Should().BeFalse();
        state.CanRematch.Should().BeFalse();
        state.CanReturnToUnora.Should().BeFalse();
        state.ReturnReason.Should().Be("You are still in a match.");
        state.PrimaryAction.Should().Be(BattleworldActivityAction.LeaveMatch);
        state.TryPrimaryAction(0, out _).Should().BeFalse("a match activity without an id cannot be left");

        await Task.CompletedTask;
    }

    [Test]
    public async Task Maximal_snapshot_applies_and_reports_omitted_counts()
    {
        var snapshot = Snapshot(room: Room());
        snapshot.Games = new BattleworldList<BattleworldGame> { Items = Enumerable.Range(0, 16).Select(i => Game($"g{i}")).ToList(), Omitted = 40 };
        snapshot.OpenRooms = new BattleworldList<BattleworldOpenRoom> { Omitted = 3 };
        snapshot.MyRoom!.Members.Omitted = 7;

        var state = StateWith(snapshot);

        BattleworldLobbyState.OmittedNote(snapshot.Games).Should().Be(" (+40 more)");
        BattleworldLobbyState.OmittedNote(snapshot.OpenRooms).Should().Be(" (+3 more)");
        state.SelectedGameKey.Should().Be("g0");

        await Task.CompletedTask;
    }

    [Test]
    public async Task Reset_forgets_everything()
    {
        var state = StateWith(Snapshot(room: Room()));
        state.TryQuickMatch("br", 1000, out _);
        state.DraftPartyInvite = "Mara";

        state.Reset();

        state.Snapshot.Should().BeNull();
        state.HasSnapshotSequence.Should().BeFalse();
        state.PendingSequences.Should().BeEmpty();
        state.DraftPartyInvite.Should().BeEmpty();
        state.HasNotice.Should().BeFalse();
        state.BuildOpen().Sequence.Should().Be(1);
        state.ApplySnapshot(Snapshot(sequence: 1), "You", 0).Should().BeTrue("serial resets on a new connection");

        await Task.CompletedTask;
    }

    [Test]
    public async Task Setting_helpers_step_choices_and_flip_booleans()
    {
        var choice = new BattleworldSetting { Key = "mode", Kind = BattleworldSettingKind.Choice, CurrentValue = "Teams", AllowedValues = List("Free", "Teams", "Last") };
        BattleworldLobbyState.NextAllowedValue(choice, 1).Should().Be("Last");
        BattleworldLobbyState.NextAllowedValue(choice, -1).Should().Be("Free");
        BattleworldLobbyState.FlipBoolean("true").Should().Be("false");
        BattleworldLobbyState.FlipBoolean("false").Should().Be("true");

        await Task.CompletedTask;
    }

    private static BattleworldRecords RecordsWithFilters(int filterCount, BattleworldRecordsType type = BattleworldRecordsType.MyStatistics)
        => new()
        {
            Type = type,
            Page = 0,
            PageCount = 1,
            Title = "Records",
            Headers = List("Value"),
            Rows = List(new BattleworldRecordRow { Cells = List("1") }),
            Filters = new BattleworldList<BattleworldRecordsFilter>
            {
                Items = Enumerable.Range(0, filterCount)
                                  .Select(i => new BattleworldRecordsFilter { GameKey = $"g{i}", Label = $"Filter {i}" })
                                  .ToList()
            }
        };

    [Test]
    public async Task Choosing_a_records_filter_resets_the_filter_scroll()
    {
        var state = StateWith(Snapshot());
        state.ApplyRecords(RecordsWithFilters(12));
        state.Page("filter", 1, 12, 4);
        state.Page("filter", 1, 12, 4);
        state.RecordsFilterFirst.Should().Be(8);

        state.TrySelectRecordsFilter(new BattleworldRecordsFilter { GameKey = "g9", Label = "Filter 9" }, 1000, out _).Should().BeTrue();
        state.RecordsFilterFirst.Should().Be(0, "the new page's filters start at the first page");

        await Task.CompletedTask;
    }

    [Test]
    public async Task Records_arrival_clamps_the_filter_scroll()
    {
        var state = StateWith(Snapshot());
        state.ApplyRecords(RecordsWithFilters(12));
        state.Page("filter", 1, 12, 4);
        state.Page("filter", 1, 12, 4);
        state.RecordsFilterFirst.Should().Be(8);

        state.ApplyRecords(RecordsWithFilters(5));
        state.RecordsFilterFirst.Should().Be(1, "five filters show four at a time, so the last page starts at the second filter");

        await Task.CompletedTask;
    }

    [Test]
    public async Task Snapshot_arrival_clamps_the_records_filter_scroll()
    {
        var state = StateWith(Snapshot());
        state.ApplyRecords(RecordsWithFilters(6));
        state.Page("filter", 1, 20, 4);
        state.RecordsFilterFirst.Should().Be(4);

        state.ApplySnapshot(Snapshot(sequence: 2), "You", 2000).Should().BeTrue();
        state.RecordsFilterFirst.Should().Be(2, "six filters show four at a time");

        await Task.CompletedTask;
    }

    [Test]
    public async Task Setting_scroll_clamps_to_the_shown_page()
    {
        var state = StateWith(Snapshot(room: Room()));
        state.Page("setting", 1, 10, 2);
        state.SettingFirst.Should().Be(2);

        state.ClampSettingFirst(3, 2);
        state.SettingFirst.Should().Be(1, "three settings showing two at a time start no later than the second");

        state.ClampSettingFirst(0, 2);
        state.SettingFirst.Should().Be(0);

        await Task.CompletedTask;
    }

    [Test]
    public async Task Boolean_settings_read_on_and_off()
    {
        BattleworldLobbyState.BooleanCaption("true").Should().Be("On");
        BattleworldLobbyState.BooleanCaption("false").Should().Be("Off");
        BattleworldLobbyState.BooleanCaption("anything else").Should().Be("Off");

        await Task.CompletedTask;
    }

    [Test]
    public async Task Tick_with_nothing_pending_changes_nothing()
    {
        var state = StateWith(Snapshot());

        state.Tick(999999).Should().BeFalse();
        state.HasNotice.Should().BeFalse();

        await Task.CompletedTask;
    }

    [Test]
    public async Task Joining_a_room_shows_the_room_page()
    {
        var state = StateWith(Snapshot(sequence: 1));

        state.ApplySnapshot(Snapshot(sequence: 2, room: Room()), "You", 2000).Should().BeTrue();
        state.SelectedTab.Should().Be(BattleworldTab.Rooms, "creating or joining a room lands on the room page");

        await Task.CompletedTask;
    }

    [Test]
    public async Task Updating_a_room_already_joined_keeps_the_chosen_tab()
    {
        var state = StateWith(Snapshot(sequence: 1, room: Room()));
        state.SelectTab(BattleworldTab.Watch);

        state.ApplySnapshot(Snapshot(sequence: 2, room: Room()), "You", 2000).Should().BeTrue();
        state.SelectedTab.Should().Be(BattleworldTab.Watch, "a snapshot that only updates the current room never moves the viewer");

        await Task.CompletedTask;
    }

    [Test]
    public async Task A_new_result_shows_the_results_tab_once()
    {
        var first = Snapshot(sequence: 1);
        first.LastResult = null;
        var state = StateWith(first);
        state.SelectTab(BattleworldTab.Play);

        state.ApplySnapshot(Snapshot(sequence: 2), "You", 2000).Should().BeTrue();
        state.SelectedTab.Should().Be(BattleworldTab.Results);

        state.SelectTab(BattleworldTab.Play);
        state.ApplySnapshot(Snapshot(sequence: 3), "You", 3000).Should().BeTrue();
        state.SelectedTab.Should().Be(BattleworldTab.Play, "the same result must not switch the tab again");

        await Task.CompletedTask;
    }

    [Test]
    public async Task A_result_arriving_during_a_match_shows_when_the_match_ends()
    {
        var first = Snapshot(sequence: 1);
        first.LastResult = null;
        var state = StateWith(first);
        state.SelectTab(BattleworldTab.Play);

        state.ApplySnapshot(Snapshot(sequence: 2, activity: BattleworldActivityType.Match), "You", 2000).Should().BeTrue();
        state.SelectedTab.Should().Be(BattleworldTab.Play, "no results tab in the middle of a match");

        state.ApplySnapshot(Snapshot(sequence: 3), "You", 3000).Should().BeTrue();
        state.SelectedTab.Should().Be(BattleworldTab.Results);

        await Task.CompletedTask;
    }

    [Test]
    public async Task A_notice_ends_when_the_activity_changes()
    {
        var state = StateWith(Snapshot(sequence: 1, activity: BattleworldActivityType.ReadyCheck, room: Room(readyLeft: 20)));
        state.ApplyNotice(new BattleworldNotice { Success = true, ActionSequence = 0, Text = "You are ready. The match starts when everyone agrees." }).Should().BeTrue();

        state.ApplySnapshot(Snapshot(sequence: 2, activity: BattleworldActivityType.ReadyCheck, room: Room(readyLeft: 10)), "You", 2000).Should().BeTrue();
        state.HasNotice.Should().BeTrue("the ready check is still running");

        state.ApplySnapshot(Snapshot(sequence: 3, activity: BattleworldActivityType.Match), "You", 3000).Should().BeTrue();
        state.HasNotice.Should().BeFalse("the ready-check line belongs to the room, not the match");
        state.NoticeText.Should().BeEmpty();

        state.ApplyNotice(new BattleworldNotice { Success = true, ActionSequence = 0, Text = "Welcome back." }).Should().BeTrue();
        state.ApplySnapshot(Snapshot(sequence: 4, activity: BattleworldActivityType.Match), "You", 4000).Should().BeTrue();
        state.NoticeText.Should().Be("Welcome back.", "a notice arriving after the change stays");

        await Task.CompletedTask;
    }

    [Test]
    public async Task A_notice_arriving_with_an_activity_change_survives_it()
    {
        var state = StateWith(Snapshot(sequence: 1));
        state.ApplyNotice(new BattleworldNotice { Success = true, ActionSequence = 0, Text = "Room created." }).Should().BeTrue();

        state.ApplySnapshot(Snapshot(sequence: 2, activity: BattleworldActivityType.Room, room: Room()), "You", 2000).Should().BeTrue();
        state.HasNotice.Should().BeTrue();
        state.NoticeText.Should().Be("Room created.");

        await Task.CompletedTask;
    }

    [Test]
    [Arguments(BattleworldActivityType.ReadyCheck, BattleworldActivityType.Match, false)]
    [Arguments(BattleworldActivityType.None, BattleworldActivityType.Watching, false)]
    [Arguments(BattleworldActivityType.Match, BattleworldActivityType.None, false)]
    [Arguments(BattleworldActivityType.Watching, BattleworldActivityType.None, true)]
    public async Task A_notice_about_getting_into_or_out_of_a_match_ends_with_it(BattleworldActivityType before, BattleworldActivityType after, bool stays)
    {
        var state = StateWith(Snapshot(sequence: 1, activity: before));
        state.ApplyNotice(new BattleworldNotice { Success = true, ActionSequence = 0, Text = "Being processed." }).Should().BeTrue();
        state.ApplySnapshot(Snapshot(sequence: 2, activity: after), "You", 2000).Should().BeTrue();
        state.HasNotice.Should().Be(stays, "only \"You stopped watching\" is still news afterwards");

        await Task.CompletedTask;
    }
}

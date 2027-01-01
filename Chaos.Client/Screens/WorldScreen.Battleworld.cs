#region
using Chaos.Client.Collections;
using Chaos.Client.Controls.World;
using Chaos.Client.Controls.World.Popups.Battleworld;
using Chaos.Client.Networking;
using Chaos.Client.Networking.Definitions;
using Chaos.Client.ViewModel.Battleworld;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Client;
using Chaos.Networking.Entities.Server;
#endregion

namespace Chaos.Client.Screens;

/// <summary>
///     The native Battleworld lobby window: built on first use, opened and fed by BattleworldDisplay packets
///     (Snapshot, Open, Close, Notice, Records). The state is plain and graphics-free; the window binds it.
///     These handlers also drive the match scoreboard overlay (WorldScreen.BattleworldScoreboard.cs).
/// </summary>
public sealed partial class WorldScreen
{
    //built on first use, then shown again; the state outlives the window so snapshots landing while it is closed still count
    private readonly BattleworldLobbyState BattleworldState = new();
    private readonly BattleworldMatchHiding BattleworldMatchHiding = new();
    private BattleworldLobbyControl? BattleworldWindow;

    private void WireBattleworld()
    {
        Game.Connection.OnBattleworldDisplay += HandleBattleworldDisplay;
        Game.Connection.StateChanged += HandleBattleworldStateChanged;
        Game.Connection.OnRedirectReceived += HandleBattleworldRedirect;
        WorldState.Inventory.SlotChanged += OnChestFindItemSlotChanged;
        WorldState.Inventory.Cleared += OnChestFindInventoryCleared;
        WorldState.SkillBook.SlotChanged += OnChestFindSkillSlotChanged;
        WorldState.SkillBook.Cleared += OnChestFindSkillBookCleared;
        WorldState.SpellBook.SlotChanged += OnChestFindSpellSlotChanged;
        WorldState.SpellBook.Cleared += OnChestFindSpellBookCleared;
    }

    private void UnwireBattleworld()
    {
        Game.Connection.OnBattleworldDisplay -= HandleBattleworldDisplay;
        Game.Connection.StateChanged -= HandleBattleworldStateChanged;
        Game.Connection.OnRedirectReceived -= HandleBattleworldRedirect;
        WorldState.Inventory.SlotChanged -= OnChestFindItemSlotChanged;
        WorldState.Inventory.Cleared -= OnChestFindInventoryCleared;
        WorldState.SkillBook.SlotChanged -= OnChestFindSkillSlotChanged;
        WorldState.SkillBook.Cleared -= OnChestFindSkillBookCleared;
        WorldState.SpellBook.SlotChanged -= OnChestFindSpellSlotChanged;
        WorldState.SpellBook.Cleared -= OnChestFindSpellBookCleared;

        if (BattleworldWindow is not null)
            BattleworldWindow.ActionRequested -= SendBattleworldAction;
    }

    private void HandleBattleworldStateChanged(ConnectionState oldState, ConnectionState newState)
    {
        if (BattleworldScoreboardLifecycle.ShouldForgetOnStateChange(newState))
            ResetBattleworld();
    }

    //a trip between Unora and Battleworld goes from world to world: it is never Disconnected or Login on the way
    private void HandleBattleworldRedirect(RedirectInfo _)
    {
        if (BattleworldScoreboardLifecycle.ShouldForgetOnRedirect())
            ResetBattleworld();
    }

    /// <summary>
    ///     Closes the window and forgets everything. A disconnect, a login or a redirect to another server ends
    ///     the session (its snapshot serials start again): an ordinary map change, even inside Battleworld, keeps the lobby state.
    /// </summary>
    private void ResetBattleworld()
    {
        BattleworldState.Reset();
        BattleworldMatchHiding.Reset();
        BattleworldWindow?.ResetAndHide();
        ClearBattleworldScoreboard();
        ClearChestFinds();
        ClearBattleworldMiniMap();
        BattleworldQueues?.Clear();
        BattleworldWinner?.Clear();
    }

    private long BattleworldNowMs() => BattleworldWindow?.CurrentMs ?? 0;

    private BattleworldLobbyControl EnsureBattleworldWindow()
    {
        if (BattleworldWindow is not null)
            return BattleworldWindow;

        var window = new BattleworldLobbyControl(BattleworldState)
        {
            ZIndex = 2
        };
        window.ActionRequested += SendBattleworldAction;
        window.PlayerClosed += () => BattleworldMatchHiding.NoteExternalHide();
        Root!.AddChild(window);
        BattleworldWindow = window;

        return window;
    }

    //the window covers the chat line: it makes way, so the player sees what they type
    private void WhisperTo(string name)
    {
        BattleworldWindow?.RequestClose();
        WorldHud.ChatInput.FocusWhisper(name);
    }

    private void SendBattleworldAction(BattleworldActionArgs args) => Game.Connection.SendBattleworldAction(args);

    private void HandleBattleworldDisplay(BattleworldDisplayArgs args)
    {
        switch (args.Type)
        {
            case BattleworldDisplayType.Invalid:
                //malformed or oversized input: no partial data, nothing to show, never logged
                return;
            case BattleworldDisplayType.Snapshot:
                if (args.Snapshot is { } snapshot)
                {
                    var window = EnsureBattleworldWindow();

                    if (BattleworldState.ApplySnapshot(snapshot, Game.Connection.AislingName, BattleworldNowMs()))
                    {
                        switch (BattleworldMatchHiding.OnActivity(snapshot.Activity.Type, window.Visible))
                        {
                            case BattleworldMatchHiding.Step.Hide:
                                window.Hide();
                                break;
                            case BattleworldMatchHiding.Step.Show:
                                window.ShowLobby();
                                break;
                            default:
                                window.Refresh();
                                break;
                        }
                    }
                }

                return;
            case BattleworldDisplayType.Open:
            {
                var window = EnsureBattleworldWindow();
                BattleworldMatchHiding.NoteExternalShow();
                window.ShowLobby();

                return;
            }
            case BattleworldDisplayType.Close:
                BattleworldMatchHiding.NoteExternalHide();
                BattleworldWindow?.Hide();
                return;
            case BattleworldDisplayType.Notice:
                if (args.Notice is { } notice)
                {
                    NoteBattleworldQueueAnswer(notice);
                    BattleworldState.ApplyNotice(notice);
                    BattleworldWindow?.Refresh();
                    BattleworldWindow?.ContinueRecords();
                }

                return;
            case BattleworldDisplayType.Records:
                if (args.Records is { } records)
                {
                    BattleworldState.ApplyRecords(records);
                    BattleworldWindow?.Refresh();
                    BattleworldWindow?.ContinueRecords();
                }

                return;
            case BattleworldDisplayType.Scoreboard:
                HandleBattleworldScoreboard(args);
                return;
            case BattleworldDisplayType.Found:
                HandleBattleworldFound(args);
                return;
            case BattleworldDisplayType.MiniMap:
                HandleBattleworldMiniMap(args);
                return;
            case BattleworldDisplayType.Queues:
                HandleBattleworldQueues(args);
                return;
            case BattleworldDisplayType.Winner:
                HandleBattleworldWinner(args);
                return;
        }
    }

#if DEBUG
    /// <summary>
    ///     Test-hook entry (<c>battleworld &lt;page&gt;</c>): fills the window with sample data and shows it, no server
    ///     involved. Pages: play, rooms, room, party, watch, results, records, records-history, records-leaderboard,
    ///     records-seasons, queued, readycheck, empty. Returns an error line, or null on success.
    /// </summary>
    public string? ShowBattleworldSample(string page)
    {
        var normalized = page.Trim().ToLowerInvariant();
        var window = EnsureBattleworldWindow();
        BattleworldState.Reset();

        var viewer = string.IsNullOrEmpty(Game.Connection.AislingName) ? "SampleHero" : Game.Connection.AislingName;
        var snapshot = BuildBattleworldSampleSnapshot(normalized, viewer);
        BattleworldState.ApplySnapshot(snapshot, viewer, window.CurrentMs);

        if (normalized.StartsWith("records", StringComparison.Ordinal))
        {
            var type = normalized switch
            {
                "records-history" => BattleworldRecordsType.MatchHistory,
                "records-leaderboard" => BattleworldRecordsType.Leaderboard,
                "records-seasons" => BattleworldRecordsType.Seasons,
                _ => BattleworldRecordsType.MyStatistics
            };
            BattleworldState.ApplyRecords(BuildBattleworldSampleRecords(type));
            BattleworldState.SelectTab(BattleworldTab.Records);
            //selecting the tab would ask the (absent) server; the sample page is already held, so just mark it current
            _ = BattleworldState.TrySelectRecordsTab(type, window.CurrentMs, out _);
        } else
        {
            var tab = normalized switch
            {
                "rooms" => BattleworldTab.Rooms,
                "room" or "readycheck" => BattleworldTab.Rooms,
                "party" => BattleworldTab.Party,
                "watch" => BattleworldTab.Watch,
                "results" => BattleworldTab.Results,
                _ => BattleworldTab.Play
            };
            BattleworldState.SelectTab(tab);
        }

        window.ShowLobby();
        return null;
    }

    private static BattleworldList<T> SampleList<T>(params T[] items) => new() { Items = items };

    private BattleworldSnapshot BuildBattleworldSampleSnapshot(string page, string viewer)
    {
        var you = viewer;
        var games = SampleList(
            new BattleworldGame { Key = "battle-royale", Name = "Battle Royale", Description = "Last aisling standing wins. Loot chests, mind the shrinking zone, and be the final name left.", MinimumPlayers = 2, MaximumPlayers = 20, QueuedPlayers = 14, PlayingPlayers = 37 },
            new BattleworldGame { Key = "freeze-tag", Name = "Freeze Tag", Description = "Tag runners to freeze them. Frozen friends thaw you out - plan your rescues.", MinimumPlayers = 4, MaximumPlayers = 12, QueuedPlayers = 6, PlayingPlayers = 9 },
            new BattleworldGame { Key = "card-duel", Name = "Card Duel", Description = "A quick best-of-three duel of wits at one table.", MinimumPlayers = 2, MaximumPlayers = 2, QueuedPlayers = 3, PlayingPlayers = 2 },
            new BattleworldGame { Key = "tower-climb", Name = "Tower Climb", Description = "Race the other climbers to the top floor. Falls send you back three floors.", MinimumPlayers = 2, MaximumPlayers = 8, QueuedPlayers = 0, PlayingPlayers = 5 });

        var roomId = Guid.Parse("11111111-2222-3333-4444-555555555555");

        BattleworldRoom? myRoom = null;

        if ((page is "room" or "readycheck" or "party" or "results" or "queued" or "watch") || (page == "play"))
        {
            var readyCheck = page == "readycheck";

            myRoom = new BattleworldRoom
            {
                Id = roomId,
                Code = "K7PX2Q",
                Access = BattleworldRoomAccess.Password,
                IsHost = true,
                Members = SampleList(
                    new BattleworldRoomMember { Name = you, Team = 0, Ready = readyCheck, IsHost = true },
                    new BattleworldRoomMember { Name = "PriestessMara", Team = 0, Ready = readyCheck, IsHost = false },
                    new BattleworldRoomMember { Name = "TomTheBard", Team = 1, Ready = false, IsHost = false },
                    new BattleworldRoomMember { Name = "QuietSister", Team = null, Ready = false, IsHost = false }),
                Settings = SampleList(
                    new BattleworldSetting { Key = "friendly-fire", Label = "Friendly fire", Kind = BattleworldSettingKind.Boolean, CurrentValue = "false", AllowedValues = SampleList<string>() },
                    new BattleworldSetting { Key = "rounds", Label = "Rounds", Kind = BattleworldSettingKind.Integer, CurrentValue = "3", Minimum = "1", Maximum = "9", AllowedValues = SampleList<string>() },
                    new BattleworldSetting { Key = "speed", Label = "Game speed", Kind = BattleworldSettingKind.Decimal, CurrentValue = "1.25", Minimum = "0.5", Maximum = "3", AllowedValues = SampleList<string>() },
                    new BattleworldSetting { Key = "mode", Label = "Mode", Kind = BattleworldSettingKind.Choice, CurrentValue = "Teams", AllowedValues = SampleList("Free for all", "Teams", "Last team standing") },
                    new BattleworldSetting { Key = "overtime", Label = "Overtime", Kind = BattleworldSettingKind.Duration, CurrentValue = "30", AllowedValues = SampleList<string>() },
                    new BattleworldSetting { Key = "motto", Label = "Room motto", Kind = BattleworldSettingKind.Text, CurrentValue = "Have fun", AllowedValues = SampleList<string>() }),
                ReadyCheckSecondsLeft = readyCheck ? 12u : null,
                TeamCount = 2
            };

            //pages that are not about the room itself start outside it
            if (page is "play" or "queued" or "watch" or "results" or "party")
                myRoom = page == "party" || page == "results" ? myRoom : null;
        }

        var activity = page switch
        {
            "queued" => new BattleworldActivity { Type = BattleworldActivityType.Queued, GameKey = "battle-royale", SecondsElapsed = 75 },
            "readycheck" => new BattleworldActivity { Type = BattleworldActivityType.ReadyCheck, Id = roomId, GameKey = "battle-royale", SecondsElapsed = 240 },
            "room" => new BattleworldActivity { Type = BattleworldActivityType.Room, Id = roomId, GameKey = "battle-royale", SecondsElapsed = 240 },
            _ => new BattleworldActivity { Type = BattleworldActivityType.None, GameKey = string.Empty, SecondsElapsed = 0 }
        };

        return new BattleworldSnapshot
        {
            Sequence = 1,
            Games = page == "empty" ? new BattleworldList<BattleworldGame>() : games,
            OpenRooms = page == "empty"
                ? new BattleworldList<BattleworldOpenRoom>()
                : SampleList(
                    new BattleworldOpenRoom { Id = Guid.Parse("aaaaaaaa-1111-2222-3333-444444444444"), GameKey = "battle-royale", HostName = "PriestessMara", Players = 3, MaximumPlayers = 20, Access = BattleworldRoomAccess.Public },
                    new BattleworldOpenRoom { Id = Guid.Parse("bbbbbbbb-1111-2222-3333-444444444444"), GameKey = "freeze-tag", HostName = "TomTheBard", Players = 5, MaximumPlayers = 12, Access = BattleworldRoomAccess.Password },
                    new BattleworldOpenRoom { Id = Guid.Parse("cccccccc-1111-2222-3333-444444444444"), GameKey = "card-duel", HostName = "QuietSister", Players = 1, MaximumPlayers = 2, Access = BattleworldRoomAccess.Private }),
            Activity = activity,
            MyRoom = myRoom,
            MyParty = (page == "party" || page == "room" || page == "play")
                ? new BattleworldParty
                {
                    LeaderName = you,
                    Members = SampleList(
                        new BattleworldPartyMember { Name = you, IsHere = true },
                        new BattleworldPartyMember { Name = "PriestessMara", IsHere = true },
                        new BattleworldPartyMember { Name = "TomTheBard", IsHere = false })
                }
                : null,
            Invitations = page == "empty"
                ? new BattleworldList<BattleworldInvitation>()
                : SampleList(
                    new BattleworldInvitation { Type = BattleworldInvitationType.Party, Id = Guid.Parse("dddddddd-1111-2222-3333-444444444444"), From = "PriestessMara", GameKey = string.Empty, SecondsLeft = 90 },
                    new BattleworldInvitation { Type = BattleworldInvitationType.Room, Id = roomId, From = "TomTheBard", GameKey = "battle-royale", SecondsLeft = 30 }),
            WatchableMatches = page == "empty"
                ? new BattleworldList<BattleworldWatchableMatch>()
                : SampleList(
                    new BattleworldWatchableMatch { Id = Guid.Parse("eeeeeeee-1111-2222-3333-444444444444"), GameKey = "battle-royale", Players = 11, SecondsRunning = 184 },
                    new BattleworldWatchableMatch { Id = Guid.Parse("ffffffff-1111-2222-3333-444444444444"), GameKey = "tower-climb", Players = 6, SecondsRunning = 61 }),
            LastResult = (page == "results" || page == "play")
                ? new BattleworldLastResult
                {
                    MatchId = Guid.Parse("12121212-3434-5656-7878-909090909090"),
                    GameName = "Battle Royale",
                    SecondsAgo = 372,
                    CanRematch = true,
                    Cancelled = false,
                    Rows = SampleList(
                        new BattleworldResultRow { Place = 1, Name = "QuietSister", Winner = true, Mine = false, Score = 1450 },
                        new BattleworldResultRow { Place = 2, Name = you, Winner = false, Mine = true, Score = 1180 },
                        new BattleworldResultRow { Place = 3, Name = "TomTheBard", Winner = false, Mine = false, Score = 640 },
                        new BattleworldResultRow { Place = 0, Name = "PriestessMara", Winner = false, Mine = false, Score = 210 })
                }
                : null,
            CanReturnToUnora = page != "empty",
            ReturnReason = page == "empty" ? "You are still in a match." : string.Empty
        };
    }

    private static BattleworldRecords BuildBattleworldSampleRecords(BattleworldRecordsType type)
    {
        (string Title, string[] Headers, string[][] Rows) data = type switch
        {
            BattleworldRecordsType.MatchHistory => ("Match history",
                ["Game", "Result", "Score", "Length"],
                [["Battle Royale", "2nd of 12", "1180", "6:12"], ["Freeze Tag", "Won", "340", "3:05"], ["Card Duel", "Lost", "85", "4:40"]]),
            BattleworldRecordsType.Leaderboard => ("Leaderboard - all time",
                ["Rank", "Player", "Wins", "Games"],
                [["1", "QuietSister", "212", "401"], ["2", "TomTheBard", "188", "372"], ["3", "PriestessMara", "171", "350"]]),
            BattleworldRecordsType.Seasons => ("Seasons",
                ["Season", "Games", "Wins"],
                [["Season 3 - current", "58", "31"], ["Season 2", "210", "104"], ["Season 1", "96", "40"]]),
            _ => ("My statistics - all time",
                ["Statistic", "Value"],
                [["Games played", "364"], ["Wins", "175"], ["Best place", "1st"], ["Favorite game", "Battle Royale"]])
        };

        return new BattleworldRecords
        {
            Type = type,
            Page = 0,
            PageCount = 3,
            Title = data.Title,
            Headers = SampleList(data.Headers),
            Rows = SampleList(data.Rows.Select(cells => new BattleworldRecordRow { Cells = SampleList(cells) }).ToArray()),
            Filters = SampleList(
                new BattleworldRecordsFilter { GameKey = string.Empty, SeasonKey = null, Label = "All games - all time" },
                new BattleworldRecordsFilter { GameKey = "battle-royale", SeasonKey = null, Label = "Battle Royale - all time" },
                new BattleworldRecordsFilter { GameKey = string.Empty, SeasonKey = "season-3", Label = "All games - Season 3" })
        };
    }
#endif
}


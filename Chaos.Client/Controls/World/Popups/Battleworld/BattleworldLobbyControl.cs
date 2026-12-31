#region
using System.Text;
using Chaos.Client.Controls.Components;
using Chaos.Client.Controls.Custom;
using Chaos.Client.Controls.World.Popups.GuildCloak;
using Chaos.Client.Definitions;
using Chaos.Client.Extensions;
using Chaos.Client.Rendering;
using Chaos.Client.Rendering.Definitions;
using Chaos.Client.Utilities;
using Chaos.Client.ViewModel.Battleworld;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Client;
using Chaos.Networking.Entities.Server;
using Microsoft.Xna.Framework;
#endregion

namespace Chaos.Client.Controls.World.Popups.Battleworld;

/// <summary>
///     The native Battleworld lobby window, built on the College/Commission hand-built frame: a status bar that
///     always says what the viewer is doing (with its one obvious button), the notice line, invitations wherever
///     the viewer is, and the Play / Rooms (My room) / Party / Watch / Results / Records tabs. All decisions live
///     in <see cref="BattleworldLobbyState" />; this control only binds it and raises the actions it builds.
///     Password boxes belong to the window and are cleared after sending and on close.
/// </summary>
public sealed class BattleworldLobbyControl : GuildCloakDialogBase
{
    private const int GAP = 6;
    private const int SMALL_BUTTON = 28;
    private const int BOX_HEIGHT = CustomButton.HEIGHT;

    private readonly BattleworldLobbyState State;

    //header
    private readonly UILabel ActivityLabel;
    private readonly CustomButton ActivityButton;
    private readonly CustomButton ReturnButton;
    private readonly UILabel NoticeLabel;

    //invitations (pooled rows under the notice)
    private readonly UILabel[] InvitationLabels = new UILabel[BattleworldLobbyLayout.MAX_INVITATION_ROWS];
    private readonly CustomButton[] InvitationAccept = new CustomButton[BattleworldLobbyLayout.MAX_INVITATION_ROWS];
    private readonly CustomButton[] InvitationDecline = new CustomButton[BattleworldLobbyLayout.MAX_INVITATION_ROWS];
    private readonly BattleworldInvitation?[] InvitationAt = new BattleworldInvitation?[BattleworldLobbyLayout.MAX_INVITATION_ROWS];
    private readonly UILabel InvitationMoreLabel;

    private readonly CustomButton[] TabButtons = new CustomButton[BattleworldLobbyLayout.TAB_COUNT];

    //per-tab groups, shifted down together by the invitation strip
    private readonly UIPanel PlayGroup;
    private readonly UIPanel RoomsGroup;
    private readonly UIPanel RoomGroup;
    private readonly UIPanel PartyGroup;
    private readonly UIPanel WatchGroup;
    private readonly UIPanel ResultsGroup;
    private readonly UIPanel RecordsGroup;
    private readonly UIPanel[] TabGroups;

    private readonly long ClockStartTick = Environment.TickCount64;
    private long LastClockSecond = -1;
    private UIPanel? VisibleGroup;
    private Guid? JoinPasswordRoomId;
    private int _shownInvitations;
    private int _roomMembersShown = BattleworldLobbyLayout.MEMBER_ROWS;
    private UIPanel _roomLowerGroup = null!;
    private UIPanel _roomActionsGroup = null!;

    public BattleworldLobbyControl(BattleworldLobbyState state)
        : base("_nsett", false)
    {
        State = state;
        Name = "BattleworldLobby";
        Visible = false;
        UsesControlStack = true;
        Width = BattleworldLobbyLayout.WIDTH;
        Height = BattleworldLobbyLayout.HEIGHT;
        this.CenterOnScreen();

        OkButton = CreateCloseButton(RequestClose, 20, 3);

        Caption("Battleworld", 0, BattleworldLobbyLayout.TITLE_TOP, Width, HorizontalAlignment.Center, LegendColors.Gold);

        ActivityLabel = Caption(string.Empty, BattleworldLobbyLayout.LEFT, BattleworldLobbyLayout.STATUS_TOP + 5, BattleworldLobbyLayout.STATUS_WIDTH);

        ActivityButton = AddButton(string.Empty, BattleworldLobbyLayout.ACTIVITY_BUTTON_WIDTH, BattleworldLobbyLayout.ACTIVITY_BUTTON_X, BattleworldLobbyLayout.STATUS_TOP, OnActivityClicked);
        ReturnButton = AddButton(
            "Return to Unora",
            BattleworldLobbyLayout.RETURN_BUTTON_WIDTH,
            BattleworldLobbyLayout.RETURN_BUTTON_X,
            BattleworldLobbyLayout.STATUS_TOP,
            OnReturnClicked);

        NoticeLabel = Caption(string.Empty, BattleworldLobbyLayout.LEFT, BattleworldLobbyLayout.NOTICE_TOP + 2, BattleworldLobbyLayout.INNER_WIDTH);

        for (var i = 0; i < InvitationLabels.Length; i++)
        {
            var slot = i;
            var y = BattleworldLobbyLayout.INVITATION_TOP + (i * BattleworldLobbyLayout.INVITATION_ROW_HEIGHT);

            InvitationLabels[i] = Caption(string.Empty, BattleworldLobbyLayout.LEFT, y + 5, 360);
            InvitationAccept[i] = AddButton("Accept", 76, BattleworldLobbyLayout.LEFT + 366, y, () => InvitationAction(slot, true));
            InvitationDecline[i] = AddButton("Decline", 76, BattleworldLobbyLayout.LEFT + 448, y, () => InvitationAction(slot, false));
            InvitationAccept[i].Visible = false;
            InvitationDecline[i].Visible = false;
            InvitationLabels[i].Visible = false;
        }

        InvitationMoreLabel = Caption(
            string.Empty,
            BattleworldLobbyLayout.LEFT + 530,
            BattleworldLobbyLayout.INVITATION_TOP + 5,
            BattleworldLobbyLayout.INNER_WIDTH - 530,
            HorizontalAlignment.Right,
            LegendColors.Gray);
        InvitationMoreLabel.Visible = false;

        var tabNames = new[] { "Play", "Rooms", "Party", "Watch", "Results", "Records" };

        for (var i = 0; i < TabButtons.Length; i++)
        {
            var tab = (BattleworldTab)i;
            TabButtons[i] = AddButton(
                tabNames[i],
                BattleworldLobbyLayout.TAB_WIDTH,
                BattleworldLobbyLayout.LEFT + (i * (BattleworldLobbyLayout.TAB_WIDTH + BattleworldLobbyLayout.TAB_GAP)),
                BattleworldLobbyLayout.TABS_TOP,
                () => SwitchTab(tab));
        }

        PlayGroup = BuildPlayGroup(out _playCreatePasswordBox, out _playAccessButton);
        RoomsGroup = BuildRoomsGroup(out _roomJoinPasswordBox, out _joinCodeBox, out _joinCodePasswordBox);
        RoomGroup = BuildRoomGroup(out _roomInviteBox);
        PartyGroup = BuildPartyGroup(out _partyInviteBox);
        WatchGroup = BuildWatchGroup();
        ResultsGroup = BuildResultsGroup();
        RecordsGroup = BuildRecordsGroup();

        TabGroups = [PlayGroup, RoomsGroup, RoomGroup, PartyGroup, WatchGroup, ResultsGroup, RecordsGroup];
        foreach (var group in TabGroups)
        {
            group.X = 0;
            AddChild(group);
        }

        Refresh();
    }

    /// <summary>Raised with every action the window sends, sequence already assigned by the state.</summary>
    public event Action<BattleworldActionArgs>? ActionRequested;

    /// <summary>Raised when the player closes the window themselves, so the match-hiding claim can be dropped.</summary>
    public event Action? PlayerClosed;

    /// <summary>
    ///     The window's clock in milliseconds from a wall clock, so it keeps counting while the window is hidden
    ///     (the framework never updates invisible children); the state counts its clocks from it.
    /// </summary>
    public long CurrentMs => Environment.TickCount64 - ClockStartTick;

    private long NowMs => CurrentMs;

    /// <summary>Shows the window over its current state.</summary>
    public void ShowLobby()
    {
        Refresh();
        Show();
        Refresh();
    }

    /// <summary>Forgets the window's own half-typed text (passwords included) and hides. The state resets separately.</summary>
    public void ResetAndHide()
    {
        ClearAllBoxes();
        Hide();
    }

    public override void Hide()
    {
        ClearPasswordBoxes();
        base.Hide();
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (e.Keycode == Keycode.Escape)
        {
            RequestClose();
            e.Handled = true;
            return;
        }

        //Enter in a setting box applies it, like its Apply button
        if (e.Keycode == Keycode.Enter)
        {
            foreach (var row in SettingRows)
            {
                if ((row is not null) && row.BoxIsFocused && row.TryApplyBox())
                {
                    e.Handled = true;
                    return;
                }
            }
        }

        base.OnKeyDown(e);
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        //UIPanel.Update never reaches an invisible window, so there is no hidden tick to run here: the
        //wall clock still counts, and the first Update after reopening expires anything that timed out
        //meanwhile and shows the outcome.
        SyncDraftsFromBoxes();

        var expired = State.Tick(NowMs);
        var second = NowMs / 1000;

        if (expired || (second != LastClockSecond))
        {
            LastClockSecond = second;
            Refresh();
        }

        if (expired)
            ContinueRecords();
    }

    //--- small builders over a tab group ---

    private static CustomButton GroupButton(UIPanel group, string caption, int width, int x, int y, Action onClick)
    {
        var button = new CustomButton(caption, width) { X = x, Y = y };
        button.Clicked += () => onClick();
        group.AddChild(button);
        return button;
    }

    /// <summary>
    ///     A page-sized group laid over the page so its controls can move together. It lets clicks that miss its own
    ///     controls through; an ordinary panel would swallow every click meant for the controls beneath it.
    /// </summary>
    internal static UIPanel OverlayGroup()
        => new()
        {
            Width = BattleworldLobbyLayout.WIDTH,
            Height = BattleworldLobbyLayout.CONTENT_BOTTOM - BattleworldLobbyLayout.CONTENT_TOP,
            IsPassThrough = true
        };

    private static UILabel GroupCaption(UIPanel group, string text, int x, int y, int width, HorizontalAlignment alignment = HorizontalAlignment.Left, Color? color = null)
    {
        var label = new UILabel
        {
            X = x,
            Y = y,
            Width = width,
            Height = TextRenderer.CHAR_HEIGHT,
            HorizontalAlignment = alignment,
            ForegroundColor = color ?? LegendColors.White,
            IsHitTestVisible = false,
            Text = text
        };
        group.AddChild(label);
        return label;
    }

    private static CustomTextBox GroupBox(UIPanel group, string hint, int x, int y, int width, bool masked = false)
    {
        var box = new CustomTextBox
        {
            X = x,
            Y = y,
            Width = width,
            Height = BOX_HEIGHT,
            IsSelectable = true,
            IsTabStop = true,
            IsMasked = masked,
            MaxLength = 64,
            MaxByteCount = BattleworldProtocol.MAX_VALUE_BYTES,
            ByteEncoding = BattleworldPacketText.PacketEncoding,
            HintText = hint
        };
        group.AddChild(box);
        return box;
    }

    private static BattleworldRow[] GroupRows(UIPanel group, int count, int top, int columns, Action<int> onSelect)
    {
        var rows = new BattleworldRow[count];

        for (var i = 0; i < count; i++)
        {
            var slot = i;
            var row = new BattleworldRow(BattleworldLobbyLayout.INNER_WIDTH, columns)
            {
                X = BattleworldLobbyLayout.LEFT,
                Y = top + (i * BattleworldLobbyLayout.ROW_HEIGHT),
                Visible = false
            };
            row.Clicked += () => onSelect(slot);
            group.AddChild(row);
            rows[i] = row;
        }

        return rows;
    }

    private static (CustomButton Prev, CustomButton Next, UILabel Label) GroupPager(UIPanel group, int y, Action<int> turn)
    {
        var prev = GroupButton(group, "<", SMALL_BUTTON, BattleworldLobbyLayout.LEFT, y, () => turn(-1));
        var next = GroupButton(group, ">", SMALL_BUTTON, BattleworldLobbyLayout.LEFT + SMALL_BUTTON + GAP, y, () => turn(1));
        var label = GroupCaption(group, string.Empty, BattleworldLobbyLayout.LEFT + (2 * SMALL_BUTTON) + 10, y + 5, 220, color: LegendColors.Gray);
        return (prev, next, label);
    }

    private static void GroupHeaders(UIPanel group, int top, IReadOnlyList<int> widths, params string[] headers)
    {
        for (var i = 0; i < headers.Length; i++)
        {
            var width = i < widths.Count ? widths[i] : 0;
            GroupCaption(group, headers[i], BattleworldLobbyLayout.LEFT + BattleworldLobbyLayout.ColumnLeft(widths, i) + 4, top, Math.Max(0, width - 8), color: LegendColors.Gold);
        }
    }

    private static void ApplyButton(CustomButton button, string caption, bool enabled, bool pending)
    {
        button.Enabled = enabled && !pending;
        button.Caption = pending ? caption + "..." : caption;
    }

    private bool Send(bool ok, BattleworldActionArgs? args)
    {
        if (!ok || (args is null))
            return false;

        //the packet writer refuses text the game's encoding cannot carry, so answer here instead of failing in it
        if (!BattleworldPacketText.Fits(args.Name) || !BattleworldPacketText.Fits(args.Text))
        {
            State.ApplyNotice(new BattleworldNotice { Success = false, ActionSequence = args.Sequence, Text = "That text is too long or has characters the game cannot use." });
            Refresh();
            return false;
        }

        ActionRequested?.Invoke(args);
        Refresh();
        return true;
    }

    /// <summary>After an answer: loads the records list the player switched to meanwhile.</summary>
    public void ContinueRecords() => Send(State.TryContinueRecords(Visible, NowMs, out var args) ? args : null);

    private void Send(BattleworldActionArgs? args) => Send(args is not null, args);

    private void RequestClose()
    {
        if (!Visible)
            return;

        ClearPasswordBoxes();
        PlayerClosed?.Invoke();
        ActionRequested?.Invoke(State.BuildClose());
        Hide();
    }

    private void SwitchTab(BattleworldTab tab)
    {
        //in a room or a ready check the Rooms tab is the player's own room
        if ((tab == BattleworldTab.Rooms) && State.InRoom)
            State.SelectTab(BattleworldTab.Rooms);
        else
            State.SelectTab(tab);

        if (tab == BattleworldTab.Records)
            Send(State.TryEnsureRecords(NowMs, out var args), args);

        Refresh();
    }

    /// <summary>Test-hook entry: shows a tab by name without any server contact.</summary>
    public void ShowTabForSample(BattleworldTab tab)
    {
        State.SelectTab(tab);
        Refresh();
    }

    private void OnActivityClicked() => Send(State.TryPrimaryAction(NowMs, out var args), args);

    private void OnReturnClicked() => Send(State.TryReturnToUnora(NowMs, out var args), args);

    private void InvitationAction(int slot, bool accept)
    {
        if (InvitationAt[slot] is not { } invitation)
            return;

        if (accept)
            Send(State.TryAccept(invitation, NowMs, out var accepted), accepted);
        else
            Send(State.TryDecline(invitation, NowMs, out var declined), declined);
    }

    //--- Play ---

    private BattleworldRow[] GameRows = Array.Empty<BattleworldRow>();
    private CustomButton _playQuickButton = null!;
    private CustomButton _playCreateButton = null!;
    private CustomButton _playAccessButton;
    private CustomTextBox _playCreatePasswordBox;
    private UILabel _playDetailLabel = null!;
    private UILabel _playEmptyLabel = null!;
    private UILabel _playOmittedLabel = null!;
    private CustomButton _playPrevButton = null!;
    private CustomButton _playNextButton = null!;
    private UILabel _playPageLabel = null!;
    private int _playRowsShown = BattleworldLobbyLayout.PlayRows(0);

    private UIPanel BuildPlayGroup(out CustomTextBox createPasswordBox, out CustomButton accessButton)
    {
        var group = new UIPanel { Width = BattleworldLobbyLayout.WIDTH, Height = BattleworldLobbyLayout.CONTENT_BOTTOM - BattleworldLobbyLayout.CONTENT_TOP };
        const int headerTop = 0;
        const int rowsTop = headerTop + BattleworldLobbyLayout.LIST_HEADER_HEIGHT;

        GroupHeaders(group, headerTop, BattleworldLobbyLayout.PlayColumns, "Game", "Players", "Queued", "Playing");

        var rows = GroupRows(group, BattleworldLobbyLayout.PlayRows(0), rowsTop, 4, slot =>
        {
            var games = State.Snapshot?.Games.Items ?? [];

            if ((State.GameFirst + slot) < games.Count)
            {
                State.SelectGame(games[State.GameFirst + slot].Key);
                Refresh();
            }
        });
        GameRows = rows;
        for (var i = 0; i < rows.Length; i++)
            rows[i].SetWidths(BattleworldLobbyLayout.PlayColumns);

        _playEmptyLabel = GroupCaption(group, "No games listed. Battleworld is quiet right now.", BattleworldLobbyLayout.LEFT, rowsTop + 40, BattleworldLobbyLayout.INNER_WIDTH, HorizontalAlignment.Center, LegendColors.Gray);

        var pagerTop = rowsTop + (_playRowsShown * BattleworldLobbyLayout.ROW_HEIGHT) + 4;
        (_playPrevButton, _playNextButton, _playPageLabel) = GroupPager(group, pagerTop, dir =>
        {
            State.Page("game", dir, State.Snapshot?.Games.Items.Count ?? 0, _playRowsShown);
            Refresh();
        });

        _playDetailLabel = GroupCaption(group, string.Empty, BattleworldLobbyLayout.LEFT, pagerTop + BattleworldLobbyLayout.PAGER_HEIGHT + 4, BattleworldLobbyLayout.INNER_WIDTH);
        _playDetailLabel.WordWrap = true;
        _playDetailLabel.VerticalAlignment = VerticalAlignment.Top;
        _playDetailLabel.Height = 28;

        var buttonsTop = pagerTop + BattleworldLobbyLayout.PAGER_HEIGHT + 36;
        _playQuickButton = GroupButton(group, "Quick Match", 118, BattleworldLobbyLayout.LEFT, buttonsTop, OnQuickClicked);
        accessButton = GroupButton(group, "Access: Public", 150, BattleworldLobbyLayout.LEFT + 124, buttonsTop, OnCycleAccess);
        createPasswordBox = GroupBox(group, "Password", BattleworldLobbyLayout.LEFT + 280, buttonsTop, 140, masked: true);
        _playCreateButton = GroupButton(group, "Create Room", 118, BattleworldLobbyLayout.LEFT + 426, buttonsTop, OnCreateClicked);

        _playOmittedLabel = GroupCaption(group, string.Empty, BattleworldLobbyLayout.LEFT, buttonsTop + BOX_HEIGHT + 6, BattleworldLobbyLayout.INNER_WIDTH, color: LegendColors.Gray);

        _playAccessButton = accessButton;
        _playCreatePasswordBox = createPasswordBox;
        return group;
    }

    private void OnCycleAccess()
    {
        State.CreateAccess = State.CreateAccess switch
        {
            BattleworldRoomAccess.Public => BattleworldRoomAccess.Private,
            BattleworldRoomAccess.Private => BattleworldRoomAccess.InviteOnly,
            BattleworldRoomAccess.InviteOnly => BattleworldRoomAccess.Password,
            _ => BattleworldRoomAccess.Public
        };
        Refresh();
    }

    private void OnQuickClicked()
    {
        if (State.SelectedGame is { } game && Send(State.TryQuickMatch(game.Key, NowMs, out var args), args))
            Refresh();
    }

    private void OnCreateClicked()
    {
        if (State.SelectedGame is not { } game)
            return;

        if (State.CreateAccess == BattleworldRoomAccess.Password)
        {
            var password = _playCreatePasswordBox.Text;

            if (Send(State.TryCreateRoom(game.Key, State.CreateAccess, password, NowMs, out var args), args))
                _playCreatePasswordBox.Text = string.Empty;
        } else if (Send(State.TryCreateRoom(game.Key, State.CreateAccess, null, NowMs, out var args), args))
            _playCreatePasswordBox.Text = string.Empty;
    }

    //--- Rooms (open rooms + join by code) ---

    private BattleworldRow[] RoomRows = Array.Empty<BattleworldRow>();
    private CustomTextBox _roomJoinPasswordBox;
    private CustomTextBox _joinCodeBox;
    private CustomTextBox _joinCodePasswordBox;
    private CustomButton _roomJoinButton = null!;
    private CustomButton _joinByCodeButton = null!;
    private UILabel _roomEmptyLabel = null!;
    private UILabel _roomOmittedLabel = null!;
    private UILabel _roomPasswordLabel = null!;
    private CustomButton _roomPrevButton = null!;
    private CustomButton _roomNextButton = null!;
    private UILabel _roomPageLabel = null!;
    private UILabel _joinCodeLabel = null!;
    private int _roomsRowsShown = BattleworldLobbyLayout.RoomsRows(0);

    private UIPanel BuildRoomsGroup(out CustomTextBox joinPasswordBox, out CustomTextBox joinCodeBox, out CustomTextBox joinCodePasswordBox)
    {
        var group = new UIPanel { Width = BattleworldLobbyLayout.WIDTH, Height = BattleworldLobbyLayout.CONTENT_BOTTOM - BattleworldLobbyLayout.CONTENT_TOP };
        const int rowsTop = BattleworldLobbyLayout.LIST_HEADER_HEIGHT;

        GroupHeaders(group, 0, BattleworldLobbyLayout.RoomsColumns, "Game", "Host", "Players", "Access");

        var rows = GroupRows(group, BattleworldLobbyLayout.RoomsRows(0), rowsTop, 4, slot =>
        {
            var rooms = State.Snapshot?.OpenRooms.Items ?? [];

            if ((State.RoomFirst + slot) < rooms.Count)
            {
                State.SelectRoom(rooms[State.RoomFirst + slot].Id);
                Refresh();
            }
        });
        RoomRows = rows;
        for (var i = 0; i < rows.Length; i++)
            rows[i].SetWidths(BattleworldLobbyLayout.RoomsColumns);

        _roomEmptyLabel = GroupCaption(group, "No open rooms. Create one from Play.", BattleworldLobbyLayout.LEFT, rowsTop + 40, BattleworldLobbyLayout.INNER_WIDTH, HorizontalAlignment.Center, LegendColors.Gray);

        var pagerTop = rowsTop + (_roomsRowsShown * BattleworldLobbyLayout.ROW_HEIGHT) + 4;
        (_roomPrevButton, _roomNextButton, _roomPageLabel) = GroupPager(group, pagerTop, dir =>
        {
            State.Page("room", dir, State.Snapshot?.OpenRooms.Items.Count ?? 0, _roomsRowsShown);
            Refresh();
        });

        var joinTop = pagerTop + BattleworldLobbyLayout.PAGER_HEIGHT + 8;
        _roomPasswordLabel = GroupCaption(group, "Password", BattleworldLobbyLayout.LEFT, joinTop + 5, 76);
        joinPasswordBox = GroupBox(group, "Password", BattleworldLobbyLayout.LEFT + 82, joinTop, 150, masked: true);
        _roomJoinButton = GroupButton(group, "Join Room", 110, BattleworldLobbyLayout.LEFT + 238, joinTop, OnJoinRoomClicked);

        var codeTop = joinTop + BOX_HEIGHT + 10;
        _joinCodeLabel = GroupCaption(group, "Code", BattleworldLobbyLayout.LEFT, codeTop + 5, 40);
        joinCodeBox = GroupBox(group, "Room code", BattleworldLobbyLayout.LEFT + 46, codeTop, 130);
        joinCodePasswordBox = GroupBox(group, "Password (if any)", BattleworldLobbyLayout.LEFT + 182, codeTop, 160, masked: true);
        _joinByCodeButton = GroupButton(group, "Join by Code", 118, BattleworldLobbyLayout.LEFT + 348, codeTop, OnJoinByCodeClicked);

        _roomOmittedLabel = GroupCaption(group, string.Empty, BattleworldLobbyLayout.LEFT, codeTop + BOX_HEIGHT + 6, BattleworldLobbyLayout.INNER_WIDTH, color: LegendColors.Gray);

        _roomJoinPasswordBox = joinPasswordBox;
        _joinCodeBox = joinCodeBox;
        _joinCodePasswordBox = joinCodePasswordBox;
        return group;
    }

    private void OnJoinRoomClicked()
    {
        if (State.SelectedRoom is not { } room)
            return;

        var password = room.Access == BattleworldRoomAccess.Password ? _roomJoinPasswordBox.Text : null;

        if (Send(State.TryJoinRoom(room, password, NowMs, out var args), args))
            _roomJoinPasswordBox.Text = string.Empty;
    }

    private void OnJoinByCodeClicked()
    {
        var password = _joinCodePasswordBox.Text.Length == 0 ? null : _joinCodePasswordBox.Text;

        if (Send(State.TryJoinByCode(_joinCodeBox.Text, password, NowMs, out var args), args))
        {
            _joinCodeBox.Text = string.Empty;
            _joinCodePasswordBox.Text = string.Empty;
        }
    }

    //--- My room (replaces Rooms while in one) ---

    private BattleworldRow[] MemberRows = Array.Empty<BattleworldRow>();
    private UILabel _roomCodeLabel = null!;
    private CustomButton _roomCopyButton = null!;
    private CustomButton _roomRemoveButton = null!;
    private CustomButton _roomStartButton = null!;
    private CustomButton _roomReadyButton = null!;
    private CustomButton _roomCancelButton = null!;
    private CustomButton _roomLeaveButton = null!;
    private CustomButton _roomInviteButton = null!;
    private CustomTextBox _roomInviteBox;
    private UILabel _roomMembersOmittedLabel = null!;
    private CustomButton _memberPrevButton = null!;
    private CustomButton _memberNextButton = null!;
    private readonly CustomButton[] TeamButtons = new CustomButton[BattleworldLobbyLayout.MAX_TEAM_BUTTONS];
    private UILabel _teamCaption = null!;
    private readonly BattleworldSettingRow[] SettingRows = new BattleworldSettingRow[BattleworldLobbyLayout.SETTING_ROWS];
    private CustomButton _settingPrevButton = null!;
    private CustomButton _settingNextButton = null!;
    private UILabel _settingOmittedLabel = null!;
    private UILabel _memberPageLabel = null!;
    private UILabel _settingPageLabel = null!;

    private UIPanel BuildRoomGroup(out CustomTextBox inviteBox)
    {
        var group = new UIPanel { Width = BattleworldLobbyLayout.WIDTH, Height = BattleworldLobbyLayout.CONTENT_BOTTOM - BattleworldLobbyLayout.CONTENT_TOP };
        const int left = BattleworldLobbyLayout.LEFT;

        _roomCodeLabel = GroupCaption(group, string.Empty, left, 0, 430, color: LegendColors.Gold);
        _roomCopyButton = GroupButton(group, "Copy code", 96, left + 436, 0, () =>
        {
            if (State.Snapshot?.MyRoom is { } room)
                Clipboard.SetText(room.Code);
        });

        var membersTop = 24;
        GroupHeaders(group, membersTop, BattleworldLobbyLayout.MemberColumns, "Player", "Team", "Ready", "");

        var rows = GroupRows(group, BattleworldLobbyLayout.MEMBER_ROWS, membersTop + BattleworldLobbyLayout.LIST_HEADER_HEIGHT, 4, slot =>
        {
            var members = State.Snapshot?.MyRoom?.Members.Items ?? [];

            if ((State.MemberFirst + slot) < members.Count)
            {
                State.SelectRoomMember(members[State.MemberFirst + slot].Name);
                Refresh();
            }
        });
        MemberRows = rows;
        for (var i = 0; i < rows.Length; i++)
            rows[i].SetWidths(BattleworldLobbyLayout.MemberColumns);

        var memberPagerTop = membersTop + BattleworldLobbyLayout.LIST_HEADER_HEIGHT + (BattleworldLobbyLayout.MEMBER_ROWS * BattleworldLobbyLayout.ROW_HEIGHT) + 2;
        (_memberPrevButton, _memberNextButton, _memberPageLabel) = GroupPager(group, memberPagerTop, dir =>
        {
            State.Page("member", dir, State.Snapshot?.MyRoom?.Members.Items.Count ?? 0, _roomMembersShown);
            Refresh();
        });
        _memberPrevButton.X = left + BattleworldLobbyLayout.INNER_WIDTH - 62;
        _memberNextButton.X = left + BattleworldLobbyLayout.INNER_WIDTH - 28;
        _memberPageLabel.X = left + 210;
        _memberPageLabel.Width = 150;
        _memberPageLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _roomMembersOmittedLabel = GroupCaption(group, string.Empty, left + 420, memberPagerTop + 5, 110, color: LegendColors.Gray);

        var teamTop = memberPagerTop + BattleworldLobbyLayout.PAGER_HEIGHT + 2;
        _roomLowerGroup = OverlayGroup();
        group.AddChild(_roomLowerGroup);
        _teamCaption = GroupCaption(_roomLowerGroup, "Team", left, teamTop + 5, 44);

        for (var i = 0; i < TeamButtons.Length; i++)
        {
            var team = i - 1;
            //positions and widths are set in RefreshRoom from the room's team count; created hidden at the two-team size
            TeamButtons[i] = GroupButton(_roomLowerGroup, i == 0 ? "Auto" : $"Team {i}", BattleworldLobbyLayout.TeamButtonWidth(2), BattleworldLobbyLayout.TeamButtonX(i, 2), teamTop, () =>
            {
                if (Send(State.TryChooseTeam(team, NowMs, out var args), args))
                    Refresh();
            });
            TeamButtons[i].Visible = false;
        }

        var settingsTop = teamTop + BOX_HEIGHT + 8;
        GroupCaption(_roomLowerGroup, "Settings", left, settingsTop, 200, color: LegendColors.Gold);
        (_settingPrevButton, _settingNextButton, _settingPageLabel) = GroupPager(_roomLowerGroup, settingsTop - 4, dir =>
        {
            State.Page("setting", dir, State.Snapshot?.MyRoom?.Settings.Items.Count ?? 0, BattleworldLobbyLayout.SettingsShown(_shownInvitations));
            Refresh();
        });
        _settingPrevButton.X = left + BattleworldLobbyLayout.INNER_WIDTH - 62;
        _settingNextButton.X = left + BattleworldLobbyLayout.INNER_WIDTH - 28;
        _settingPageLabel.X = left + BattleworldLobbyLayout.INNER_WIDTH - 62 - 156;
        _settingPageLabel.Width = 150;
        _settingPageLabel.HorizontalAlignment = HorizontalAlignment.Right;

        for (var i = 0; i < SettingRows.Length; i++)
        {
            var row = new BattleworldSettingRow(_roomLowerGroup, left, settingsTop + BattleworldLobbyLayout.LIST_HEADER_HEIGHT + (i * 24), SendSettingText);
            SettingRows[i] = row;
        }

        _settingOmittedLabel = GroupCaption(_roomLowerGroup, string.Empty, left, settingsTop + BattleworldLobbyLayout.LIST_HEADER_HEIGHT + (BattleworldLobbyLayout.SETTING_ROWS * 24), BattleworldLobbyLayout.INNER_WIDTH, color: LegendColors.Gray);

        _roomActionsGroup = OverlayGroup();
        _roomLowerGroup.AddChild(_roomActionsGroup);

        var inviteTop = settingsTop + BattleworldLobbyLayout.LIST_HEADER_HEIGHT + (BattleworldLobbyLayout.SETTING_ROWS * 24) + 14;
        inviteBox = GroupBox(_roomActionsGroup, "Invite player by name", left, inviteTop, 220);
        _roomInviteBox = inviteBox;
        _roomInviteButton = GroupButton(_roomActionsGroup, "Invite", 84, left + 226, inviteTop, OnRoomInviteClicked);

        var buttonsTop = inviteTop + BOX_HEIGHT + 8;
        _roomRemoveButton = GroupButton(_roomActionsGroup, "Remove", 84, left, buttonsTop, () =>
        {
            if (State.SelectedMember is { } member && Send(State.TryRemoveFromRoom(member.Name, NowMs, out var args), args))
                Refresh();
        });
        _roomStartButton = GroupButton(_roomActionsGroup, "Start ready check", 150, left + 90, buttonsTop, () => Send(State.TryStartReadyCheck(NowMs, out var a), a));
        _roomReadyButton = GroupButton(_roomActionsGroup, "Ready", 84, left + 246, buttonsTop, () => Send(State.TryReady(NowMs, out var a), a));
        _roomCancelButton = GroupButton(_roomActionsGroup, "Cancel room", 110, left + 336, buttonsTop, () => Send(State.TryCancelRoom(NowMs, out var a), a));
        _roomLeaveButton = GroupButton(_roomActionsGroup, "Leave", 84, left + 452, buttonsTop, () => Send(State.TryLeaveRoom(NowMs, out var a), a));

        return group;
    }

    private void OnRoomInviteClicked()
    {
        if (Send(State.TryInviteToRoom(_roomInviteBox.Text, NowMs, out var args), args))
            _roomInviteBox.Text = string.Empty;
    }

    internal void SendSettingText(string key, string value)
        => Send(State.TryChangeSetting(key, value, NowMs, out var args), args);

    //--- Party ---

    private BattleworldRow[] PartyRows = Array.Empty<BattleworldRow>();
    private CustomTextBox _partyInviteBox;
    private CustomButton _partyInviteButton = null!;
    private CustomButton _partyKickButton = null!;
    private CustomButton _partyLeaderButton = null!;
    private CustomButton _partyLeaveButton = null!;
    private UILabel _partyEmptyLabel = null!;
    private UILabel _partyOmittedLabel = null!;
    private CustomButton _partyPrevButton = null!;
    private CustomButton _partyNextButton = null!;
    private UILabel _partyPageLabel = null!;
    private int _partyRowsShown = BattleworldLobbyLayout.PartyRows(0);

    private UIPanel BuildPartyGroup(out CustomTextBox inviteBox)
    {
        var group = new UIPanel { Width = BattleworldLobbyLayout.WIDTH, Height = BattleworldLobbyLayout.CONTENT_BOTTOM - BattleworldLobbyLayout.CONTENT_TOP };
        const int left = BattleworldLobbyLayout.LEFT;
        const int rowsTop = BattleworldLobbyLayout.LIST_HEADER_HEIGHT;

        GroupHeaders(group, 0, BattleworldLobbyLayout.PartyColumns, "Player", "");

        var rows = GroupRows(group, BattleworldLobbyLayout.PartyRows(0), rowsTop, 2, slot =>
        {
            var members = State.Snapshot?.MyParty?.Members.Items ?? [];

            if ((State.PartyFirst + slot) < members.Count)
            {
                State.SelectPartyMember(members[State.PartyFirst + slot].Name);
                Refresh();
            }
        });
        PartyRows = rows;
        for (var i = 0; i < rows.Length; i++)
            rows[i].SetWidths(BattleworldLobbyLayout.PartyColumns);

        _partyEmptyLabel = GroupCaption(group, "No party yet. Invite a player by name to start one.", left, rowsTop + 40, BattleworldLobbyLayout.INNER_WIDTH, HorizontalAlignment.Center, LegendColors.Gray);

        var pagerTop = rowsTop + (_partyRowsShown * BattleworldLobbyLayout.ROW_HEIGHT) + 4;
        (_partyPrevButton, _partyNextButton, _partyPageLabel) = GroupPager(group, pagerTop, dir =>
        {
            State.Page("party", dir, State.Snapshot?.MyParty?.Members.Items.Count ?? 0, _partyRowsShown);
            Refresh();
        });

        var inviteTop = pagerTop + BattleworldLobbyLayout.PAGER_HEIGHT + 10;
        inviteBox = GroupBox(group, "Invite player by name", left, inviteTop, 230);
        _partyInviteBox = inviteBox;
        _partyInviteButton = GroupButton(group, "Invite", 84, left + 236, inviteTop, OnPartyInviteClicked);

        var buttonsTop = inviteTop + BOX_HEIGHT + 10;
        _partyKickButton = GroupButton(group, "Kick", 84, left, buttonsTop, () =>
        {
            if (State.SelectedParty is { } member && Send(State.TryPartyKick(member.Name, NowMs, out var a), a))
                Refresh();
        });
        _partyLeaderButton = GroupButton(group, "Make leader", 118, left + 90, buttonsTop, () =>
        {
            if (State.SelectedParty is { } member && Send(State.TryPartyMakeLeader(member.Name, NowMs, out var a), a))
                Refresh();
        });
        _partyLeaveButton = GroupButton(group, "Leave party", 118, left + 214, buttonsTop, () => Send(State.TryPartyLeave(NowMs, out var a), a));

        _partyOmittedLabel = GroupCaption(group, string.Empty, left, buttonsTop + BOX_HEIGHT + 6, BattleworldLobbyLayout.INNER_WIDTH, color: LegendColors.Gray);
        return group;
    }

    private void OnPartyInviteClicked()
    {
        if (Send(State.TryPartyInvite(_partyInviteBox.Text, NowMs, out var args), args))
            _partyInviteBox.Text = string.Empty;
    }

    //--- Watch ---

    private BattleworldRow[] WatchRows = Array.Empty<BattleworldRow>();
    private CustomButton _watchButton = null!;
    private UILabel _watchEmptyLabel = null!;
    private UILabel _watchOmittedLabel = null!;
    private CustomButton _watchPrevButton = null!;
    private CustomButton _watchNextButton = null!;
    private UILabel _watchPageLabel = null!;
    private int _watchRowsShown = BattleworldLobbyLayout.WatchRows(0);

    private UIPanel BuildWatchGroup()
    {
        var group = new UIPanel { Width = BattleworldLobbyLayout.WIDTH, Height = BattleworldLobbyLayout.CONTENT_BOTTOM - BattleworldLobbyLayout.CONTENT_TOP };
        const int left = BattleworldLobbyLayout.LEFT;
        const int rowsTop = BattleworldLobbyLayout.LIST_HEADER_HEIGHT;

        GroupHeaders(group, 0, BattleworldLobbyLayout.WatchColumns, "Game", "Players", "Running");

        var rows = GroupRows(group, BattleworldLobbyLayout.WatchRows(0), rowsTop, 3, slot =>
        {
            var matches = State.Snapshot?.WatchableMatches.Items ?? [];

            if ((State.WatchFirst + slot) < matches.Count)
            {
                State.SelectWatch(matches[State.WatchFirst + slot].Id);
                Refresh();
            }
        });
        WatchRows = rows;
        for (var i = 0; i < rows.Length; i++)
            rows[i].SetWidths(BattleworldLobbyLayout.WatchColumns);

        _watchEmptyLabel = GroupCaption(group, "No matches are open to watch right now.", left, rowsTop + 40, BattleworldLobbyLayout.INNER_WIDTH, HorizontalAlignment.Center, LegendColors.Gray);

        var pagerTop = rowsTop + (_watchRowsShown * BattleworldLobbyLayout.ROW_HEIGHT) + 4;
        (_watchPrevButton, _watchNextButton, _watchPageLabel) = GroupPager(group, pagerTop, dir =>
        {
            State.Page("watch", dir, State.Snapshot?.WatchableMatches.Items.Count ?? 0, _watchRowsShown);
            Refresh();
        });

        var buttonsTop = pagerTop + BattleworldLobbyLayout.PAGER_HEIGHT + 10;
        _watchButton = GroupButton(group, "Watch", 100, left, buttonsTop, () =>
        {
            if (State.SelectedWatch is { } match && Send(State.TryWatch(match.Id, NowMs, out var a), a))
                Refresh();
        });

        _watchOmittedLabel = GroupCaption(group, string.Empty, left, buttonsTop + BOX_HEIGHT + 6, BattleworldLobbyLayout.INNER_WIDTH, color: LegendColors.Gray);
        return group;
    }

    //--- Results ---

    private BattleworldRow[] ResultRows = Array.Empty<BattleworldRow>();
    private UILabel _resultHeaderLabel = null!;
    private CustomButton _rematchButton = null!;
    private UILabel _resultEmptyLabel = null!;
    private UILabel _resultOmittedLabel = null!;
    private CustomButton _resultPrevButton = null!;
    private CustomButton _resultNextButton = null!;
    private UILabel _resultPageLabel = null!;
    private int _resultsRowsShown = BattleworldLobbyLayout.ResultsRows(0);

    private UIPanel BuildResultsGroup()
    {
        var group = new UIPanel { Width = BattleworldLobbyLayout.WIDTH, Height = BattleworldLobbyLayout.CONTENT_BOTTOM - BattleworldLobbyLayout.CONTENT_TOP };
        const int left = BattleworldLobbyLayout.LEFT;

        _resultHeaderLabel = GroupCaption(group, string.Empty, left, 0, BattleworldLobbyLayout.INNER_WIDTH, color: LegendColors.Gold);

        const int rowsTop = BattleworldLobbyLayout.RESULT_ROWS_TOP;
        GroupHeaders(group, BattleworldLobbyLayout.RESULT_HEADER_TOP, BattleworldLobbyLayout.ResultsColumns, "Place", "Player", "Score", "");

        var rows = GroupRows(group, BattleworldLobbyLayout.ResultsRows(0), rowsTop, 4, _ => { });
        ResultRows = rows;
        for (var i = 0; i < rows.Length; i++)
            rows[i].SetWidths(BattleworldLobbyLayout.ResultsColumns);

        _resultEmptyLabel = GroupCaption(group, "No result yet. Finish a match and it will show here.", left, rowsTop + 40, BattleworldLobbyLayout.INNER_WIDTH, HorizontalAlignment.Center, LegendColors.Gray);

        var pagerTop = rowsTop + (_resultsRowsShown * BattleworldLobbyLayout.ROW_HEIGHT) + 4;
        (_resultPrevButton, _resultNextButton, _resultPageLabel) = GroupPager(group, pagerTop, dir =>
        {
            State.Page("result", dir, State.Snapshot?.LastResult?.Rows.Items.Count ?? 0, _resultsRowsShown);
            Refresh();
        });

        var buttonsTop = pagerTop + BattleworldLobbyLayout.PAGER_HEIGHT + 10;
        _rematchButton = GroupButton(group, "Rematch", 110, left, buttonsTop, () => Send(State.TryRematch(NowMs, out var a), a));

        _resultOmittedLabel = GroupCaption(group, string.Empty, left, buttonsTop + BOX_HEIGHT + 6, BattleworldLobbyLayout.INNER_WIDTH, color: LegendColors.Gray);
        return group;
    }

    //--- Records ---

    private readonly CustomButton[] RecordsTabButtons = new CustomButton[4];
    private readonly CustomButton[] RecordsFilterButtons = new CustomButton[BattleworldLobbyLayout.RECORD_FILTER_BUTTONS];
    private BattleworldRow[] RecordRows = Array.Empty<BattleworldRow>();
    private readonly UILabel[] RecordHeaderLabels = new UILabel[BattleworldProtocol.MAX_COLUMNS];
    private UILabel _recordsTitleLabel = null!;
    private UILabel _recordsEmptyLabel = null!;
    private UILabel _recordsOmittedLabel = null!;
    private CustomButton _recordsPrevButton = null!;
    private CustomButton _recordsNextButton = null!;
    private UILabel _recordsPageLabel = null!;
    private CustomButton _recordsFilterPrevButton = null!;
    private CustomButton _recordsFilterNextButton = null!;
    private int _recordsRowsShown = BattleworldLobbyLayout.RecordsRows(0);

    private static readonly BattleworldRecordsType[] RecordsTypes =
    [
        BattleworldRecordsType.MyStatistics,
        BattleworldRecordsType.MatchHistory,
        BattleworldRecordsType.Leaderboard,
        BattleworldRecordsType.Seasons
    ];

    private static readonly string[] RecordsTabNames = ["My statistics", "Match history", "Leaderboard", "Seasons"];

    private UIPanel BuildRecordsGroup()
    {
        var group = new UIPanel { Width = BattleworldLobbyLayout.WIDTH, Height = BattleworldLobbyLayout.CONTENT_BOTTOM - BattleworldLobbyLayout.CONTENT_TOP };
        const int left = BattleworldLobbyLayout.LEFT;

        for (var i = 0; i < RecordsTabButtons.Length; i++)
        {
            var type = RecordsTypes[i];
            RecordsTabButtons[i] = GroupButton(group, RecordsTabNames[i], 136, left + (i * 142), 0, () =>
            {
                var wasPending = State.IsPending(BattleworldActionType.RecordsPage);
                Send(State.TrySelectRecordsTab(type, NowMs, out var a), a);
                if (!wasPending && !State.IsPending(BattleworldActionType.RecordsPage))
                    Refresh();
            });
        }

        _recordsTitleLabel = GroupCaption(group, string.Empty, left, 30, BattleworldLobbyLayout.INNER_WIDTH, color: LegendColors.Gold);

        const int filterTop = BattleworldLobbyLayout.RECORD_FILTER_TOP;
        _recordsFilterPrevButton = GroupButton(group, "<", SMALL_BUTTON, left, filterTop, () =>
        {
            State.Page("filter", -1, State.CurrentRecords?.Filters.Items.Count ?? 0, RecordsFilterButtons.Length);
            Refresh();
        });
        _recordsFilterNextButton = GroupButton(group, ">", SMALL_BUTTON, left + SMALL_BUTTON + GAP, filterTop, () =>
        {
            State.Page("filter", 1, State.CurrentRecords?.Filters.Items.Count ?? 0, RecordsFilterButtons.Length);
            Refresh();
        });

        for (var i = 0; i < RecordsFilterButtons.Length; i++)
        {
            var slot = i;
            var (filterX, filterY) = BattleworldLobbyLayout.RecordFilterButtonPos(i, filterTop);
            RecordsFilterButtons[i] = GroupButton(group, string.Empty, BattleworldLobbyLayout.RECORD_FILTER_BUTTON_WIDTH, filterX, filterY, () =>
            {
                var filters = State.CurrentRecords?.Filters.Items ?? [];

                if ((State.RecordsFilterFirst + slot) < filters.Count)
                    Send(State.TrySelectRecordsFilter(filters[State.RecordsFilterFirst + slot], NowMs, out var a), a);
            });
            RecordsFilterButtons[i].Visible = false;
        }

        const int headerTop = BattleworldLobbyLayout.RECORDS_HEADER_TOP;
        for (var i = 0; i < RecordHeaderLabels.Length; i++)
            RecordHeaderLabels[i] = GroupCaption(group, string.Empty, left, headerTop, 100, color: LegendColors.Gold);

        var rowsTop = headerTop + BattleworldLobbyLayout.LIST_HEADER_HEIGHT;
        var rows = GroupRows(group, BattleworldLobbyLayout.RecordsRows(0), rowsTop, BattleworldProtocol.MAX_COLUMNS, _ => { });
        RecordRows = rows;

        _recordsEmptyLabel = GroupCaption(group, "Nothing recorded here yet.", left, rowsTop + 40, BattleworldLobbyLayout.INNER_WIDTH, HorizontalAlignment.Center, LegendColors.Gray);

        var pagerTop = rowsTop + (_recordsRowsShown * BattleworldLobbyLayout.ROW_HEIGHT) + 4;
        (_recordsPrevButton, _recordsNextButton, _recordsPageLabel) = GroupPager(group, pagerTop, dir =>
            Send(State.TryRecordsTurn(dir, NowMs, out var a), a));

        _recordsOmittedLabel = GroupCaption(group, string.Empty, left, pagerTop + BattleworldLobbyLayout.PAGER_HEIGHT + 4, BattleworldLobbyLayout.INNER_WIDTH, color: LegendColors.Gray);
        return group;
    }

    //--- binding ---

    /// <summary>Rebuilds every visible label, row and button from the state. Safe while hidden and on every snapshot.</summary>
    public void Refresh()
    {
        RefreshHeader();
        var shownInvitations = RefreshInvitations();
        _shownInvitations = shownInvitations;

        var tabsTop = BattleworldLobbyLayout.TabsTop(shownInvitations);

        for (var i = 0; i < TabButtons.Length; i++)
        {
            TabButtons[i].Y = tabsTop;
            TabButtons[i].Selected = (BattleworldTab)i == State.SelectedTab;
        }

        TabButtons[(int)BattleworldTab.Rooms].Caption = State.InRoom ? "My room" : "Rooms";

        var contentTop = BattleworldLobbyLayout.ContentTop(shownInvitations);

        foreach (var group in TabGroups)
            group.Y = contentTop;

        var desiredGroup = State.SelectedTab switch
        {
            BattleworldTab.Rooms when State.InRoom => RoomGroup,
            BattleworldTab.Rooms => RoomsGroup,
            BattleworldTab.Party => PartyGroup,
            BattleworldTab.Watch => WatchGroup,
            BattleworldTab.Results => ResultsGroup,
            BattleworldTab.Records => RecordsGroup,
            _ => PlayGroup
        };

        //only the group that actually changes is hidden or shown: hiding a panel resets interaction
        //state down its tree, which would destroy the focus (and caret) of a box the viewer is typing in
        if (VisibleGroup != desiredGroup)
        {
            foreach (var group in TabGroups)
                if (group != desiredGroup)
                    group.Visible = false;

            desiredGroup.Visible = true;
            VisibleGroup = desiredGroup;
        }

        switch (State.SelectedTab)
        {
            case BattleworldTab.Play:
                RefreshPlay();
                break;
            case BattleworldTab.Rooms:
                if (State.InRoom)
                    RefreshRoom();
                else
                    RefreshRooms();

                break;
            case BattleworldTab.Party:
                RefreshParty();
                break;
            case BattleworldTab.Watch:
                RefreshWatch();
                break;
            case BattleworldTab.Results:
                RefreshResults();
                break;
            case BattleworldTab.Records:
                RefreshRecords();
                break;
        }

        ClearFocusFromHiddenBoxes();
    }

    /// <summary>
    ///     A refresh that removes the focused box (its room is gone, its page paged away) moves focus away
    ///     cleanly instead of leaving the dispatcher routing keys at a box nobody can see. A box that stays
    ///     keeps its focus, caret and selection: nothing on this path hides it.
    /// </summary>
    private void ClearFocusFromHiddenBoxes()
    {
        foreach (var box in AllTextBoxes(this))
            if (box.IsFocused && !IsEffectivelyVisible(box))
                box.IsFocused = false;
    }

    private static IEnumerable<CustomTextBox> AllTextBoxes(UIElement root)
    {
        if (root is UIPanel panel)
        {
            foreach (var child in panel.Children)
            {
                if (child is CustomTextBox box)
                    yield return box;

                foreach (var nested in AllTextBoxes(child))
                    yield return nested;
            }
        }
    }

    private static bool IsEffectivelyVisible(UIElement element)
    {
        for (UIElement? current = element; current is not null; current = current.Parent)
            if (!current.Visible)
                return false;

        return true;
    }

    private void RefreshHeader()
    {
        ActivityLabel.Text = State.ActivityText(NowMs);

        var primary = State.PrimaryAction;
        ActivityButton.Visible = primary != BattleworldActivityAction.None;

        if (ActivityButton.Visible)
        {
            var pendingType = primary switch
            {
                BattleworldActivityAction.LeaveQueue => BattleworldActionType.LeaveQueue,
                BattleworldActivityAction.LeaveRoom => BattleworldActionType.LeaveRoom,
                BattleworldActivityAction.Ready => BattleworldActionType.Ready,
                BattleworldActivityAction.LeaveMatch => BattleworldActionType.LeaveMatch,
                BattleworldActivityAction.LeaveWatching => BattleworldActionType.LeaveWatching,
                _ => BattleworldActionType.Invalid
            };
            ApplyButton(ActivityButton, State.PrimaryActionLabel, true, State.IsPending(pendingType));
        }

        ApplyButton(ReturnButton, "Return to Unora", State.CanReturnToUnora, State.IsPending(BattleworldActionType.ReturnToUnora));
        ReturnButton.Visible = true;

        NoticeLabel.Text = State.HasNotice && !string.IsNullOrEmpty(State.NoticeText)
            ? State.NoticeText
            : (State.CanReturnToUnora ? string.Empty : State.ReturnReason);
        NoticeLabel.ForegroundColor = State.NoticeSuccess == false ? LegendColors.Scarlet : LegendColors.SpringGreen;

        if (!State.HasNotice && !State.CanReturnToUnora && !string.IsNullOrEmpty(State.ReturnReason))
            NoticeLabel.ForegroundColor = LegendColors.Gray;
    }

    private int RefreshInvitations()
    {
        var invitations = State.Snapshot?.Invitations.Items ?? [];
        var shown = Math.Min(invitations.Count, InvitationLabels.Length);

        for (var i = 0; i < InvitationLabels.Length; i++)
        {
            InvitationAt[i] = null;

            if (i >= shown)
            {
                InvitationLabels[i].Visible = false;
                InvitationAccept[i].Visible = false;
                InvitationDecline[i].Visible = false;
                continue;
            }

            var invitation = invitations[i];
            InvitationAt[i] = invitation;
            var seconds = State.InvitationSecondsLeftNow(invitation, NowMs);
            InvitationLabels[i].Text = invitation.Type == BattleworldInvitationType.Party
                ? $"{invitation.From} invites you to a party ({seconds}s left)"
                : $"{invitation.From} invites you to a {State.GameName(invitation.GameKey)} room ({seconds}s left)";
            InvitationLabels[i].Visible = true;
            ApplyButton(InvitationAccept[i], "Accept", true, State.IsPending(BattleworldActionType.Accept));
            ApplyButton(InvitationDecline[i], "Decline", true, State.IsPending(BattleworldActionType.Decline));
            InvitationAccept[i].Visible = true;
            InvitationDecline[i].Visible = true;
        }

        var extra = invitations.Count - shown;
        InvitationMoreLabel.Visible = extra > 0;
        InvitationMoreLabel.Text = extra > 0
            ? $"+{extra} more invitation{(extra == 1 ? string.Empty : "s")}{BattleworldLobbyState.OmittedNote(State.Snapshot!.Invitations)}"
            : string.Empty;

        return shown;
    }

    private static void FillPager(CustomButton prev, CustomButton next, UILabel label, int first, int count, int pageSize)
    {
        var pager = BattleworldLobbyLayout.Pager(first, count, pageSize);
        prev.Visible = pager.Visible;
        next.Visible = pager.Visible;
        prev.Enabled = pager.PrevEnabled;
        next.Enabled = pager.NextEnabled;
        label.Text = pager.Pages > 1 ? $"Page {pager.Page + 1} of {pager.Pages}" : string.Empty;
    }

    private void RefreshPlay()
    {
        _playRowsShown = BattleworldLobbyLayout.PlayRows(_shownInvitations);

        var pagerTop = BattleworldLobbyLayout.LIST_HEADER_HEIGHT + (_playRowsShown * BattleworldLobbyLayout.ROW_HEIGHT) + 4;
        _playPrevButton.Y = pagerTop;
        _playNextButton.Y = pagerTop;
        _playPageLabel.Y = pagerTop + 5;
        _playDetailLabel.Y = pagerTop + BattleworldLobbyLayout.PAGER_HEIGHT + 4;

        var buttonsTop = pagerTop + BattleworldLobbyLayout.PAGER_HEIGHT + 36;
        _playQuickButton.Y = buttonsTop;
        _playAccessButton.Y = buttonsTop;
        _playCreatePasswordBox.Y = buttonsTop;
        _playCreateButton.Y = buttonsTop;
        _playOmittedLabel.Y = buttonsTop + BOX_HEIGHT + 6;

        var games = State.Snapshot?.Games.Items ?? [];
        _playEmptyLabel.Visible = games.Count == 0;

        for (var i = 0; i < GameRows.Length; i++)
        {
            var index = State.GameFirst + i;
            GameRows[i].Visible = (i < _playRowsShown) && (index < games.Count);

            if (!GameRows[i].Visible)
                continue;

            var game = games[index];
            GameRows[i].Set(
                (game.Name, LegendColors.White),
                ($"{game.MinimumPlayers}-{game.MaximumPlayers}", LegendColors.White),
                (game.QueuedPlayers.ToString(), LegendColors.White),
                (game.PlayingPlayers.ToString(), LegendColors.White));
            GameRows[i].Selected = game.Key.Equals(State.SelectedGameKey, StringComparison.Ordinal);
        }

        FillPager(_playPrevButton, _playNextButton, _playPageLabel, State.GameFirst, games.Count, _playRowsShown);
        _playDetailLabel.Text = State.SelectedGame?.Description ?? string.Empty;
        _playOmittedLabel.Text = State.Snapshot is { } snap && snap.Games.Omitted > 0 ? $"More games are not listed (+{snap.Games.Omitted})." : string.Empty;

        ApplyButton(_playQuickButton, "Quick Match", State.CanQuickMatch, State.IsPending(BattleworldActionType.QuickMatch));
        _playAccessButton.Caption = $"Access: {CreateAccessName(State.CreateAccess)}";
        _playAccessButton.Enabled = State.CanCreateRoom && !State.IsPending(BattleworldActionType.CreateRoom);
        _playCreatePasswordBox.Visible = State.CreateAccess == BattleworldRoomAccess.Password;
        ApplyButton(_playCreateButton, "Create Room", State.CanCreateRoom && !(State.CreateAccess == BattleworldRoomAccess.Password && _playCreatePasswordBox.Text.Length == 0), State.IsPending(BattleworldActionType.CreateRoom));
    }

    private static string CreateAccessName(BattleworldRoomAccess access)
        => access switch
        {
            BattleworldRoomAccess.Public => "Public",
            BattleworldRoomAccess.Private => "Private",
            BattleworldRoomAccess.InviteOnly => "Invite only",
            _ => "Password"
        };

    private static string AccessName(BattleworldRoomAccess access)
        => CreateAccessName(access);

    private void RefreshRooms()
    {
        //a password typed for one room must never be sent to another: the box belongs to the room
        //it was typed for, whoever selected that room (a click, or the snapshot's keep-or-first)
        if (JoinPasswordRoomId != State.SelectedRoomId)
        {
            _roomJoinPasswordBox.Text = string.Empty;
            JoinPasswordRoomId = State.SelectedRoomId;
        }

        _roomsRowsShown = BattleworldLobbyLayout.RoomsRows(_shownInvitations);

        var pagerTop = BattleworldLobbyLayout.LIST_HEADER_HEIGHT + (_roomsRowsShown * BattleworldLobbyLayout.ROW_HEIGHT) + 4;
        _roomPrevButton.Y = pagerTop;
        _roomNextButton.Y = pagerTop;
        _roomPageLabel.Y = pagerTop + 5;

        var joinTop = pagerTop + BattleworldLobbyLayout.PAGER_HEIGHT + 8;
        _roomPasswordLabel.Y = joinTop + 5;
        _roomJoinPasswordBox.Y = joinTop;
        _roomJoinButton.Y = joinTop;

        var codeTop = joinTop + BOX_HEIGHT + 10;
        _joinCodeLabel.Y = codeTop + 5;
        _joinCodeBox.Y = codeTop;
        _joinCodePasswordBox.Y = codeTop;
        _joinByCodeButton.Y = codeTop;
        _roomOmittedLabel.Y = codeTop + BOX_HEIGHT + 6;

        var rooms = State.Snapshot?.OpenRooms.Items ?? [];
        _roomEmptyLabel.Visible = rooms.Count == 0;

        for (var i = 0; i < RoomRows.Length; i++)
        {
            var index = State.RoomFirst + i;
            RoomRows[i].Visible = (i < _roomsRowsShown) && (index < rooms.Count);

            if (!RoomRows[i].Visible)
                continue;

            var room = rooms[index];
            RoomRows[i].Set(
                (State.GameName(room.GameKey), LegendColors.White),
                (room.HostName, LegendColors.White),
                ($"{room.Players}/{room.MaximumPlayers}", LegendColors.White),
                (AccessName(room.Access), LegendColors.White));
            RoomRows[i].Selected = room.Id == State.SelectedRoomId;
        }

        FillPager(_roomPrevButton, _roomNextButton, _roomPageLabel, State.RoomFirst, rooms.Count, _roomsRowsShown);

        var needsPassword = State.SelectedRoom?.Access == BattleworldRoomAccess.Password;
        _roomPasswordLabel.Visible = needsPassword;
        _roomJoinPasswordBox.Visible = needsPassword;
        ApplyButton(_roomJoinButton, "Join Room", State.CanJoinSelectedRoom && (!needsPassword || (_roomJoinPasswordBox.Text.Length > 0)), State.IsPending(BattleworldActionType.JoinRoom));
        ApplyButton(_joinByCodeButton, "Join by Code", State.IsIdle && !string.IsNullOrWhiteSpace(_joinCodeBox.Text), State.IsPending(BattleworldActionType.JoinByCode));
        _roomOmittedLabel.Text = State.Snapshot is { } snap && snap.OpenRooms.Omitted > 0 ? $"More open rooms are not listed (+{snap.OpenRooms.Omitted})." : string.Empty;
    }

    private void RefreshRoom()
    {
        var room = State.Snapshot?.MyRoom;

        if (room is null)
        {
            _roomCodeLabel.Text = string.Empty;
            return;
        }

        var countdown = State.ReadySecondsLeftNow(NowMs);
        _roomCodeLabel.Text = countdown is { } left
            ? $"Room code {room.Code} - {AccessName(room.Access)} - ready check: {left}s left{(State.MyRoomMember?.Ready == true ? " (you are ready)" : string.Empty)}"
            : $"Room code {room.Code} - {AccessName(room.Access)}{(room.IsHost ? " - you are the host" : string.Empty)}";
        _roomCopyButton.Enabled = true;

        //the invitations push the content down; the room page gives up member and setting rows (their pagers still reach them) so its buttons stay inside the frame
        _roomMembersShown = BattleworldLobbyLayout.MembersShown(_shownInvitations);
        var settingsShown = BattleworldLobbyLayout.SettingsShown(_shownInvitations);
        State.ClampSettingFirst(room.Settings.Items.Count, settingsShown);
        _roomLowerGroup.Y = -((BattleworldLobbyLayout.MEMBER_ROWS - _roomMembersShown) * BattleworldLobbyLayout.ROW_HEIGHT);
        _roomActionsGroup.Y = -((BattleworldLobbyLayout.SETTING_ROWS - settingsShown) * 24);

        var members = room.Members.Items;

        for (var i = 0; i < MemberRows.Length; i++)
        {
            var index = State.MemberFirst + i;
            MemberRows[i].Visible = (i < _roomMembersShown) && (index < members.Count);

            if (!MemberRows[i].Visible)
                continue;

            var member = members[index];
            var mine = member.Name.Equals(State.ViewerName, StringComparison.OrdinalIgnoreCase);
            var colour = mine ? LegendColors.Gold : LegendColors.White;
            MemberRows[i].Set(
                ((member.IsHost ? "* " : string.Empty) + member.Name + (mine ? " (you)" : string.Empty), colour),
                (member.Team is { } team ? $"Team {team + 1}" : "Auto", colour),
                (countdown is null ? string.Empty : member.Ready ? "Ready" : "Not ready", member.Ready && countdown is not null ? LegendColors.SpringGreen : colour),
                (member.IsHost ? "Host" : string.Empty, LegendColors.Gold));
            MemberRows[i].Selected = member.Name.Equals(State.SelectedRoomMember, StringComparison.OrdinalIgnoreCase);
        }

        FillPager(_memberPrevButton, _memberNextButton, _memberPageLabel, State.MemberFirst, members.Count, _roomMembersShown);
        _roomMembersOmittedLabel.Text = room.Members.Omitted > 0 ? $"+{room.Members.Omitted} more" : string.Empty;

        var teamCount = room.TeamCount;
        _teamCaption.Visible = teamCount > 0;
        _teamCaption.Text = "Team";

        var teamButtonWidth = BattleworldLobbyLayout.TeamButtonWidth(teamCount);

        for (var i = 0; i < TeamButtons.Length; i++)
        {
            var team = i - 1;
            TeamButtons[i].Visible = State.CanChooseTeam && (team < teamCount);

            if (TeamButtons[i].Visible)
            {
                TeamButtons[i].SetWidth(teamButtonWidth);
                TeamButtons[i].X = BattleworldLobbyLayout.TeamButtonX(i, teamCount);
            }

            TeamButtons[i].Selected = State.MyTeam == team;
            TeamButtons[i].Enabled = TeamButtons[i].Visible && !State.IsPending(BattleworldActionType.ChooseTeam);
        }

        var settings = room.Settings.Items;
        var pendingSetting = State.IsPending(BattleworldActionType.ChangeSetting);

        for (var i = 0; i < SettingRows.Length; i++)
        {
            var index = State.SettingFirst + i;
            var setting = (i < settingsShown && index < settings.Count) ? settings[index] : null;
            SettingRows[i].Bind(setting, State.CanChangeSettings, pendingSetting);

            if (setting is not null)
                SettingRows[i].ShowDraft(State, setting);
        }

        FillPager(_settingPrevButton, _settingNextButton, _settingPageLabel, State.SettingFirst, settings.Count, settingsShown);
        _settingOmittedLabel.Text = room.Settings.Omitted > 0 ? $"+{room.Settings.Omitted} more settings" : string.Empty;

        ApplyButton(_roomInviteButton, "Invite", State.CanInviteToRoom(_roomInviteBox.Text), State.IsPending(BattleworldActionType.InviteToRoom));
        ApplyButton(_roomRemoveButton, "Remove", State.CanRemoveSelectedMember, State.IsPending(BattleworldActionType.RemoveFromRoom));
        _roomRemoveButton.Visible = State.IsHost;
        ApplyButton(_roomStartButton, "Start ready check", State.CanStartReadyCheck, State.IsPending(BattleworldActionType.StartReadyCheck));
        _roomStartButton.Visible = State.IsHost;
        ApplyButton(_roomReadyButton, "Ready", State.CanReady, State.IsPending(BattleworldActionType.Ready));
        _roomReadyButton.Visible = countdown is not null && (State.MyRoomMember?.Ready != true);
        ApplyButton(_roomCancelButton, "Cancel room", State.CanCancelRoom, State.IsPending(BattleworldActionType.Cancel));
        _roomCancelButton.Visible = State.IsHost;
        ApplyButton(_roomLeaveButton, "Leave", State.CanLeaveRoom, State.IsPending(BattleworldActionType.LeaveRoom));
    }

    private void RefreshParty()
    {
        _partyRowsShown = BattleworldLobbyLayout.PartyRows(_shownInvitations);

        var pagerTop = BattleworldLobbyLayout.LIST_HEADER_HEIGHT + (_partyRowsShown * BattleworldLobbyLayout.ROW_HEIGHT) + 4;
        _partyPrevButton.Y = pagerTop;
        _partyNextButton.Y = pagerTop;
        _partyPageLabel.Y = pagerTop + 5;

        var inviteTop = pagerTop + BattleworldLobbyLayout.PAGER_HEIGHT + 10;
        _partyInviteBox.Y = inviteTop;
        _partyInviteButton.Y = inviteTop;

        var buttonsTop = inviteTop + BOX_HEIGHT + 10;
        _partyKickButton.Y = buttonsTop;
        _partyLeaderButton.Y = buttonsTop;
        _partyLeaveButton.Y = buttonsTop;
        _partyOmittedLabel.Y = buttonsTop + BOX_HEIGHT + 6;

        var party = State.Snapshot?.MyParty;
        var members = party?.Members.Items ?? [];
        _partyEmptyLabel.Visible = party is null;

        for (var i = 0; i < PartyRows.Length; i++)
        {
            var index = State.PartyFirst + i;
            PartyRows[i].Visible = (i < _partyRowsShown) && (index < members.Count);

            if (!PartyRows[i].Visible)
                continue;

            var member = members[index];
            var isLeader = member.Name.Equals(party!.LeaderName, StringComparison.OrdinalIgnoreCase);
            var mine = member.Name.Equals(State.ViewerName, StringComparison.OrdinalIgnoreCase);
            var colour = mine ? LegendColors.Gold : LegendColors.White;
            PartyRows[i].Set(
                (member.Name + (mine ? " (you)" : string.Empty), colour),
                (isLeader ? "Leader" : member.IsHere ? "Here" : "Away", isLeader ? LegendColors.Gold : colour));
            PartyRows[i].Selected = member.Name.Equals(State.SelectedPartyMember, StringComparison.OrdinalIgnoreCase);
        }

        FillPager(_partyPrevButton, _partyNextButton, _partyPageLabel, State.PartyFirst, members.Count, _partyRowsShown);
        ApplyButton(_partyInviteButton, "Invite", State.CanPartyInvite(_partyInviteBox.Text), State.IsPending(BattleworldActionType.PartyInvite));
        ApplyButton(_partyKickButton, "Kick", State.CanKickSelectedPartyMember, State.IsPending(BattleworldActionType.PartyKick));
        ApplyButton(_partyLeaderButton, "Make leader", State.CanMakeSelectedLeader, State.IsPending(BattleworldActionType.PartyMakeLeader));
        ApplyButton(_partyLeaveButton, "Leave party", State.CanLeaveParty, State.IsPending(BattleworldActionType.PartyLeave));
        _partyOmittedLabel.Text = party is not null && party.Members.Omitted > 0 ? $"+{party.Members.Omitted} more in the party." : string.Empty;
    }

    private void RefreshWatch()
    {
        _watchRowsShown = BattleworldLobbyLayout.WatchRows(_shownInvitations);

        var pagerTop = BattleworldLobbyLayout.LIST_HEADER_HEIGHT + (_watchRowsShown * BattleworldLobbyLayout.ROW_HEIGHT) + 4;
        _watchPrevButton.Y = pagerTop;
        _watchNextButton.Y = pagerTop;
        _watchPageLabel.Y = pagerTop + 5;

        var buttonsTop = pagerTop + BattleworldLobbyLayout.PAGER_HEIGHT + 10;
        _watchButton.Y = buttonsTop;
        _watchOmittedLabel.Y = buttonsTop + BOX_HEIGHT + 6;

        var matches = State.Snapshot?.WatchableMatches.Items ?? [];
        _watchEmptyLabel.Visible = matches.Count == 0;

        for (var i = 0; i < WatchRows.Length; i++)
        {
            var index = State.WatchFirst + i;
            WatchRows[i].Visible = (i < _watchRowsShown) && (index < matches.Count);

            if (!WatchRows[i].Visible)
                continue;

            var match = matches[index];
            WatchRows[i].Set(
                (State.GameName(match.GameKey), LegendColors.White),
                (match.Players.ToString(), LegendColors.White),
                (BattleworldLobbyState.FormatClock(State.WatchSecondsNow(match, NowMs)), LegendColors.White));
            WatchRows[i].Selected = match.Id == State.SelectedWatchId;
        }

        FillPager(_watchPrevButton, _watchNextButton, _watchPageLabel, State.WatchFirst, matches.Count, _watchRowsShown);
        ApplyButton(_watchButton, "Watch", State.CanWatchSelected, State.IsPending(BattleworldActionType.Watch));
        _watchOmittedLabel.Text = State.Snapshot is { } snap && snap.WatchableMatches.Omitted > 0 ? $"More matches are not listed (+{snap.WatchableMatches.Omitted})." : string.Empty;
    }

    private void RefreshResults()
    {
        _resultsRowsShown = BattleworldLobbyLayout.ResultsRows(_shownInvitations);

        var pagerTop = BattleworldLobbyLayout.RESULT_ROWS_TOP + (_resultsRowsShown * BattleworldLobbyLayout.ROW_HEIGHT) + 4;
        _resultPrevButton.Y = pagerTop;
        _resultNextButton.Y = pagerTop;
        _resultPageLabel.Y = pagerTop + 5;

        var buttonsTop = pagerTop + BattleworldLobbyLayout.PAGER_HEIGHT + 10;
        _rematchButton.Y = buttonsTop;
        _resultOmittedLabel.Y = buttonsTop + BOX_HEIGHT + 6;

        var result = State.Snapshot?.LastResult;

        if (result is null)
        {
            _resultHeaderLabel.Text = string.Empty;
            _resultEmptyLabel.Visible = true;
        } else
        {
            _resultEmptyLabel.Visible = false;
            var ago = State.ResultSecondsAgoNow(NowMs);
            _resultHeaderLabel.Text = result.Cancelled
                ? $"{result.GameName} - cancelled {BattleworldLobbyState.FormatClock(ago)} ago"
                : $"{result.GameName} - finished {BattleworldLobbyState.FormatClock(ago)} ago";
        }

        var rows = result?.Rows.Items ?? [];

        for (var i = 0; i < ResultRows.Length; i++)
        {
            var index = State.ResultFirst + i;
            ResultRows[i].Visible = (i < _resultsRowsShown) && (index < rows.Count);

            if (!ResultRows[i].Visible)
                continue;

            var row = rows[index];
            var colour = row.Mine ? LegendColors.Gold : LegendColors.White;
            ResultRows[i].Set(
                (row.Place == 0 ? "-" : row.Place.ToString(), colour),
                ((row.Winner ? "* " : string.Empty) + row.Name + (row.Mine ? " (you)" : string.Empty), colour),
                (row.Score.ToString(), colour),
                (row.Winner ? "Winner" : string.Empty, LegendColors.Gold));
        }

        FillPager(_resultPrevButton, _resultNextButton, _resultPageLabel, State.ResultFirst, rows.Count, _resultsRowsShown);
        ApplyButton(_rematchButton, "Rematch", State.CanRematch, State.IsPending(BattleworldActionType.Rematch));
        _resultOmittedLabel.Text = result is not null && result.Rows.Omitted > 0 ? $"+{result.Rows.Omitted} more places." : string.Empty;
    }

    private void RefreshRecords()
    {
        _recordsRowsShown = BattleworldLobbyLayout.RecordsRows(_shownInvitations);

        var pagerTop = BattleworldLobbyLayout.RECORDS_HEADER_TOP + BattleworldLobbyLayout.LIST_HEADER_HEIGHT + (_recordsRowsShown * BattleworldLobbyLayout.ROW_HEIGHT) + 4;
        _recordsPrevButton.Y = pagerTop;
        _recordsNextButton.Y = pagerTop;
        _recordsPageLabel.Y = pagerTop + 5;
        _recordsOmittedLabel.Y = pagerTop + BattleworldLobbyLayout.PAGER_HEIGHT + 4;

        for (var i = 0; i < RecordsTabButtons.Length; i++)
        {
            RecordsTabButtons[i].Selected = RecordsTypes[i] == State.RecordsTab;
            RecordsTabButtons[i].Enabled = State.IsRecordsTabButtonEnabled(RecordsTypes[i]);
            RecordsTabButtons[i].Caption = State.IsPending(BattleworldActionType.RecordsPage) && RecordsTabButtons[i].Selected
                ? RecordsTabNames[i] + "..."
                : RecordsTabNames[i];
        }

        var records = State.CurrentRecords;
        _recordsTitleLabel.Text = records?.Title ?? string.Empty;
        _recordsEmptyLabel.Visible = (records is null) || (records.Rows.Items.Count == 0);
        _recordsEmptyLabel.Text = State.CurrentRecordsStatusText;

        var filters = records?.Filters.Items ?? [];

        for (var i = 0; i < RecordsFilterButtons.Length; i++)
        {
            var index = State.RecordsFilterFirst + i;
            RecordsFilterButtons[i].Visible = index < filters.Count;

            if (!RecordsFilterButtons[i].Visible)
                continue;

            var filter = filters[index];
            RecordsFilterButtons[i].Caption = filter.Label;
            RecordsFilterButtons[i].Selected = State.IsFilterSelected(filter);
            RecordsFilterButtons[i].Enabled = !State.IsPending(BattleworldActionType.RecordsPage);
        }

        var filterPagerVisible = filters.Count > RecordsFilterButtons.Length;
        _recordsFilterPrevButton.Visible = filterPagerVisible;
        _recordsFilterNextButton.Visible = filterPagerVisible;
        _recordsFilterPrevButton.Enabled = State.RecordsFilterFirst > 0;
        _recordsFilterNextButton.Enabled = (State.RecordsFilterFirst + RecordsFilterButtons.Length) < filters.Count;

        var headers = records?.Headers.Items ?? [];
        var columnWidths = BattleworldLobbyLayout.RecordsColumns(records?.Type ?? BattleworldRecordsType.MyStatistics, headers.Count);
        var widths = new int[BattleworldProtocol.MAX_COLUMNS];

        for (var i = 0; i < widths.Length; i++)
            widths[i] = i < columnWidths.Length ? columnWidths[i] : 0;

        for (var i = 0; i < RecordHeaderLabels.Length; i++)
        {
            var columnWidth = i < columnWidths.Length ? columnWidths[i] : 0;
            RecordHeaderLabels[i].Visible = i < headers.Count;
            RecordHeaderLabels[i].X = BattleworldLobbyLayout.LEFT + BattleworldLobbyLayout.ColumnLeft(columnWidths, i) + 4;
            RecordHeaderLabels[i].Width = Math.Max(0, columnWidth - 8);
            RecordHeaderLabels[i].Text = i < headers.Count ? headers[i] : string.Empty;
        }

        foreach (var row in RecordRows)
            row.SetWidths(widths);

        var dataRows = records?.Rows.Items ?? [];

        for (var i = 0; i < RecordRows.Length; i++)
        {
            RecordRows[i].Visible = (i < _recordsRowsShown) && (i < dataRows.Count);

            if (!RecordRows[i].Visible)
                continue;

            var cells = dataRows[i].Cells.Items;
            var columns = new (string Text, Color Color)[BattleworldProtocol.MAX_COLUMNS];

            for (var c = 0; c < columns.Length; c++)
                columns[c] = (c < cells.Count ? cells[c] : string.Empty, LegendColors.White);

            RecordRows[i].Set(columns);
        }

        var pending = State.IsPending(BattleworldActionType.RecordsPage);
        var recordsPagerVisible = (records?.PageCount ?? 0) > 1;
        _recordsPrevButton.Visible = recordsPagerVisible;
        _recordsNextButton.Visible = recordsPagerVisible;
        _recordsPrevButton.Enabled = !pending && (records?.Page > 0);
        _recordsNextButton.Enabled = !pending && (records is not null) && (records.PageCount > 0) && (records.Page + 1 < records.PageCount);
        _recordsPageLabel.Text = records is null || records.PageCount == 0
            ? string.Empty
            : $"Page {records.Page + 1} of {records.PageCount}";

        var omitted = new StringBuilder();

        if (records is not null)
        {
            if (records.Rows.Omitted > 0)
                omitted.Append($"+{records.Rows.Omitted} more rows. ");

            if (records.Headers.Omitted > 0)
                omitted.Append($"+{records.Headers.Omitted} more columns. ");

            if (records.Filters.Omitted > 0)
                omitted.Append($"+{records.Filters.Omitted} more filters.");
        }

        _recordsOmittedLabel.Text = omitted.ToString().Trim();
    }

    //--- drafts and passwords ---

    private void SyncDraftsFromBoxes()
    {
        if (State.SelectedTab == BattleworldTab.Rooms && State.InRoom)
        {
            foreach (var row in SettingRows)
                if (row.BoxIsFocused && (row.BoundSetting is { } setting))
                    State.SetSettingDraft(setting, row.BoxText);
        }
    }

    private void ClearPasswordBoxes()
    {
        if (_playCreatePasswordBox is not null)
            _playCreatePasswordBox.Text = string.Empty;

        if (_roomJoinPasswordBox is not null)
            _roomJoinPasswordBox.Text = string.Empty;

        if (_joinCodePasswordBox is not null)
            _joinCodePasswordBox.Text = string.Empty;
    }

    private void ClearAllBoxes()
    {
        ClearPasswordBoxes();

        if (_joinCodeBox is not null)
            _joinCodeBox.Text = string.Empty;

        if (_roomInviteBox is not null)
            _roomInviteBox.Text = string.Empty;

        if (_partyInviteBox is not null)
            _partyInviteBox.Text = string.Empty;

        foreach (var row in SettingRows)
            row?.ClearBox();
    }
}







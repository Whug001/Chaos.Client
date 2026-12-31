#region
using Chaos.DarkAges.Definitions;
using Microsoft.Xna.Framework;
#endregion

namespace Chaos.Client.ViewModel.Battleworld;

/// <summary>
///     The Battleworld lobby window's fixed geometry (600 x 464, the Commission Board's height), sized for the smallest client window
///     (the 640 x 480 virtual screen) in both HUD layouts. The header (title, activity status, notice)
///     never moves; the invitation strip sits under the notice and pushes the tabs and the tab content
///     down by its height, so <see cref="ContentBottom" /> is the line no tab content may pass even with
///     every invitation row shown. This is the one place the window's geometry is decided: the control
///     reads its positions, column widths and page sizes from here.
/// </summary>
public static class BattleworldLobbyLayout
{
    public const int WIDTH = 600;
    public const int HEIGHT = 464;
    public const int LEFT = 16;
    public const int INNER_WIDTH = WIDTH - (2 * LEFT);
    public const int RIGHT = LEFT + INNER_WIDTH;

    public const int TITLE_TOP = 8;
    public const int STATUS_TOP = 28;
    public const int STATUS_WIDTH = 304;
    public const int ACTIVITY_BUTTON_WIDTH = 120;
    public const int RETURN_BUTTON_WIDTH = 132;
    public const int BUTTON_GAP = 6;
    public const int ACTIVITY_BUTTON_X = LEFT + STATUS_WIDTH + BUTTON_GAP;
    public const int RETURN_BUTTON_X = ACTIVITY_BUTTON_X + ACTIVITY_BUTTON_WIDTH + BUTTON_GAP;
    /// <summary>Right edge of the header button row; must stay at <see cref="RIGHT" />.</summary>
    public const int HEADER_RIGHT = RETURN_BUTTON_X + RETURN_BUTTON_WIDTH;
    public const int NOTICE_TOP = 54;

    /// <summary>Height of one button/box row (the shared custom-control height).</summary>
    public const int BUTTON_HEIGHT = 22;

    public const int INVITATION_TOP = 72;
    public const int INVITATION_ROW_HEIGHT = 24;
    public const int MAX_INVITATION_ROWS = 3;

    /// <summary>The tabs row with no invitations showing.</summary>
    public const int TABS_TOP = 72;
    /// <summary>The tab content with no invitations showing.</summary>
    public const int CONTENT_TOP = 98;

    /// <summary>How far the invitations push the tabs and content down: one row per shown invitation.</summary>
    public static int InvitationHeight(int shownRows) => Math.Clamp(shownRows, 0, MAX_INVITATION_ROWS) * INVITATION_ROW_HEIGHT;

    public static int TabsTop(int shownInvitations) => TABS_TOP + InvitationHeight(shownInvitations);

    public static int ContentTop(int shownInvitations) => CONTENT_TOP + InvitationHeight(shownInvitations);

    /// <summary>Content must end by here (above the frame's bottom border and the Close button row).</summary>
    public const int CONTENT_BOTTOM = HEIGHT - 30;

    /// <summary>Content height left with every invitation row shown.</summary>
    public const int MIN_CONTENT_HEIGHT = CONTENT_BOTTOM - (CONTENT_TOP + (MAX_INVITATION_ROWS * INVITATION_ROW_HEIGHT));

    /// <summary>Usable content height when <paramref name="shownInvitations" /> invitation rows show.</summary>
    public static int ContentHeight(int shownInvitations) => CONTENT_BOTTOM - ContentTop(shownInvitations);

    public const int TAB_COUNT = 6;
    public const int TAB_GAP = 4;
    public const int TAB_WIDTH = (INNER_WIDTH - ((TAB_COUNT - 1) * TAB_GAP)) / TAB_COUNT;

    public const int ROW_HEIGHT = 18;
    public const int LIST_HEADER_HEIGHT = 16;
    public const int PAGER_HEIGHT = 24;

    //--- list columns: widths shared by the header row and the rows under it (each list fills INNER_WIDTH) ---

    public static readonly int[] PlayColumns = [240, 100, 110, 118];
    public static readonly int[] RoomsColumns = [180, 180, 100, 108];
    public static readonly int[] MemberColumns = [200, 100, 100, 168];
    public static readonly int[] PartyColumns = [260, 308];
    public static readonly int[] WatchColumns = [220, 120, 228];
    public static readonly int[] ResultsColumns = [90, 260, 120, 98];

    /// <summary>Left edge of column <paramref name="index" /> within a row of the given column widths.</summary>
    public static int ColumnLeft(IReadOnlyList<int> widths, int index)
    {
        var x = 0;

        for (var i = 0; i < index && i < widths.Count; i++)
            x += widths[i];

        return x;
    }

    //--- how many rows each list shows: as many as fit, so a quiet page has no blank tail ---

    /// <summary>Rows that fit in the content height once everything else on the page takes <paramref name="reservedHeight" />.</summary>
    public static int RowsThatFit(int shownInvitations, int reservedHeight)
        => Math.Max(1, (ContentHeight(shownInvitations) - reservedHeight) / ROW_HEIGHT);

    //reserved height is everything on the page except the list rows themselves:
    //header row + pager row (with its gaps) + the page's button rows + the omitted-count line
    public const int PLAY_RESERVED = LIST_HEADER_HEIGHT + 4 + PAGER_HEIGHT + 36 + BUTTON_HEIGHT + 6 + 12;
    public const int ROOMS_RESERVED = LIST_HEADER_HEIGHT + 4 + PAGER_HEIGHT + 8 + BUTTON_HEIGHT + 10 + BUTTON_HEIGHT + 6 + 12;
    public const int WATCH_RESERVED = LIST_HEADER_HEIGHT + 4 + PAGER_HEIGHT + 10 + BUTTON_HEIGHT + 6 + 12;
    public const int PARTY_RESERVED = LIST_HEADER_HEIGHT + 4 + PAGER_HEIGHT + 10 + BUTTON_HEIGHT + 10 + BUTTON_HEIGHT + 6 + 12;

    public static int PlayRows(int shownInvitations) => RowsThatFit(shownInvitations, PLAY_RESERVED);
    public static int RoomsRows(int shownInvitations) => RowsThatFit(shownInvitations, ROOMS_RESERVED);
    public static int WatchRows(int shownInvitations) => RowsThatFit(shownInvitations, WATCH_RESERVED);
    public static int PartyRows(int shownInvitations) => RowsThatFit(shownInvitations, PARTY_RESERVED);

    //--- results page: title line, header row, then the result rows below it ---

    public const int RESULT_HEADER_TOP = LIST_HEADER_HEIGHT;
    public const int RESULT_ROWS_TOP = RESULT_HEADER_TOP + LIST_HEADER_HEIGHT + 4;
    public const int RESULTS_RESERVED = RESULT_ROWS_TOP + 4 + PAGER_HEIGHT + 10 + BUTTON_HEIGHT + 6 + 12;

    public static int ResultsRows(int shownInvitations) => RowsThatFit(shownInvitations, RESULTS_RESERVED);

    //--- records page: tab buttons, title, two rows of filter buttons, header row, rows, pager ---

    public const int RECORD_FILTER_BUTTONS = 4;
    public const int RECORD_FILTER_COLUMNS = 2;
    public const int RECORD_FILTER_TOP = 52;
    /// <summary>Filter buttons start after the paging steppers; two across fill the inner width.</summary>
    public const int RECORD_FILTER_LEFT = LEFT + 66;
    public const int RECORD_FILTER_BUTTON_WIDTH = (INNER_WIDTH - 66 - ((RECORD_FILTER_COLUMNS - 1) * 6)) / RECORD_FILTER_COLUMNS;
    public const int RECORDS_HEADER_TOP = RECORD_FILTER_TOP + (2 * (BUTTON_HEIGHT + 6)) + 8;
    public const int RECORDS_RESERVED = RECORDS_HEADER_TOP + LIST_HEADER_HEIGHT + 4 + PAGER_HEIGHT + 6 + 12;

    public static int RecordsRows(int shownInvitations) => RowsThatFit(shownInvitations, RECORDS_RESERVED);

    //records columns are sized per list, not split evenly: the headings and a normal game name
    //("Battle Royale") must fit at the client font's 6px per character, so the wordy columns take
    //the width the short numeric ones do not need (widths fill INNER_WIDTH)

    /// <summary>My statistics: Game, Matches, Wins, Losses, Best score, Win streak, Best streak, Top statistics.</summary>
    public static readonly int[] RecordsStatisticsColumns = [92, 56, 44, 52, 72, 72, 76, 104];
    /// <summary>Match history: Date, Game, Result, Score, Place.</summary>
    public static readonly int[] RecordsHistoryColumns = [112, 120, 110, 90, 136];
    /// <summary>Leaderboard: Rank, Player, Wins, Matches, Win rate.</summary>
    public static readonly int[] RecordsLeaderboardColumns = [56, 208, 72, 96, 136];
    /// <summary>Seasons: Season, Starts, Ends, Status.</summary>
    public static readonly int[] RecordsSeasonsColumns = [232, 120, 120, 96];

    /// <summary>Column widths for a records list of <paramref name="columnCount" /> columns, filling <see cref="INNER_WIDTH" />.</summary>
    public static int[] RecordsColumns(BattleworldRecordsType type, int columnCount)
    {
        var sized = type switch
        {
            BattleworldRecordsType.MyStatistics => RecordsStatisticsColumns,
            BattleworldRecordsType.MatchHistory => RecordsHistoryColumns,
            BattleworldRecordsType.Leaderboard => RecordsLeaderboardColumns,
            BattleworldRecordsType.Seasons => RecordsSeasonsColumns,
            _ => []
        };

        if ((columnCount > 0) && (sized.Length == columnCount))
            return sized;

        if (columnCount <= 0)
            return [];

        var widths = new int[columnCount];
        var each = INNER_WIDTH / columnCount;

        for (var i = 0; i < columnCount; i++)
            widths[i] = each;

        widths[^1] += INNER_WIDTH - (each * columnCount);
        return widths;
    }

    /// <summary>Position of records filter button <paramref name="index" /> within its two-by-two grid.</summary>
    public static (int X, int Y) RecordFilterButtonPos(int index, int top)
    {
        var column = index % RECORD_FILTER_COLUMNS;
        var row = index / RECORD_FILTER_COLUMNS;
        return (RECORD_FILTER_LEFT + (column * (RECORD_FILTER_BUTTON_WIDTH + 6)), top + (row * (BUTTON_HEIGHT + 6)));
    }

    //--- room page: the densest page, giving up rows as the invitations push it down ---

    /// <summary>Rows in the member lists (room roster, party).</summary>
    public const int MEMBER_ROWS = 4;
    /// <summary>Setting rows available at once (the rest page).</summary>
    public const int SETTING_ROWS = 3;

    /// <summary>Member rows shown when <paramref name="shownInvitations" /> invitations push the room page down.</summary>
    public static int MembersShown(int shownInvitations)
        => shownInvitations switch { 0 => 4, 1 => 4, 2 => 3, _ => 2 };

    /// <summary>Setting rows shown when <paramref name="shownInvitations" /> invitations push the room page down.</summary>
    public static int SettingsShown(int shownInvitations) => shownInvitations == 0 ? SETTING_ROWS : 2;

    //--- team buttons: Auto plus one per team, squeezed into the row however many teams there are ---

    /// <summary>Buttons in the team pool: Auto plus up to 32 teams.</summary>
    public const int MAX_TEAM_BUTTONS = 33;
    public const int TEAM_BUTTON_X0 = LEFT + 48;
    public const int TEAM_BUTTON_GAP = 4;
    public const int TEAM_BUTTON_MAX_WIDTH = 58;

    /// <summary>Width of each team button (Auto included) when the room has <paramref name="teamCount" /> teams.</summary>
    public static int TeamButtonWidth(int teamCount)
    {
        var buttons = Math.Max(1, teamCount + 1);
        var available = RIGHT - TEAM_BUTTON_X0 - ((buttons - 1) * TEAM_BUTTON_GAP);
        return Math.Clamp(available / buttons, 1, TEAM_BUTTON_MAX_WIDTH);
    }

    /// <summary>Left edge of team button <paramref name="index" /> (0 is Auto) when the room has <paramref name="teamCount" /> teams.</summary>
    public static int TeamButtonX(int index, int teamCount)
        => TEAM_BUTTON_X0 + (index * (TeamButtonWidth(teamCount) + TEAM_BUTTON_GAP));

    //--- pagers ---

    /// <summary>One pager row's state: hidden on a single page, otherwise the clamped first row and the enabled ends.</summary>
    public readonly record struct PagerInfo(bool Visible, int First, int Page, int Pages, bool PrevEnabled, bool NextEnabled);

    public static PagerInfo Pager(int first, int count, int pageSize)
    {
        var size = Math.Max(1, pageSize);
        var pages = Math.Max(1, (count + size - 1) / size);
        var clamped = Math.Clamp(first, 0, Math.Max(0, count - size));
        return new PagerInfo(pages > 1, clamped, clamped / size, pages, clamped > 0, (clamped + size) < count);
    }

    public static Rectangle TabRect(int index, int shownInvitations)
        => new(LEFT + (index * (TAB_WIDTH + TAB_GAP)), TabsTop(shownInvitations), TAB_WIDTH, 22);

    /// <summary>The inner rectangle tab content must stay inside, for the layout tests.</summary>
    public static Rectangle ContentRect(int shownInvitations)
        => new(LEFT, ContentTop(shownInvitations), INNER_WIDTH, CONTENT_BOTTOM - ContentTop(shownInvitations));
}
